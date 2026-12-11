using System.Net;
using System.Security.Cryptography;
using Hasm.Licensing.Contracts;
using Hasm.Licensing.Service.Core;
using Hasm.Licensing.Service.Signing;
using Npgsql;

namespace Hasm.Database.IntegrationTests
{
    // Constant required by the linked PostgresClusterIdentity (the disposable-database prefix).
    internal static class PostgresTestEnvironment { public const string DatabasePrefix = "hasm_test_"; }
}

namespace Hasm.Licensing.Service.Tests
{
    /// <summary>Safety gate identical in strength to the HASM PostgreSQL tests: acknowledgement, loopback, and the server proves it is the disposable 5433 cluster.</summary>
    public static class Gate
    {
        public static bool Required => Environment.GetEnvironmentVariable("HASM_REQUIRE_PG_TESTS") == "1";
        public static string NotRunText(string reason) => "PostgreSQL test not run: " + reason;

        public static string? Evaluate()
        {
            var raw = Environment.GetEnvironmentVariable("HASM_TEST_PG_ADMIN_CONNECTION");
            if (string.IsNullOrWhiteSpace(raw)) return "HASM_TEST_PG_ADMIN_CONNECTION is not set.";
            if (Environment.GetEnvironmentVariable("HASM_TEST_PG_DISPOSABLE") != "yes-this-server-is-disposable") return "Disposable acknowledgement missing.";
            var host = new NpgsqlConnectionStringBuilder(raw).Host;
            if (!(string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip)))) return "Host is not loopback.";
            return Hasm.Database.IntegrationTests.PostgresClusterIdentity.Verify(raw);
        }
    }

    public sealed class PgFactAttribute : FactAttribute
    {
        public PgFactAttribute() { var r = Gate.Evaluate(); if (r is not null && !Gate.Required) Skip = Gate.NotRunText(r); }
    }

    public sealed class PgTheoryAttribute : TheoryAttribute
    {
        public PgTheoryAttribute() { var r = Gate.Evaluate(); if (r is not null && !Gate.Required) Skip = Gate.NotRunText(r); }
    }

    public sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan d) => now += d;
    }

    /// <summary>A synthetic installation: its own P-256 key (never persisted) and a synthetic id.</summary>
    public sealed class TestInstallation : IDisposable
    {
        public ECDsa Key { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public string InstallationId => InstallationIds.Derive(Spki);
        public byte[] Spki => Key.ExportSubjectPublicKeyInfo();
        public string SpkiB64 => Canon.B64(Spki);
        public string Thumbprint => P256.ThumbprintHex(Spki);
        public string Deployment { get; init; } = "standalone";
        public static BuildInfo Build(int major = 1, string ga = "2026-06-01") => new("1.0.0", major, ga);

        public string Sign(byte[] canonical) => Canon.B64(Key.SignData(Canon.Message(SigningDomains.ActivationProof, canonical), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        public void Dispose() => Key.Dispose();
    }

    /// <summary>Test signer that can simulate a slow managed signer (Key Vault round trip).</summary>
    public sealed class DelayableSigner(LocalTestSigner inner) : IEntitlementSigner, IDisposable
    {
        public TimeSpan Delay { get; set; }
        public string KeyId => inner.KeyId;
        public byte[] PublicKeySpki => inner.PublicKeySpki;
        public async Task<byte[]> SignAsync(byte[] message, CancellationToken ct) { if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct); return await inner.SignAsync(message, ct); }
        public void Dispose() => inner.Dispose();
    }

    /// <summary>A throwaway database on the disposable cluster with the service schema applied, plus fully wired services (test signer, test pepper).</summary>
    public sealed class Harness : IAsyncDisposable
    {
        public NpgsqlDataSource Db = null!;
        private string name = "";
        private string adminCs = "";
        public string AdminConnection => adminCs;
        public string DatabaseName => name;
        public TestClock Clock { get; } = new();
        public LicensingOptions Options { get; } = new() { AttemptsPerSource = 100000, AttemptsGlobal = 100000 };
        public DelayableSigner Signer { get; private set; } = null!;
        public TimeSpan SignDelay { get => Signer.Delay; set => Signer.Delay = value; }
        public SignerRegistry Signers { get; private set; } = null!;
        public KeyStore Keys { get; private set; } = null!;
        public ActivationService Activation { get; private set; } = null!;
        public LicenceAdminService Admin { get; private set; } = null!;
        public byte[] Pepper { get; } = RandomNumberGenerator.GetBytes(32);
        public IRateLimiter Limiter { get; set; } = new NoRateLimiter();
        private readonly List<IEntitlementSigner> extraSigners = [];

        public static async Task<Harness> CreateAsync()
        {
            var reason = Gate.Evaluate();
            if (reason is not null) throw new InvalidOperationException("PostgreSQL gate closed: " + reason);
            var h = new Harness();
            h.adminCs = Environment.GetEnvironmentVariable("HASM_TEST_PG_ADMIN_CONNECTION")!;
            h.name = "hasm_test_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(10)).ToLowerInvariant();
            await using (var admin = new NpgsqlConnection(h.adminCs))
            {
                await admin.OpenAsync();
                await using var cmd = new NpgsqlCommand($"CREATE DATABASE {h.name}", admin);
                await cmd.ExecuteNonQueryAsync();
            }
            var b = new NpgsqlConnectionStringBuilder(h.adminCs) { Database = h.name, MaxPoolSize = 80 };
            h.Db = NpgsqlDataSource.Create(b.ConnectionString);
            await ServiceSchema.ApplyAsync(h.Db);
            h.Signer = new DelayableSigner(new LocalTestSigner("test-key-1"));
            h.Wire();
            await h.Keys.RegisterActiveAsync(h.Signer, "test");
            return h;
        }

        private void Wire()
        {
            Signers = new SignerRegistry([Signer, .. extraSigners]);
            Keys = new KeyStore(Db, Signers, Clock);
            Activation = new ActivationService(Db, Keys, new StaticPepperProvider(Pepper), new DelegatingLimiter(this), Clock, Options);
            Admin = new LicenceAdminService(Db, new StaticPepperProvider(Pepper), Clock);
        }

        private sealed class DelegatingLimiter(Harness h) : IRateLimiter { public bool Allow(string scope, string key) => h.Limiter.Allow(scope, key); }

        public async Task RotateAsync(string newKeyId)
        {
            var s = new DelayableSigner(new LocalTestSigner(newKeyId));
            extraSigners.Add(s);
            Wire();
            await Keys.RegisterActiveAsync(s, "test");
        }

        public static LicenceTerms Perpetual(int max = 2, int major = 1, string product = "HASM") => new(
            Guid.NewGuid(), product, "perpetual", "standalone", max, "standard", "multi_currency,reports", 3, "named", 5, "none", major,
            new DateTime(2028, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2029, 1, 1, 0, 0, 0, DateTimeKind.Utc), null, null, null, null, null);

        public static LicenceTerms Subscription(int max = 1) => new(
            Guid.NewGuid(), "HASM", "subscription", "standalone", max, "standard", "reports", 2, "concurrent", 3, "none", 0,
            null, null, new DateTime(2028, 3, 1, 0, 0, 0, DateTimeKind.Utc), 30, 30, 60, 30);

        public async Task<(Guid Licence, Guid CodeId, string Code)> NewLicenceWithCodeAsync(LicenceTerms? terms = null, int useLimit = 1)
        {
            var lic = await Admin.CreateLicenceAsync(terms ?? Perpetual(), "tester");
            var (id, code) = await Admin.IssueCodeAsync(lic, "tester", useLimit);
            return (lic, id, code);
        }

        public async Task<string> ChallengeAsync(TestInstallation i) => (await Activation.CreateChallengeAsync(new ChallengeRequest(i.InstallationId), RequestSource.Local)).ChallengeId;

        /// <summary>Builds a correctly signed activation request (fresh challenge unless given).</summary>
        public async Task<ActivationRequest> SignedActivationAsync(TestInstallation i, string code, BuildInfo? build = null, string? requestId = null, string? product = null)
        {
            var ch = await Activation.CreateChallengeAsync(new ChallengeRequest(i.InstallationId), RequestSource.Local);
            var unsigned = new ActivationRequest(requestId ?? "req-" + Guid.NewGuid().ToString("N")[..16], code, ch.ChallengeId,
                new InstallationInfo(i.SpkiB64, i.InstallationId, "file", i.Deployment), product ?? "HASM", build ?? TestInstallation.Build(), "");
            return unsigned with { Proof = i.Sign(ProofMessages.Activate(unsigned, ch.Nonce)) };
        }

        public async Task<(RefreshRequest Req, string Nonce)> SignedRefreshAsync(TestInstallation i, Guid activationId, string op = "refresh", int serial = 1, string? requestId = null)
        {
            var ch = await Activation.CreateChallengeAsync(new ChallengeRequest(i.InstallationId), RequestSource.Local);
            var u = new RefreshRequest(requestId ?? "req-" + Guid.NewGuid().ToString("N")[..16], ch.ChallengeId, serial, TestInstallation.Build(), "");
            return (u with { Proof = i.Sign(ProofMessages.Refresh(op, activationId.ToString(), u, ch.Nonce)) }, ch.Nonce);
        }

        public async Task<ReleaseRequest> SignedReleaseAsync(TestInstallation i, Guid activationId, Guid caseId)
        {
            var ch = await Activation.CreateChallengeAsync(new ChallengeRequest(i.InstallationId), RequestSource.Local);
            var u = new ReleaseRequest("req-" + Guid.NewGuid().ToString("N")[..16], ch.ChallengeId, caseId.ToString(), "");
            return u with { Proof = i.Sign(ProofMessages.Release(activationId.ToString(), u, ch.Nonce)) };
        }

        public async Task<T> ScalarAsync<T>(string sql, params object[] p)
        {
            await using var c = await Db.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand(sql, c);
            foreach (var v in p) cmd.Parameters.Add(new NpgsqlParameter { Value = v });
            return (T)Convert.ChangeType((await cmd.ExecuteScalarAsync())!, typeof(T));
        }

        public async Task ExecAsync(string sql, params object[] p)
        {
            await using var c = await Db.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand(sql, c);
            foreach (var v in p) cmd.Parameters.Add(new NpgsqlParameter { Value = v });
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<IReadOnlyList<TrustedKey>> TrustedAsync() => await Keys.ListAsync();

        public async ValueTask DisposeAsync()
        {
            Db?.Dispose();
            NpgsqlConnection.ClearAllPools();
            if (name.StartsWith("hasm_test_", StringComparison.Ordinal))
            {
                await using var admin = new NpgsqlConnection(adminCs);
                await admin.OpenAsync();
                await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin);
                await cmd.ExecuteNonQueryAsync();
            }
            Signer?.Dispose();
            foreach (var s in extraSigners.OfType<IDisposable>()) s.Dispose();
        }
    }
}
