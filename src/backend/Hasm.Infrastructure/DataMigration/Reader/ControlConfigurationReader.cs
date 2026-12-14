using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.Receivables;
using Npgsql;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequePolicyVersion;
using IAV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingVersion;
using IAG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingGroup;
using KC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialIssueCounter;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using PR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PartyRole;
using Ver = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersion;
using VerLine = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersionLine;

namespace Hasm.Infrastructure.DataMigration.Reader;

/// <summary>
/// LW-M19 M-A (T-MIG-001, Phase 3.27 M2b, design section 11 "the Npgsql reader that fills it is NOT implemented"): fills the pure <see cref="ControlConfigurationSnapshot"/> from the company database. STRICTLY READ-ONLY: one
/// <c>READ ONLY</c> repeatable-read transaction, SELECT statements only over EXISTING tables (party roles, commercial accounting mapping versions and lines, inventory accounting versions and groups, cheque policy versions); no new schema, no
/// write, no audit row, no permission check (the caller is the inert analysis endpoint class, which authorizes before it calls). Account references are returned as chart CODES (compared ordinally, never by name or sign).
/// Every row is read, active or not and current or historical (design 2: the classification never fails open). "Current" is the highest version number of the mapping and of the inventory accounting; <c>CreatesCustomerReceivable</c> comes from the
/// allocation allow-list <see cref="IAllocatableDocumentTypes"/> (receivable direction, not a credit-source type): a type that is not on the list is NOT a receivable-creating type (fail closed: it adds no candidate).
/// </summary>
public sealed class ControlConfigurationReader(CompanyDatabaseResolver resolver, IAllocatableDocumentTypes allocatable) : IControlConfigurationSource
{
    public async Task<ControlConfigurationSnapshot> ReadAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);

        var roles = new List<PartyRoleConfig>();
        await using (var c = new NpgsqlCommand(
            $"SELECT p.{LP.Code}, r.{PR.Role}, r.{PR.IsActive}, a.{A.Code} FROM {PR.Table} r JOIN {LP.Table} p ON p.{LP.Id} = r.{PR.PartyId} LEFT JOIN {A.Table} a ON a.{A.Id} = r.{PR.ControlAccountId} " +
            $"ORDER BY p.{LP.Code}, r.{PR.Role}", conn, tx))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                roles.Add(new PartyRoleConfig(r.GetString(0), (ControlPartyRole)r.GetInt16(1), r.GetBoolean(2), r.IsDBNull(3) ? null : r.GetString(3)));

        var mappingRows = new List<(long Version, MappingLineConfig Line)>();
        await using (var c = new NpgsqlCommand(
            $"SELECT v.{Ver.Version}, l.{VerLine.DocType}, ra.{A.Code}, ua.{A.Code} FROM {VerLine.Table} l JOIN {Ver.Table} v ON v.{Ver.Id} = l.{VerLine.VersionId} " +
            $"LEFT JOIN {A.Table} ra ON ra.{A.Id} = l.{VerLine.ReceivableAccountId} LEFT JOIN {A.Table} ua ON ua.{A.Id} = l.{VerLine.UnbilledReceivableAccountId} ORDER BY v.{Ver.Version}, l.{VerLine.DocType}", conn, tx))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var docType = r.GetString(1);
                var cls = allocatable.ClassificationOf(docType);
                var creates = cls is { Direction: AllocationDirection.Receivable, MaySource: false };
                mappingRows.Add((r.GetInt64(0), new MappingLineConfig(docType, creates, r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3))));
            }
        var currentMapping = mappingRows.Count == 0 ? 0L : mappingRows.Max(x => x.Version);
        var mappings = mappingRows.GroupBy(x => x.Version).OrderBy(g => g.Key)
            .Select(g => new CommercialMappingVersionConfig(g.Key, g.Key == currentMapping, [.. g.Select(x => x.Line)])).ToList();

        var groups = new Dictionary<Guid, List<string>>();
        await using (var c = new NpgsqlCommand($"SELECT g.{IAG.VersionId}, a.{A.Code} FROM {IAG.Table} g JOIN {A.Table} a ON a.{A.Id} = g.{IAG.AccountId} ORDER BY a.{A.Code}", conn, tx))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var id = r.GetGuid(0);
                if (!groups.TryGetValue(id, out var list)) groups[id] = list = [];
                list.Add(r.GetString(1));
            }

        var inventory = new List<(Guid Id, InventoryAccountingVersionConfig Cfg)>();
        await using (var c = new NpgsqlCommand(
            $"SELECT v.{IAV.Id}, v.{IAV.VersionNo}, d.{A.Code}, o.{A.Code}, rc.{A.Code}, ic.{A.Code}, ac.{A.Code}, vr.{A.Code}, kc.{A.Code} FROM {IAV.Table} v " +
            $"LEFT JOIN {A.Table} d ON d.{A.Id} = v.{IAV.DefaultAccountId} LEFT JOIN {A.Table} o ON o.{A.Id} = v.{IAV.ObligationAccountId} LEFT JOIN {A.Table} rc ON rc.{A.Id} = v.{IAV.ReceiptCounterAccountId} " +
            $"LEFT JOIN {A.Table} ic ON ic.{A.Id} = v.{IAV.IssueCounterAccountId} LEFT JOIN {A.Table} ac ON ac.{A.Id} = v.{IAV.AdjustmentCounterAccountId} LEFT JOIN {A.Table} vr ON vr.{A.Id} = v.{IAV.VarianceAccountId} " +
            $"LEFT JOIN {A.Table} kc ON kc.{A.Id} = v.{KC.AccountId} ORDER BY v.{IAV.VersionNo}", conn, tx))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
                var id = r.GetGuid(0);
                inventory.Add((id, new InventoryAccountingVersionConfig(r.GetInt64(1), false, S(2), groups.TryGetValue(id, out var g) ? [.. g] : [], S(3), S(4), S(5), S(6), S(7), S(8))));
            }
        var currentInventory = inventory.Count == 0 ? 0L : inventory.Max(x => x.Cfg.Version);
        var inventoryVersions = inventory.Select(x => x.Cfg with { IsCurrent = x.Cfg.Version == currentInventory }).ToList();

        var cheques = new List<ChequePolicyVersionConfig>();
        await using (var c = new NpgsqlCommand(
            $"SELECT p.{CP.Version}, ra.{A.Code}, uc.{A.Code}, rt.{A.Code} FROM {CP.Table} p LEFT JOIN {A.Table} ra ON ra.{A.Id} = p.{CP.ReceivableAccountId} " +
            $"LEFT JOIN {A.Table} uc ON uc.{A.Id} = p.{CP.UnderCollectionAccountId} LEFT JOIN {A.Table} rt ON rt.{A.Id} = p.{CP.ReturnedAccountId} ORDER BY p.{CP.Version}", conn, tx))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                cheques.Add(new ChequePolicyVersionConfig(r.GetInt64(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3)));

        await tx.RollbackAsync(ct);   // nothing was written; the rollback ends the read-only transaction
        return new ControlConfigurationSnapshot(roles, mappings, inventoryVersions, cheques);
    }
}
