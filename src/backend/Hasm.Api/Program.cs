using System.Reflection;
using Hasm.Api.Access;
using Hasm.Api.Auth;
using Hasm.Api.Company;
using Hasm.Api.Hosting;
using Hasm.Api.Inbox;
using Hasm.Api.LocalWork;
using Hasm.Api.Notes;
using Hasm.Api.Preferences;
using Hasm.Infrastructure.Attachments;

// Windows Service mode is detected from the Service Control Manager only; in console mode and under tests nothing changes.
var serviceMode = WindowsServiceHost.IsServiceMode();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = serviceMode ? WindowsServiceHost.ServiceArgs(args) : args, ContentRootPath = serviceMode ? AppContext.BaseDirectory : null });
if (serviceMode) WindowsServiceHost.Configure(builder);
// Phase 4.6 S2 (P1): every other run mode logs through redacting console/debug providers (no Event Log, no exception objects).
else RedactingLoggerProvider.ConfigureNonServiceLogging(builder.Logging);

// Production composition: refuse weakening opt-outs and a wildcard host filter (strict in service mode; see ProductionConfigGuard).
ProductionConfigGuard.Enforce(builder.Configuration, serviceMode);

// Forwarded client-address headers are trusted only from explicitly configured proxies (Hasm:ReverseProxy); invalid or unsafe
// settings stop the process at startup.
var reverseProxy = ReverseProxyOptions.FromConfiguration(builder.Configuration);

// Allowed browser/desktop origins come from configuration (Cors:AllowedOrigins); none are hardcoded.
var corsSection = builder.Configuration.GetSection("Cors:AllowedOrigins");
// A single scalar value (e.g. "a,b" in Cors__AllowedOrigins) would bind to an empty list and silently disable CORS: refuse it loudly.
if (!string.IsNullOrEmpty(corsSection.Value))   // an empty value is how an empty JSON array ([]) is represented
    throw new InvalidOperationException("Cors:AllowedOrigins must be a list (Cors__AllowedOrigins__0, Cors__AllowedOrigins__1, ...), not a single or comma-separated value.");
var allowedOrigins = corsSection.Get<string[]>() ?? [];
// Fail closed: every entry must equal its own canonical form scheme://host[:port] (http/https, lower case, no whitespace, path, query,
// fragment, userinfo, wildcard, trailing dot or explicit default port), otherwise the process stops.
foreach (var origin in allowedOrigins)
{
    var valid = Uri.TryCreate(origin, UriKind.Absolute, out var u)
        && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps)
        && !u.Host.EndsWith('.')
        && origin == $"{u.Scheme}://{u.Host}{(u.IsDefaultPort ? "" : ":" + u.Port)}";
    if (!valid)
        throw new InvalidOperationException("Cors:AllowedOrigins must contain only exact origins such as https://host:port (lower case, no default port, trailing dot, path, wildcard or whitespace).");
}
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            // Credentials are allowed only for the explicitly configured origins (Web cookie sessions).
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials().WithExposedHeaders("Retry-After", "ETag");
        }
    }));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ReadinessService>(sp => new ReadinessService(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ILogger<ReadinessService>>(), sp.GetRequiredService<TimeProvider>()));
builder.Services.AddHasmAudit(builder.Configuration);
builder.Services.AddHasmAuthentication(builder.Configuration);
builder.Services.AddHasmAccess(builder.Configuration);
builder.Services.AddHasmCompanyRuntime(builder.Configuration);
builder.Services.AddHasmCompanyConfiguration(builder.Configuration);
builder.Services.AddHasmBranches();
builder.Services.AddHasmWarehouses();
builder.Services.AddHasmCashAccounts();
builder.Services.AddHasmChequeRead();
builder.Services.AddHasmReceivablesRead();
builder.Services.AddHasmAllocationRead();   // LW-M14 M-F
builder.Services.AddHasmAllocationWrites();   // FIN-02: CLOSED gate (501 allocation_writes_not_enabled), approval authority denies everyone
builder.Services.AddHasmChequeWrites();   // FIN-11: CLOSED gate (501 cheque_writes_not_enabled)
builder.Services.AddHasmReceivableCreditLimit();   // FIN-03: warn-only (3.17 Q-R6), outcome always NotEvaluated
builder.Services.AddHasmOpenItemsExport();   // FIN-01: LW-M17
builder.Services.AddHasmStatementSourceStore(builder.Configuration);   // FIN-13: only when Reconciliation:StatementSourceDirectory is configured; else 501
builder.Services.AddHasmCashVouchers();
builder.Services.AddHasmCashTransfers();
builder.Services.AddHasmTaxes(builder.Configuration);
builder.Services.AddHasmPricing();
builder.Services.AddHasmCommercial();
builder.Services.AddHasmDocumentMovementReport();   // LW-M14 M-A
builder.Services.AddHasmDailyTransactionReport();   // LW-M14 M-B
builder.Services.AddHasmEntityLookup();   // N-4b
builder.Services.AddHasmDocumentFlow();   // LW-M14 M-I
builder.Services.AddHasmPartyRoles();
builder.Services.AddHasmAttachments(builder.Configuration);
builder.Services.AddAttachmentRetention();
builder.Services.AddHasmInventory();
builder.Services.AddHasmStockDocuments();
builder.Services.AddHasmInventoryAccounting();
builder.Services.AddHasmStockPosting();
builder.Services.AddHasmStockBalances();
builder.Services.AddHasmPrintApi();
builder.Services.AddHasmPrintSources();   // LW-M14 M-C (decorates the print source registered above)
builder.Services.AddHasmCommercialPrintSource();   // LW-M14 M-D
builder.Services.AddHasmBankReconciliationApi();
builder.Services.AddHasmBankReconciliationReport();   // LW-M14 M-E
builder.Services.AddHasmRecurringApi();
builder.Services.AddHasmRecurringScheduler(builder.Configuration);   // Q-L17: Q-L2 tick driver + advisory lease; hosted service OFF by default (Recurring:Scheduler:Enabled)
builder.Services.AddHasmStockTracking();
builder.Services.AddHasmTrackingReports();   // LW-M14 M-G
builder.Services.AddHasmMinStock();
builder.Services.AddHasmFlowModePolicy();
builder.Services.AddHasmCommercialAccounting();
builder.Services.AddHasmStocktakes();
builder.Services.AddHasmStockAdjustments();
builder.Services.AddHasmNegativeStock();
builder.Services.AddHasmFiscalCalendar();
builder.Services.AddHasmChartOfAccounts();
builder.Services.AddHasmLedger();
builder.Services.AddHasmNumberingRegister();   // LW-M14 M-H (needs the ledger numbering service)
builder.Services.AddHasmImports(builder.Configuration);
builder.Services.AddHasmMigrationAnalysis();   // DATA-09: runner with the calendar reader; gate OFF, route NOT mapped (waits for the 0049 authorization)
builder.Services.AddHasmFinancialStatements();
builder.Services.AddHasmParties(builder.Configuration);
builder.Services.AddHasmPreferences(builder.Configuration);
builder.Services.AddHasmPersonalNotes(builder.Configuration);
builder.Services.AddHasmInbox();
builder.Services.AddHasmOfflineDrafts();   // Q-L17: offline-draft dry run (LB-3 REQUEST-001); no write, no new permission code
// LW-M13 read-only reports and static templates (reviewed wiring; purchase and sales document endpoints and the purchase mapping drafts stay unwired, guarded by the foundation pins)
builder.Services.AddHasmCommercialReconciliation();
builder.Services.AddHasmInterBranch();
builder.Services.AddHasmPurchaseDocuments();   // LW-M13 M-D: purchase header and entered prices (company.purchasing.*; no preset holds them yet)
builder.Services.AddHasmPurchaseAccounting();   // LW-M13 M-E: purchase accounting mapping drafts and approval (INERT: posts nothing; company.purchasemappings.*)
builder.Services.AddHasmSalesDocuments();   // LW-M13 M-F: INERT (production registers no sales document type, every id answers 404)
builder.Services.AddHasmReportEndpoints();
// Decimal amounts and rates may be sent as exact JSON strings ("100.1250"): the shared frontend never routes money through floating point.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString);

var app = builder.Build();

app.UseHasmReverseProxy(reverseProxy);
app.UseHasmExceptionHandling();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseCors();
app.UseHasmResponseHardening();
app.UseHasmCsrfProtection();
app.UseHasmNulCharacterGuard();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/v1/health", () => Results.Ok(new
{
    status = "healthy",
    service = "hasm-api",
    version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0",
}));

// Readiness (QA-05): unlike /health (liveness, unchanged) this says whether the system database can be reached, so a "healthy" process that cannot sign anyone in is visible. Anonymous, coarse, no internals.
app.MapGet("/api/v1/health/ready", async (ReadinessService readiness, HttpContext http) =>
{
    var result = await readiness.CheckAsync();   // cached for 3 s and single-flight: an anonymous flood cannot open database connections
    http.Response.Headers.CacheControl = "no-store";
    if (!result.IsReady && result.Transient) http.Response.Headers.RetryAfter = "5";
    return Results.Json(new { status = result.State, service = "hasm-api" }, statusCode: result.IsReady ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
});

app.MapAuthEndpoints();
app.MapAccessEndpoints();
app.MapCompanyConfigurationEndpoints();
app.MapBranchEndpoints();
app.MapWarehouseEndpoints();
app.MapCashAccountEndpoints();
app.MapChequeReadEndpoints();
app.MapReceivablesReadEndpoints();
app.MapOpenItemsExportEndpoints();
app.MapChequeWriteEndpoints();
app.MapCashVoucherEndpoints();
app.MapCashTransferEndpoints();
app.MapTaxEndpoints();
app.MapPricingEndpoints();
app.MapCommercialEndpoints();
app.MapPartyRoleEndpoints();
app.MapAttachmentEndpoints();
app.MapAttachmentRetentionEndpoints();
app.MapInventoryEndpoints();
app.MapStockDocumentEndpoints();
app.MapStockPostingEndpoints();
app.MapStockBalanceEndpoints();
app.MapHasmPrintApi();
app.MapHasmBankReconciliationApi();
app.MapHasmRecurringApi();
app.MapStockTrackingEndpoints();
app.MapMinStockEndpoints();
app.MapFlowModePolicyEndpoints();
app.MapCommercialAccountingEndpoints();
app.MapStocktakeEndpoints();
app.MapStockAdjustmentEndpoints();
app.MapNegativeStockEndpoints();
app.MapInventoryAccountingEndpoints();
app.MapFiscalEndpoints();
app.MapAccountEndpoints();
app.MapNumberingEndpoints();
app.MapExchangeRateEndpoints();
app.MapCostCenterEndpoints();
app.MapApprovalPolicyEndpoints();
app.MapJournalEndpoints();
app.MapCostCenterPolicyEndpoints();
app.MapFiscalClosingEndpoints();
app.MapLedgerReportEndpoints();
app.MapReportDiscoveryEndpoints();
app.MapAggregationEndpoints();
app.MapFinancialStatementEndpoints();
app.MapImportEndpoints();
app.MapPartyEndpoints();
app.MapPreferenceEndpoints();
app.MapPersonalNoteEndpoints();
app.MapInboxEndpoints();
app.MapHasmOfflineDrafts();   // Q-L17: GET drafts/eligible-types, POST drafts/validate (dry run)
app.MapCommercialReconciliationEndpoints();
app.MapMigrationTemplateEndpoints();
app.MapInterBranchEndpoints();
app.MapPurchaseDocumentEndpoints();   // LW-M13 M-D
app.MapPurchaseAccountingEndpoints();   // LW-M13 M-E
app.MapSalesDocumentEndpoints();   // LW-M13 M-F
app.MapHasmReportEndpoints();
// LW-M14 read-only route groups (T-ADM-003 step 2; permissions per D-638, catalogue-only, in no preset)
app.MapDocumentMovementEndpoints();
app.MapDailyTransactionEndpoints();
app.MapPrintStandardTemplateEndpoints();
app.MapBankReconciliationReportEndpoints();
app.MapAllocationReadEndpoints();
app.MapAllocationEndpoints();   // FIN-02: every route answers 501 while the write gate is closed
app.MapTrackingReportEndpoints();
app.MapNumberingRegisterEndpoints();
app.MapDocumentFlowEndpoints();
app.MapEntityLookupEndpoints();   // N-4b

app.Run();

// Exposed for WebApplicationFactory in integration tests.
public partial class Program;
