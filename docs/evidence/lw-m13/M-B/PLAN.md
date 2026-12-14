# M-B PLAN: template download endpoint

Goal: list and download the four static canonical v1 templates (csv/xlsx) over `MigrationTemplates` and `MigrationTemplateWriter`.
Files: `src/backend/Hasm.Api/Company/MigrationTemplateEndpoints.cs`; unit tests `tests/unit/Hasm.Infrastructure.Tests/Lw13/MigrationTemplateDownloadTests.cs`; `tests/integration/.../Lw13/MigrationTemplateEndpointTests.cs`; `docs/api-contracts/data-migration-templates.md`.
Tests: unit (help/order/BOM/sheet/round trip), plain (body, hostile code/format, 401/405 without database), PG class (403 matrix, downloads, 404/400, no company data, no write route).
Risks: PG class not executable (N-1); `Content-Disposition` is a content header in HttpClient (assertions read it from content headers).
