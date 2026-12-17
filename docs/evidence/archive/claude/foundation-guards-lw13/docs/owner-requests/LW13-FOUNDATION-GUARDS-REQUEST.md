# LW-M13 foundation guards correction (request)

Patch: `docs/owner-requests/LW13-FOUNDATION-GUARDS.patch`, sha256 `881b5832d23541b43953538ec5cce762be33f481c2426c12d7d9d64dfb03117e` (diff of exactly two test files against origin/main 3c2edbfe).

## What and why
LW-M13 adds `src/backend/Hasm.Api/Company/PurchaseDocumentEndpoints.cs` and `SalesDocumentEndpoints.cs`. Each declares exactly `AddHasm<Purchase|Sales>Documents(this IServiceCollection)` (registering the two services) and `Map<Purchase|Sales>DocumentEndpoints(this IEndpointRouteBuilder)`. They legitimately name the service types, which trips the guards `PurchaseFoundationUnitTests.Production_is_inert_...` and `SalesFoundationUnitTests.Production_composes_no_sales_service_...`.

## Design: whitelist by name (no token blacklist)
- **Exact allow-list** (relative path, ordinal, no wildcard/prefix/namespace): purchase `Company/PurchaseDocumentEndpoints.cs` (plus the existing exact-path `Company/CommercialEndpoints.cs` composition exemption), sales `Company/SalesDocumentEndpoints.cs`. Stale check: each file exists and contains both pinned extension names.
- **Allow-listed files (raw text, no comment stripper):** exactly ONE type declaration, the pinned `static class <K>DocumentEndpoints` (no second class, nested type, record, struct, enum, interface or delegate); the set of extension declarations (name plus receiver type) is exactly {`AddHasm<K>Documents(IServiceCollection)`, `Map<K>DocumentEndpoints(IEndpointRouteBuilder)`}; no `extension` block, no `ModuleInitializer`, no `\u`/`\U` escape, no char literal holding a double quote.
- **Every other Hasm.Api file (Program.cs and CommercialEndpoints.cs included):** must not contain the pinned names, `ModuleInitializer`, or ANY identifier declared as a type in the allow-listed files (computed from their raw text, so even an unexpected `ZedSales` is forbidden elsewhere); service-name guards remain. Stale check: each allow-listed file exists and contains both pinned names.
- Unchanged and byte-identical: registry assertion, composition-file service/PurchasePricing check, audit-code ranges, sales `DocumentTypes.All` guard.

## Threat model and honest scope
This is a regression guard against accidental or unreviewed activation, not a security boundary. The Local worker cannot edit Program.cs or any other Hasm.Api file (its scope checks refuse), so a call from another file is always a deliberate Cloud-side change that must update this guard in the same change. The allow-listed files may register and map their own services; nothing is activated by their existence. The guard is regex/text based, not a parser: prose in the allow-listed files that looks like a declaration (for example "class X" at a line start, or `word (this word word` in a comment) can false-fail, which is fail-safe; paste the failure and the rule will be adjusted. Deliberately not covered: a malicious editor of the allow-listed file itself, and anything a parser or Roslyn analyzer would be needed for.

## Sequence (important)
The stale check FAILS on main, where the endpoint files do not exist. Apply only in the LW-M13 workspace/integration: `git apply docs/owner-requests/LW13-FOUNDATION-GUARDS.patch`, commit as its own commit. Never merge these test edits to main alone; no PR is opened for this branch. If the real files differ from the shapes above (for example a third extension), the guard fails: paste the failure and the rule will be adjusted.

## Evidence (Cloud, scratch copy with stub endpoint files of the real shape incl. XML docs, MapGroup, RequireAuthorization, verbatim string; not committed)
- Full Hasm.Infrastructure.Tests with the stubs: 5421 passed, 0 failed.
- Scenarios, run for BOTH purchase and sales, each failing the relevant production guard: second plain class wrapper called from another file, wrapper declared only, unicode-escaped receiver, string/char literals fooling a comment stripper, extra WebApplication extension, `extension` block, ModuleInitializer alias file, Map call and Add call from another file, stray service naming, missing allow-listed file. Negative controls on the pure helper cover the same plus nested type, delegate, record, lookalikes, case variant and moved file.
- NOT VERIFIED: behaviour inside the real LW-M13 workspace; the last round's scripted mutation runs were inconclusive (sed edits did not apply cleanly), so rule necessity rests on the negative controls and scenarios above, not on a mutation matrix.
