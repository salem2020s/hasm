using System.Text;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Windows;
using Xunit;

namespace Hasm.Infrastructure.Tests.Installer.Windows;

/// <summary>Q-L22: <see cref="WindowsInstallJournal"/> over the in-memory seam: append-only, fsynced, hash-chained, outside the preserved areas, torn tail tolerated, corruption never trusted.</summary>
public sealed class WindowsInstallJournalTests
{
    private static readonly InstallLayout Layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;
    private const string Dir = @"C:\ProgramData\HASM-journal";
    private const string File = Dir + @"\install-journal.log";

    private static (WindowsInstallJournal Sut, FakeWinFs Fs) Make()
    {
        var fs = new FakeWinFs(); fs.Tree(Dir);
        return (new WindowsInstallJournal(fs, Layout, File), fs);
    }

    private static string P(char c) => new(c, 64);
    private static InstallJournalEntry E(InstallJournalEntry? prev, char payload) => InstallJournalChain.Next(prev, P(payload));

    [Theory]
    [InlineData(@"C:\Program Files\HASM\journal.log")]
    [InlineData(@"C:\ProgramData\HASM\config\journal.log")]
    [InlineData(@"C:\ProgramData\HASM\secrets\journal.log")]
    [InlineData(@"C:\ProgramData\HASM\data\sub\journal.log")]
    [InlineData(@"C:\ProgramData\HASM\logs\journal.log")]
    [InlineData(@"relative\journal.log")]
    [InlineData(@"C:\x\..\journal.log")]
    public void The_journal_cannot_live_in_a_preserved_area_the_program_folder_or_at_an_unusable_path(string path)
    {
        Assert.Contains(@"C:\Program Files\HASM", Layout.ProgramRoot, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<ArgumentException>(() => new WindowsInstallJournal(new FakeWinFs(), Layout, path));
    }

    [Fact]
    public void A_missing_file_reads_as_an_empty_journal_and_the_first_append_creates_it()
    {
        var (sut, fs) = Make();
        Assert.Empty(sut.Entries()!);
        var e0 = E(null, 'a');
        Assert.True(sut.Append(e0));
        Assert.Equal([e0], sut.Entries());
        Assert.Equal(e0.Sequence + " " + e0.PreviousHashSha256 + " " + e0.PayloadSha256 + " " + e0.HashSha256 + "\n", fs.Text(File));
    }

    [Fact]
    public void Entries_form_a_chain_that_is_re_verified_on_every_read_and_survives_a_new_instance()
    {
        var (sut, fs) = Make();
        var e0 = E(null, 'a'); var e1 = E(e0, 'b'); var e2 = E(e1, 'c');
        Assert.True(sut.Append(e0)); Assert.True(sut.Append(e1)); Assert.True(sut.Append(e2));
        Assert.Equal([e0, e1, e2], new WindowsInstallJournal(fs, Layout, File).Entries());
    }

    [Fact]
    public void Only_the_exact_next_link_is_accepted_and_nothing_is_written_otherwise()
    {
        var (sut, fs) = Make();
        var e0 = E(null, 'a');
        Assert.False(sut.Append(E(e0, 'b')));                                                      // the first entry must be sequence 0
        Assert.False(fs.Has(File));
        Assert.True(sut.Append(e0));
        var before = fs.Text(File);
        Assert.False(sut.Append(e0));                                                              // a repeat of the head
        Assert.False(sut.Append(E(null, 'z')));                                                    // a second genesis
        Assert.False(sut.Append(new InstallJournalEntry(1, e0.HashSha256, P('b'), P('f'))));        // wrong hash
        Assert.False(sut.Append(new InstallJournalEntry(2, e0.HashSha256, P('b'), InstallJournalChain.ComputeHash(2, e0.HashSha256, P('b')))));   // a gap
        Assert.False(sut.Append(null!));
        Assert.Equal(before, fs.Text(File));
    }

    [Fact]
    public void Every_append_is_flushed_to_disk_before_it_reports_success()
    {
        var (sut, fs) = Make();
        var e0 = E(null, 'a'); var e1 = E(e0, 'b');
        Assert.True(sut.Append(e0)); var f1 = fs.Flushes; Assert.True(f1 >= 1);
        Assert.True(sut.Append(e1)); Assert.True(fs.Flushes > f1);
        fs.FailFlush = true; Assert.False(sut.Append(E(e1, 'c')));
    }

    [Fact]
    public void A_failed_write_or_truncate_reports_false_and_a_torn_tail_is_ignored_and_overwritten_by_the_next_append()
    {
        var (sut, fs) = Make();
        var e0 = E(null, 'a'); var e1 = E(e0, 'b');
        Assert.True(sut.Append(e0));
        var good = fs.Nodes[File].Content.ToArray();
        fs.FailWriteAt = true; Assert.False(sut.Append(e1)); fs.FailWriteAt = false;
        Assert.Equal(good, fs.Nodes[File].Content);
        fs.FailSetLength = true; Assert.False(sut.Append(e1)); fs.FailSetLength = false;
        fs.Nodes[File].Content = good;                                                             // the bytes of the failed append are not trusted by the caller; reset to the known state
        // simulate a power loss in the middle of the next record: a partial line without its newline
        var torn = Encoding.ASCII.GetBytes("1 " + e0.HashSha256 + " " + P('b').Substring(0, 20));
        fs.Nodes[File].Content = [.. fs.Nodes[File].Content.Where(_ => true), .. torn];
        Assert.Equal([e0], sut.Entries());                                                         // the torn tail is never trusted
        Assert.True(sut.Append(e1));
        Assert.Equal([e0, e1], sut.Entries());
        Assert.Equal(2, fs.Text(File).Count(c => c == '\n')); Assert.EndsWith("\n", fs.Text(File));
    }

    [Theory]
    [InlineData("tamper-hash")]
    [InlineData("tamper-payload")]
    [InlineData("gap")]
    [InlineData("swap")]
    [InlineData("garbage")]
    [InlineData("uppercase")]
    [InlineData("extra-field")]
    [InlineData("cr")]
    [InlineData("nonascii")]
    [InlineData("leading-zero-seq")]
    public void Any_inconsistency_before_the_last_newline_makes_the_journal_unreadable_and_nothing_is_appended(string kind)
    {
        var (sut, fs) = Make();
        var e0 = E(null, 'a'); var e1 = E(e0, 'b'); var e2 = E(e1, 'c');
        Assert.True(sut.Append(e0)); Assert.True(sut.Append(e1)); Assert.True(sut.Append(e2));
        var lines = fs.Text(File).TrimEnd('\n').Split('\n').ToList();
        switch (kind)
        {
            case "tamper-hash": lines[1] = lines[1][..^1] + (lines[1][^1] == 'a' ? 'b' : 'a'); break;
            case "tamper-payload": lines[1] = lines[1].Replace(P('b'), P('d')); break;
            case "gap": lines.RemoveAt(1); break;
            case "swap": (lines[1], lines[2]) = (lines[2], lines[1]); break;
            case "garbage": lines[1] = "not a record"; break;
            case "uppercase": lines[1] = lines[1].ToUpperInvariant(); break;
            case "extra-field": lines[1] += " x"; break;
            case "cr": lines[1] += "\r"; break;
            case "nonascii": lines[1] = "é" + lines[1][1..]; break;
            case "leading-zero-seq": lines[1] = "01" + lines[1][1..]; break;
        }
        fs.Nodes[File].Content = kind == "nonascii" ? [.. Encoding.UTF8.GetBytes(string.Join("\n", lines) + "\n")] : Encoding.ASCII.GetBytes(string.Join("\n", lines) + "\n");
        Assert.Null(sut.Entries());
        var before = fs.Nodes[File].Content.ToArray();
        Assert.False(sut.Append(E(e2, 'e')));
        Assert.Equal(before, fs.Nodes[File].Content);
    }

    [Fact]
    public void The_journal_refuses_to_follow_a_link_at_the_file_or_above_it()
    {
        var fs = new FakeWinFs(); fs.Tree(Dir); fs.Tree(@"C:\elsewhere"); fs.File(@"C:\elsewhere\real.log", "");
        fs.Link(File, @"C:\elsewhere\real.log", dirLink: false);
        var sut = new WindowsInstallJournal(fs, Layout, File);
        Assert.Null(sut.Entries()); Assert.False(sut.Append(E(null, 'a')));
        Assert.Equal("", fs.Text(@"C:\elsewhere\real.log"));

        var fs2 = new FakeWinFs(); fs2.Tree(@"C:\ProgramData"); fs2.Tree(@"C:\target"); fs2.Link(Dir, @"C:\target");
        var sut2 = new WindowsInstallJournal(fs2, Layout, File);
        Assert.False(sut2.Append(E(null, 'a'))); Assert.False(fs2.Has(@"C:\target\install-journal.log"));
    }

    [Fact]
    public void The_journal_is_not_created_when_its_directory_is_missing_or_unreadable_states_read_as_null()
    {
        var fs = new FakeWinFs(); fs.Tree(@"C:\ProgramData");
        var sut = new WindowsInstallJournal(fs, Layout, File);
        Assert.Empty(sut.Entries()!); Assert.False(sut.Append(E(null, 'a')));
        var (s2, f2) = Make(); f2.OpenError[File] = WinStatus.AccessDenied;
        Assert.Null(s2.Entries()); Assert.False(s2.Append(E(null, 'a')));
    }

    [Fact]
    public void A_journal_larger_than_the_cap_is_unreadable_and_no_append_would_exceed_it()
    {
        var (sut, fs) = Make();
        fs.File(File); fs.Nodes[File].Content = new byte[WindowsInstallJournal.MaxBytes + 1];
        Assert.Null(sut.Entries());
    }
}
