# Phase 4.6 S2 audit report (LW-47 task 6): log sinks, logging call sites and health endpoint content

Read-only analysis of `src/backend/Hasm.Api` and `src/backend/Hasm.Admin` at the head of branch `local/LW-47` (base `origin/main`). No production file was changed. Method: grep of `ILogger`, `Log*`, `Console.*`, `AddProvider`, `EventLog`, `Trace.`, `.Message`, then reading each hit in context. Line numbers are those of this checkout. Nothing here was executed: the reproduction in section 4 is a SKETCH, not a run test.

## 1. Inventory

### 1.1 Log sinks

| Sink | Where | Redacted? |
|---|---|---|
| Daily protected file `hasm-yyyyMMdd.log` (`DailyFileLoggerProvider`) | `Hosting/WindowsServiceHost.cs:268-357`; message goes through `LogRedactor.RedactText` (line 352), category and message are `Neutralise`d, an exception contributes its TYPE only (line 353) | **Yes**, but ONLY in Windows-service mode |
| Default host providers (Console, Debug, and on Windows the Event Log) | `Program.cs:13-14`: `WindowsServiceHost.Configure(builder)` (which calls `ClearProviders()` then adds only the file provider, `WindowsServiceHost.cs:244-248`) runs only `if (serviceMode)`. Otherwise `WebApplication.CreateBuilder` keeps the framework defaults | **No** in every non-service run (developer run, `dotnet Hasm.Api.dll` from a shell, the Windows preview scripts that start the API "from a clean shell") |
| `Console.Error` in `LogGuard` / `OnDisabled` | `WindowsServiceHost.cs:254, 276, 311, 325` | Not redacted, safe: fixed constant strings |
| `Hasm.Admin` console output (operator terminal, not a log file) | `Program.cs`, 277 `Console.*` lines, no `ILogger` | See 1.3 |
| Framework logs of the host (Kestrel, `Microsoft.AspNetCore.Hosting.Diagnostics`, `ExceptionHandlerMiddleware`) | produced by ASP.NET Core itself; `app.UseExceptionHandler` is installed at `Auth/HasmAuthentication.cs:194` and the middleware logs the caught exception at Error level | Redacted (message) and type-only (exception) in service mode; **unredacted full exception text and stack in non-service mode** |

No custom provider other than `DailyFileLoggerProvider` exists in Api or Admin. `Admin` never creates a logger (`ILogger` has no hit in `Hasm.Admin`).

### 1.2 Logging call sites in `Hasm.Api` (every `Log*` call; there are 9)

| File:line | Call | Class |
|---|---|---|
| `Auth/HasmAuthentication.cs:175` | `LogError("company.unavailable code={Code}", ex.Code)` | safe (constant text plus a short code) |
| `Auth/HasmAuthentication.cs:182` | `LogError("audit.unavailable code={Code}", ex.Code)` | safe |
| `Auth/HasmAuthentication.cs:189` | `LogError("encryption.unavailable code={Code}", ex.Code)` | safe |
| `Auth/HasmAuthentication.cs:234` | `LogWarning("... ({ErrorType}) ...", ex.GetType().Name)` | safe (type name only) |
| `Auth/HasmAuthentication.cs:248, 250` | `LogWarning("... failed ({ErrorType}).", ex.GetType().Name)` | safe |
| `Company/ImportSetup.cs:61, 64` | `LogWarning("Import maintenance ... ({ErrorType}).", ex.GetType().Name)` | safe |
| `Hosting/Readiness.cs:48` | `LogWarning("readiness.database_unavailable ({ErrorType})", ex.GetType().Name)` | safe |

All nine are constant text with a code or an exception TYPE. None formats exception text, request data, connection strings or paths. None calls `LogRedactor` itself: redaction happens only inside the file sink (1.1). In non-service mode they reach the console as they are, which is harmless for these nine.

Loggers passed into services (`Hasm.Audit`, `Hasm.Company`, `Hasm.Cash`, `Hasm.Numbering`, `Hasm.Imports` created in `AuditSetup.cs:17`, `CompanyConfigurationEndpoints.cs:27`, `CompanyRuntimeSetup.cs:28`, `CashAccountEndpoints.cs:18`, `LedgerSetup.cs:21`, `StockAdjustmentEndpoints.cs:16`, `StockDocumentEndpoints.cs:14`, `StocktakeEndpoints.cs:14`, `ImportSetup.cs:33`) are used inside `Hasm.Infrastructure` (outside the two projects of this audit). A scan of `logger?.Log*` in Infrastructure shows structured messages with ids and codes; the one that passes a whole exception is **`Inbox/InboxService.cs:74`: `logger?.LogWarning(ex, "inbox source {Source} unavailable", key(s))`** (risky in non-service mode: providers other than the file sink render the exception text and stack; the file sink renders the type only). `Identity/AuthService.cs` logs user ids, session ids and client kind (`LogInformation("auth.login outcome=success user={UserId} session={SessionId} ...")`): identifiers, not tokens; the reviewer should confirm that `SessionId` is not the bearer secret (not verified here).

### 1.3 Console writes in `Hasm.Admin/Program.cs` (277 lines)

Admin is an operator command-line tool; its output goes to the operator's terminal and is not redacted by `LogRedactor` (only the support bundle and `key-rotation-check` use the Diagnostics components). Classification:

* **Not redacted, safe (constant text, codes, counts, ids)**: the great majority, for example lines 194, 208-229, 263, 266, 291, 315-317, 596-608, 1049-1057, 1061, 1156, 1185, 1222-1224. They print fixed sentences, status codes (`ex.Code`), counts, key ids (names chosen by the operator) and run ids. The error handlers were written to print codes, not exception text (comments at 1060 and 1066 say so).
* **Not redacted, exception text printed, low risk**:
  * `Program.cs:211, 460, 505, 1044`: `Console.Error.WriteLine(ex.Message)` for `AuditConfigurationException`, `DatabaseConfigurationException`, `AuthConfigurationException`. Every throw site found in Infrastructure builds the text from constants and configuration KEY NAMES (for example `HasmDatabaseOptions.cs:231`, `AuthOptions.cs:59`), never from configured values. Safe today; the property is not enforced by a test.
  * `Program.cs:906, 987`: `{ex.Message}` of `SystemRuntimeGrantException`; the throw sites (`SystemRuntimePrivileges.cs:271, 293, 311`) are constants. Safe today.
  * `Program.cs:1840`: `finding.Message` of an audit finding (verification output). Content comes from the verifier; not reviewed line by line.
* **Not redacted, risky (arbitrary exception text), operator terminal only**:
  * `Program.cs:1068`: `$"{command} failed: {ex.GetType().Name}: {options.Scrub(ex.Message)}"` for ANY exception. `Scrub` (`SecretRedactor.Scrub`) replaces only the exact configured password strings (`Password`, `AdminPassword`, `RoleAdminPassword`); it removes no other secret and no connection-string fragments (host, user, database, key material in a parse error). Realistic content: Npgsql and IO messages (host, port, database and role names, file paths). This is the one place where free exception text reaches the console. Under a service manager or a redirected scheduled task the output can end up in a file.
  * `Program.cs:805`: `written.Error` = `e.GetType().Name + ": " + e.Message` of an `IOException` (from `Security/OfflineAdminHelpers.cs:61, 73`): contains the file path. Operator's own path, low risk.
  * `Program.cs:208, 418, 444, 1407`: print the key id or the output path the operator typed (`args[1]`): operator's own input, not a secret by design (key ids are names). Listed for completeness.

## 2. Health endpoints: content review

Two endpoints, both anonymous (`Program.cs:112-126`); there is **no authenticated variant and no component/health detail**: an authenticated caller receives exactly what an anonymous caller receives.

| Endpoint | Field | Value today | Read by | Recommendation |
|---|---|---|---|---|
| `GET /api/v1/health` | `status` | `"healthy"` constant | `HealthEndpointTests.cs:21`; `tools/loadtest/baseline.js:119` (`r.json?.status === "healthy"`); `scripts/windows-preview/upgrade-hasm.ps1:928` (regex `healthy`); `AuthApiTests.cs:151`; e2e harness `orchestrate.mjs:272`; `StatusBar`/api-client type `HealthResponse` | **keep** |
| | `service` | `"hasm-api"` constant | `HealthEndpointTests.cs:22`; frontend mocks | **keep** (constant, no deployment information) |
| | `version` | assembly version `major.minor.build` | `src/frontend/apps/web/src/statusBar/StatusBar.tsx:73` (`h.version`), `api-client` type `HealthResponse.version`; `docs/PHASE-4.4.md:241-251` states the version (and compatibility level) is public and needed BEFORE login | **keep** for now (low sensitivity, a deliberate Phase 4.4 decision). Restricting it to authenticated callers would break the login screen and the status bar and needs frontend work: not recommended without an owner decision. Do not add more fields here (host, OS, runtime, component list) |
| `GET /api/v1/health/ready` | `status` | `"ready"` or `"database_unavailable"` | `StatusBar.tsx` through `api-client` (`index.ts:1145`, only the HTTP outcome); `ReadinessTests.cs:49-79`; `upgrade-hasm.ps1:929`; `AuthApiTests.cs:145` | **keep** (coarse, no internals) |
| | `service` | `"hasm-api"` | tests/mocks | keep |
| | `Retry-After: 5` header | on transient failure | `ReadinessTests.cs` | keep |
| | HTTP 503 vs 200 | state | all of the above | keep |

Evidence that nothing sensitive leaks today: `SensitiveInformationTests.cs:21-33` asserts that neither endpoint (nor a 404 route) contains the database password, name or host; `Readiness.cs:13-15` documents and implements "no host, port, account, connection string or exception text leaves this class; only the exception type is logged"; the response is `no-store`; the probe is single-flight and cached for 3 s, so an anonymous flood does not open database connections.

Residual observations (no change recommended unless the owner wants more hardening): (a) `/health` has no `Cache-Control: no-store` (the `/ready` one does); (b) the version string is available to anyone who can reach the port (fingerprinting); (c) the future health and migration-level detail of the support bundle (`SupportBundleSections`, task 2) must stay behind authentication and must not be added to these anonymous endpoints.

## 3. Prioritised minimal changes for Cloud (not made here)

1. **P1: redact in every run mode, not only service mode.** In `Program.cs`, apply the redacting provider regardless of `serviceMode`. Smallest change: add a decorator `ILoggerProvider` (new file in `Hosting/`, for example `RedactingLoggerProvider(ILoggerProvider inner)`) whose logger calls the inner logger with a formatter that returns `LogRedactor.RedactText(formatter(state, exception))`, passes `exception: null` (log its `GetType().FullName` in the text instead), and wire it with `builder.Logging.ClearProviders(); builder.Logging.AddProvider(new RedactingLoggerProvider(new ConsoleLoggerProvider(...)))` in the non-service branch; remove the Event Log provider in that branch too. Without exception objects the framework's `ExceptionHandlerMiddleware` can no longer print message and stack. Add the test from section 4.
2. **P2: `Inbox/InboxService.cs:74`**: log the exception type, not the exception (`logger?.LogWarning("inbox source {Source} unavailable ({ErrorType})", key(s), ex.GetType().Name)`). Same pattern as the nine Api calls. (Infrastructure file: outside this package's allowed paths.)
3. **P3: `Hasm.Admin/Program.cs:1068`**: print the type and a fixed hint, or pass the scrubbed message through `LogRedactor.RedactException`/`RedactText` as well (`options.Scrub` handles only the three configured passwords): `Console.Error.WriteLine($"{command} failed: {ex.GetType().Name}: {LogRedactor.RedactText(options.Scrub(ex.Message))}")`. Same for `Program.cs:805` (`written.Error`).
4. **P4: pin the "constant message" property** of the config exceptions printed at `Program.cs:211, 460, 505, 1044, 906, 987` with a unit test that scans the `throw new *ConfigurationException(` and `SystemRuntimeGrantException(` sites for interpolated values (only the `{SectionName}` pattern allowed). Today it holds by convention only.
5. **P5 (optional): `Cache-Control: no-store` on `/api/v1/health`** (one header, same as `/ready`; `HealthEndpointTests` does not assert on headers).
6. **P6 (verification, no code)**: confirm that `AuthService` logs a session id that is not the bearer secret (`Identity/AuthService.cs:165, 218, 341, 386`).
7. The existing pin test `LogRedactorTests.Only_the_adopting_sinks_use_the_redactor_S2_S5` lists the files allowed to mention `LogRedactor`; P1 and P3 add users and must update it deliberately (see `NEEDS.md` N-1, which already requires a change there).

## 4. Highest-priority finding with a reproduction sketch (P1)

**Finding.** In non-service mode (developer runs, the Windows preview scripts that start the API from a shell, any container or `dotnet run` use) the default Console (and on Windows Event Log) providers are active and unredacted. The framework's `ExceptionHandlerMiddleware` logs every unhandled request exception at Error level WITH the exception object, so the console shows the exception message and stack. Realistic content: an Npgsql or `PostgresException` message and `Detail` (for example `Key (login)=(alice) already exists`, host and database names), a connection-string fragment in a configuration parse error, a file path. ~~The Information-level request log of the host also prints the request path and query string.~~ **Correction after the independent review (LW-47 L-5):** this report said that the host's Information-level request log prints the request path and query string; with the SHIPPED `src/backend/Hasm.Api/appsettings.json` (`Logging:LogLevel:Microsoft.AspNetCore` = `Warning`) the ASP.NET Core request logs are NOT written. They are written only where `appsettings.Development.json` applies (`Microsoft.AspNetCore` = `Information`, i.e. `ASPNETCORE_ENVIRONMENT=Development`) or where an operator lowers that level. The core finding (unredacted Console/Debug/Event Log providers outside service mode, and `ExceptionHandlerMiddleware` logging the exception object at Error) is correct; it is fixed by the S2 fix branch `claude/s2-log-redaction` (P1 to P4; P5 not applied because `CompanyRuntimeApiTests` asserts that `/api/v1/health` has no `Cache-Control` header). Secrets (passwords) are mostly absent from such messages, which is why this is P1 for privacy and operations hygiene rather than an actively exploited secret leak; the S2 promise ("every message passes the central redactor") does not hold outside service mode.

**Reproduction idea (unit/integration test sketch, not run).** In `tests/integration/Hasm.Api.Tests`, using `WebApplicationFactory<Program>` WITHOUT service mode:

```csharp
// SKETCH: needs a test-only endpoint or a route that throws; none is added here.
var sink = new List<string>();
using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => {
    b.ConfigureServices(s => s.AddSingleton<IStartupFilter>(new ThrowingEndpointFilter()));   // maps GET /boom => throw new InvalidOperationException("db failed password=Canary-Secret-123 host=internal-db")
    b.ConfigureLogging(l => l.AddProvider(new CapturingProvider(sink)));                      // provider that records formatter(state, exception) AND exception?.ToString()
});
var r = await factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }).GetAsync("/boom");
Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);                              // the response is already generic
Assert.DoesNotContain("Canary-Secret-123", string.Join("\n", sink));                         // FAILS today (exception text reaches the provider); passes after P1
```
Because a test can add its own provider, the real fix is verified by asserting that the providers actually configured by `Program.cs` (console) receive only redacted text: capture the console through `Console.SetOut` or by testing the new decorator in isolation (`RedactingLoggerProvider` given a fake inner logger, canary in message AND in `exception.Message`: assert neither reaches the inner logger).

## 5. What this report does not establish
* No logging call in `Hasm.Infrastructure`, `Hasm.Database` or other projects was fully audited (only the loggers passed into services were scanned); the 277 Admin console lines were classified by pattern and by reading all exception-text and path-bearing lines, not each of the 277 in context.
* Nothing was executed; no framework log output was captured. The claim that `ExceptionHandlerMiddleware` logs the exception object is framework behaviour known from ASP.NET Core, not verified in this checkout.
* Whether the Windows preview scripts run the API in service mode is inferred from their text (`upgrade-hasm.ps1`, `setup-test-environment.ps1`: "start the API from a clean shell"); not verified.
