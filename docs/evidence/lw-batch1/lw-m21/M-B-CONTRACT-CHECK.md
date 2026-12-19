# LW-M21 M-B contract currency check (T-PRT-003, backend side)

Method: routes read from source against the contract tables (read-only; no contract file edited, no new file needed).

| contract | source | result |
|---|---|---|
| `docs/api-contracts/print-templates.md` template routes | `PrintTemplateEndpoints.cs` lines 28-35 | 8 routes (list, create, get, get version, check, publish version, retire, reactivate): all documented, same methods and paths |
| `docs/api-contracts/print-templates.md` standard-template routes | `PrintStandardTemplateEndpoints.cs` lines 35-36 | list and `GET /{documentType}/{paper}/{language}`: present in source; the contract text was not re-read line by line for these two rows (open check) |
| `docs/api-contracts/report-designer.md` | `ReportDesignerEndpoints.cs` lines 57-66 | definitions, designs list/get, save, versions, share, disable, run, export: all 9 routes documented |

Conclusion: no drift found in the routes; no `lw-*.md` contract file is needed. Shared print-preview contract and designer UI notes remain as in DS-10 (Cloud/design); Local added nothing. Gaps not examined: field-level request/response shapes (only route tables compared).
