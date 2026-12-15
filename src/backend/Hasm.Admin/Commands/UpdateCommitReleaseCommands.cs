using Hasm.Infrastructure.Updates;

namespace Hasm.Admin.Commands;

/// <summary>LB-1 (h): entry points of <c>update-commit</c> and <c>update-release</c> (D-176). NEVER dispatched by this change; <c>Program.cs</c> and <c>ApprovalRouting.AdminCommands</c> are Cloud's (REQUEST-007). Logic and tests: <see cref="UpdateCommitRelease"/>.</summary>
public static class UpdateCommitCommand
{
    public const string Name = UpdateCommitRelease.CommitName;
    public static bool IsValid(string[] args) => args.Length > 0 && args[0] == Name && UpdateCommitRelease.IsValid(args);
    public static int Run(string[] args, TextWriter output, TextWriter error, UpdateCommitPorts? ports) => UpdateCommitRelease.RunCommit(args, output, error, ports);
}

public static class UpdateReleaseCommand
{
    public const string Name = UpdateCommitRelease.ReleaseName;
    public static bool IsValid(string[] args) => args.Length > 0 && args[0] == Name && UpdateCommitRelease.IsValid(args);
    public static int Run(string[] args, TextWriter output, TextWriter error, UpdateReleasePorts? ports) => UpdateCommitRelease.RunRelease(args, output, error, ports);
}
