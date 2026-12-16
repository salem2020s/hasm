using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared plumbing of the PostgreSQL classes of the company migration chain 0077 to 0082 (review L-3 follow-up, docs/strategy/mig/final/company/PG-REGISTRY-REQUEST-0077-0082.md). Every statement runs as the OWNER of a disposable company database
/// (the triggers and constraints apply to the owner too) unless a test opens the runtime role through <see cref="AsRuntime"/>. A mutant is a trigger switched off by the test itself: the refused statement must then succeed, which proves the test exercises that guard.
/// </summary>
public abstract class ChainPgTestBase : InventoryTestBase
{
    protected const string Guard = "P0001", Check = "23514", Unique = "23505", Privilege = "42501", ForeignKey = "23503";

    /// <summary>The SQLSTATE and message of the failure of the statements run in ONE transaction as the owner (State null = committed).</summary>
    protected async Task<(string? State, string? Message)> Run(params string[] statements)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        return await RunOn(conn, statements);
    }

    protected static async Task<(string? State, string? Message)> RunOn(NpgsqlConnection conn, params string[] statements)
    {
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return (null, null);
        }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    protected async Task Committed(params string[] statements)
    {
        var (state, message) = await Run(statements);
        Assert.True(state is null, $"{state}: {message}");
    }

    protected async Task Refused(string state, string? messagePart, params string[] statements)
    {
        var (s, m) = await Run(statements);
        Assert.Equal(state, s);
        if (messagePart is not null) Assert.Contains(messagePart, m);
    }

    /// <summary>Mutant: the named trigger is switched off (owner DDL on the disposable database), so a test whose guard it is must then see the statement succeed.</summary>
    protected Task Off(string table, string trigger) => Sql($"ALTER TABLE {table} DISABLE TRIGGER {trigger}");

    protected static string Q(Guid id) => $"'{id}'";

    protected async Task<NpgsqlConnection> AsRuntime()
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    private int seq;

    /// <summary>An active goods item (type 1) with an untracked base unit.</summary>
    protected async Task<Guid> NewGoodsItem(int type = 1, bool lot = false, bool serial = false, bool expiry = false)
    {
        var code = "CH" + Interlocked.Increment(ref seq) + type + (lot ? "L" : "") + (serial ? "S" : "") + (expiry ? "E" : "");
        var u = Ok(await Inv.CreateUnitAsync(Admin.Id, Company.Id, new UnitInput("PCS-" + code, "وحدة", "Piece", serial ? 0 : 3)));
        var g = Ok(await Inv.CreateGroupAsync(Admin.Id, Company.Id, new ItemGroupInput("G-" + code, "مجموعة", "Group", null, 1)));
        return Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, "صنف", "Item", type, g.Id, u.Id, null, null, lot, serial, expiry, null, []))).Id;
    }

    private CompanyWarehouseService? warehouseService;

    protected async Task<Guid> NewWarehouse()
    {
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        warehouseService ??= new CompanyWarehouseService(Resolver, tx, new WarehouseLimitPolicy(50), Clock);
        var main = (await Main()).Id;
        var code = "CW" + Interlocked.Increment(ref seq);
        return Ok(await warehouseService.CreateAsync(Admin.Id, Company.Id, new WarehouseInput(code, main, "مستودع", "Warehouse " + code, null, null, null, null, null, null, null, null))).Id;
    }

    /// <summary>The grants the role really holds equal the catalogue rows (review L-5): no violation and every required access, as SalesFoundationRuntimeRoleTests assert.</summary>
    protected async Task AssertGrants(NpgsqlConnection runtime)
    {
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(runtime, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(runtime, role));
    }
}
