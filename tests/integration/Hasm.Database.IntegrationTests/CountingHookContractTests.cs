using Hasm.Api.Company;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;
using Microsoft.Extensions.DependencyInjection;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 slice S3a, the contract of the counting hook <see cref="IPostedBusinessTransactionCounter"/> (section 7; owner decision D-215): the registered counter is a no-op that leaves no row anywhere; a counter that records once per key sees
/// exactly one call per (kind, source id) and none on a repeated key; a throwing counter propagates out of the calling transaction and NOTHING of that transaction is committed (fail closed). There is no call site in S3a; no test here asserts what counts
/// as a business transaction (open question O-4, Phase 4.2). Disposable cluster only.
/// </summary>
public class CountingHookContractTests : CommercialTestBase
{
    private const string Counts =
        "SELECT COALESCE(string_agg(c.oid::regclass::text || '=' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %s', c.oid::regclass), false, true, '')))[1]::text, ';' ORDER BY c.oid::regclass::text), '') " +
        "FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE c.relkind IN ('r', 'p') AND s.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')";

    /// <summary>The contract's reference double: counts once per (kind, source id) and keeps what it saw in memory only.</summary>
    private sealed class RecordingCounter : IPostedBusinessTransactionCounter
    {
        public readonly List<(string Kind, Guid Source)> Counted = [];
        public int Calls;
        public Task RecordOnceAsync(CompanyAuditedWork work, string kind, Guid sourceId, CancellationToken ct = default)
        {
            Calls++;
            if (!Counted.Contains((kind, sourceId))) Counted.Add((kind, sourceId));
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingCounter : IPostedBusinessTransactionCounter
    {
        public Task RecordOnceAsync(CompanyAuditedWork work, string kind, Guid sourceId, CancellationToken ct = default) => throw new InvalidOperationException("counter refused");
    }

    private async Task<string> CompanyRows() => await Sql<string>(Counts);

    private async Task<string> SystemRows()
    {
        await using var conn = new Npgsql.NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var q = new Npgsql.NpgsqlCommand(Counts, conn);
        return (string)(await q.ExecuteScalarAsync())!;
    }

    private CompanyAuditedTransactions Tx => new(Resolver, Audit, Clock);

    [PostgresFact]
    public async Task The_registered_counter_is_the_no_op_and_leaves_no_row_anywhere()
    {
        await Prepare();
        var provider = new ServiceCollection().AddHasmCommercial().BuildServiceProvider();
        var counter = provider.GetRequiredService<IPostedBusinessTransactionCounter>();
        Assert.IsType<NoOpPostedBusinessTransactionCounter>(counter);

        var id = Guid.NewGuid();
        var (company, system) = (await CompanyRows(), await SystemRows());
        // inside a real company transaction (which commits only because the caller appends its own audit event: the audit row is the ONE row of this block)
        await Tx.ExecuteAsync(Company.Id, async work =>
        {
            var before = await RowsOf(work);
            await counter.RecordOnceAsync(work, "commdoc", id);
            await counter.RecordOnceAsync(work, "commdoc", id);                                                  // a repeat is harmless
            Assert.Equal(before, await RowsOf(work));                                                            // nothing written by the counter, inside the transaction
            await work.AppendAuditAsync(new AuditEventData(1999, ActorUserId: Admin.Id, Detail: "contract probe"));
        });
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = 1999"));
        var after = (await CompanyRows(), await SystemRows());
        Assert.Equal(system, after.Item2);                                                                       // the system database is untouched
        var changed = Differences(company, after.Item1);
        Assert.NotEmpty(changed);                                                                                // control: the probe's own audit event is seen by this comparison
        Assert.Equal([Audit_.Table.Trim('"')], changed.Select(t => t.Split('.')[^1].Trim('"')));               // and nothing but the business audit stream changed

        // the arguments are validated (fail closed), still without any write
        await Tx.ExecuteAsync(Company.Id, async work =>
        {
            await Assert.ThrowsAsync<ArgumentException>(() => counter.RecordOnceAsync(work, " ", id));
            await Assert.ThrowsAsync<ArgumentException>(() => counter.RecordOnceAsync(work, "commdoc", Guid.Empty));
            await work.AppendAuditAsync(new AuditEventData(1998, ActorUserId: Admin.Id, Detail: "contract probe 2"));
        });
    }

    private static async Task<string> RowsOf(CompanyAuditedWork work)
    {
        await using var cmd = new Npgsql.NpgsqlCommand(Counts, work.Connection, work.Transaction);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private static List<string> Differences(string before, string after)
    {
        var b = before.Split(';', StringSplitOptions.RemoveEmptyEntries).ToDictionary(x => x.Split('=')[0], x => x.Split('=')[1]);
        return [.. after.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')).Where(p => b.GetValueOrDefault(p[0]) != p[1]).Select(p => p[0])];
    }

    [PostgresFact]
    public async Task A_recording_counter_sees_exactly_one_count_per_kind_and_source_in_one_transaction_and_none_on_a_repeated_key()
    {
        await Prepare();
        var counter = new RecordingCounter();
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        await Tx.ExecuteAsync(Company.Id, async work =>
        {
            await counter.RecordOnceAsync(work, "commdoc", a);
            await counter.RecordOnceAsync(work, "commdoc", b);
            await counter.RecordOnceAsync(work, "commdoc", a);                                                   // a replay of the same key
            await counter.RecordOnceAsync(work, "stockdoc", a);                                                  // same source id, another kind: another key
            await work.AppendAuditAsync(new AuditEventData(1999, ActorUserId: Admin.Id, Detail: "contract probe"));
        });
        Assert.Equal([("commdoc", a), ("commdoc", b), ("stockdoc", a)], counter.Counted);                        // exactly one count per (kind, source id)
        Assert.Equal(4, counter.Calls);
    }

    [PostgresFact]
    public async Task A_throwing_counter_propagates_out_of_the_transaction_and_nothing_of_it_is_committed()
    {
        await Prepare();
        var counter = new ThrowingCounter();
        var branch = Guid.NewGuid();
        var (company, system) = (await CompanyRows(), await SystemRows());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Tx.ExecuteAsync(Company.Id, async work =>
        {
            await using (var ins = new Npgsql.NpgsqlCommand($"INSERT INTO {Br.Table} ({Br.Id}, {Br.Code}, {Br.NameEn}, {Br.IsActive}, {Br.IsMain}, {Br.ActivationEpoch}, {Br.Revision}, {Br.CreatedAtUtc}, {Br.UpdatedAtUtc}) VALUES ('{branch}', 'CNT', 'CNT', true, false, 1, 1, now(), now())", work.Connection, work.Transaction))
                await ins.ExecuteNonQueryAsync();
            await work.AppendAuditAsync(new AuditEventData(1999, ActorUserId: Admin.Id, Detail: "before the counter"));
            await counter.RecordOnceAsync(work, "commdoc", Guid.NewGuid());                                      // the business change and its audit event were written; the counter then refuses
        }));
        Assert.Equal("counter refused", ex.Message);                                                              // propagated unchanged, not swallowed or translated

        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Br.Table} WHERE {Br.Id} = '{branch}'"));        // the business row is not there
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = 1999")); // nor its audit event
        Assert.Equal((company, system), (await CompanyRows(), await SystemRows()));                               // no table of either database changed

        // control: the very same transaction with a counter that does not throw commits both
        await Tx.ExecuteAsync(Company.Id, async work =>
        {
            await using (var ins = new Npgsql.NpgsqlCommand($"INSERT INTO {Br.Table} ({Br.Id}, {Br.Code}, {Br.NameEn}, {Br.IsActive}, {Br.IsMain}, {Br.ActivationEpoch}, {Br.Revision}, {Br.CreatedAtUtc}, {Br.UpdatedAtUtc}) VALUES ('{branch}', 'CNT', 'CNT', true, false, 1, 1, now(), now())", work.Connection, work.Transaction))
                await ins.ExecuteNonQueryAsync();
            await work.AppendAuditAsync(new AuditEventData(1999, ActorUserId: Admin.Id, Detail: "before the counter"));
            await new NoOpPostedBusinessTransactionCounter().RecordOnceAsync(work, "commdoc", Guid.NewGuid());
        });
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Br.Table} WHERE {Br.Id} = '{branch}'"));
    }
}
