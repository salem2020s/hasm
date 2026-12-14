# T-LIC-001 requests (owner or Cloud); nothing here is applied

| Item | Request | Needs |
|---|---|---|
| B1 | Independent exact-head Opus security re-review of the licensing code incl. new `SignedAllowList.cs` (its crypto format HSAL1 is a new autonomous design decision: domain-separated P-256 signature, signer must be a non-compromised key of the trusted set, bound to one compromised key id, serial rollback check) | Cloud (Opus review), then record in docs/review-records |
| B2 | Fold the review records on `docs/review-4.2-hsts2-2`, `docs/review-42-l4a`, `docs/review-licensing-eh/-delta` into main if not yet there | Cloud docs PR |
| B3 | Exact-SQL authorization: system 0049 (status_token, status_token_issued_at), Trial counter 0076, L4b tables, local floor file, service schema 0001 | Owner (DP-13), Cloud drafts |
| B4 | Protected CI for licensing service tests (`docs/PROTECTED-CHANGE-REQUEST-LICENSING-CI.md`) | Owner |
| B5 | Key custody/hosting (OD-7), production key generation, customer issuance, distribution of the signed allow-list | Owner |
| B6 | int32 `serial` to 64-bit and verified-principal two-person approvers: both need SQL / identity design | Owner SQL authorization + design |
| B7 | Wiring (counter in posting transactions, status endpoint, Program.cs, seat leases, activation flows, HACTREQ1): forbidden in this task | later slices |
| B8 | Option A before any company selection exists (currently fail closed, none writable); free re-selection vs cooldown; W-2/W-3/W-4 wiring confirmations | Owner/lead answer |
| B9 | Native Windows verification of CNG/TPM/DACL/DPAPI and real PostgreSQL service tests | Target-platform validation (not available here) |
| L6 | Map `status_token_not_yet_valid` to a "check the system clock" message in the activation client | activation-client slice |
