# F-414 The 7-day test CA/server certificate has no renewal path; restart does not check expiry and the only documented remedy discards the installation

- **Finding ID:** F-414
- **Title:** After day 7 `-StartBackendOnly` starts an API with an expired certificate and reports a generic timeout; "rerun the full setup in a new WorkDir" cannot reuse the existing databases
- **Severity:** Medium
- **Classification:** Confirmed defect (missing check and missing renewal mode)
- **Area:** Windows internal preview, installation friction, certificates
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0 (audit branch 7aba3b18ec1e95a5be2cc9775012788702b655e2)

## Affected components
- `scripts/windows-preview/setup-test-environment.ps1:236-262` (cert generation, `-days 7`), `:264-270` (start-only branch), `:307-315` (health loop), `:326`
- `docs/WINDOWS-TEST-GUIDE.md:32, :34`; `docs/WINDOWS-PREVIEW-2026-12-05.md:67`

## Evidence
- Both certificates are created with `-days 7` (`setup-test-environment.ps1:249` CA, `:252` server). The CA private key is deliberately deleted right after signing (`:253-254`), so the existing CA cannot sign a renewal.
- The start-only branch checks only that the files exist: `foreach ($f in @($tls.Cert, $tls.SrvKey, $tls.Ca)) { if (-not (Test-Path -LiteralPath $f)) { Fail "missing $f; the test certificate expires after 7 days: rerun the full setup in a fresh WorkDir." } }` (`:269`). An EXPIRED but present certificate passes this check. The API then starts, `curl --cacert ca.pem` fails with a certificate-expired error that is thrown away (`2>$null`, `:311`), and after 90 s the owner sees `no healthy answer from ... within 90 s` (`:315`) with no hint about expiry. The desktop app shows a TLS error instead.
- The documented remedy: "The certificate lives 7 days; after that rerun the full setup in a new `-WorkDir`" (`WINDOWS-TEST-GUIDE.md:32`). But the full setup "cannot be repeated on the same databases" (`:34`, `setup-test-environment.ps1:326`): a new WorkDir generates new audit and encryption keys (`:214-215`), which would not match the existing company databases and audit chain, and CREATE ROLE / init-system-db fail on the existing names. In practice the owner must drop all databases and lose the test data (and re-enrol TOTP) every 7 days; the preview artifact itself also expires after 7 days (`WINDOWS-PREVIEW-2026-12-05.md:38`), but the run 15 / run 16 environments are meant to be tested across several days (checklist items 9, 11, 12-17 span restart, backup, upgrade, rollback).
- The Windows trust store is also left with the old `HASM test CA` after each rebuild; the removal one-liner is printed only at the end of a full setup (`:321`) and a renewed CA of the same subject would be a second entry.

## Impact
Silent day-8 outage of a working installation with a misleading error, and a forced wipe as the only documented fix. For the owner's multi-day acceptance checklist this is a time bomb.

## Recommended action
1. In the start-only branch (and in the health-failure message) read `NotAfter` of `server.pem` and `ca.pem` (`X509Certificate2`, already used at `:256`) and fail early with "test certificate expired on <date>; run `-RenewCertificate`".
2. Add a `-RenewCertificate` mode (reusing the generation code of steps 5, name constraints included) that replaces only `tls\*`, re-imports the CA when `-TrustCa` is given after removing the previous `HASM test CA` entry, leaves databases, keys and credentials untouched, and then starts the API. Give the CA a validity matching the package lifetime (for example 30 days) only after an explicit decision about the exposure window; the CA is name-constrained and its key is deleted, so lengthening it is a bounded risk but is the owner's call.
3. Print the certificate expiry date at the end of setup and in the quick start ("works until <date>").
4. Fix the wording in the guide: "rerun the full setup in a new WorkDir" is not a valid remedy for an installation with data.

## Owner approval required
Yes for changing the certificate validity (security-relevant default; keep 7 days unless the owner decides otherwise). No for the expiry check, the `-RenewCertificate` mode with the unchanged 7-day validity, and the wording fix.

## Confidence
High.

## Proposed verification tests
- Unit test for a `Get-CertificateExpiry` helper with a fixture expired certificate generated at test time (`openssl ... -days 0` or `-startdate/-enddate` in the past, if the runner's openssl supports it).
- Hosted smoke: after setup, regenerate with `-RenewCertificate`, restart, assert health over HTTPS against the NEW CA, same company and journal still readable, old CA no longer trusted.

## Duplicate check
Searched the five owner/decision documents for "7 days", "expires after 7", "certificate lifetime", "RenewCertificate": the certificate lifecycle is a Phase 4.5 recommendation (`WINDOWS-TEST-GUIDE.md:58`, "not implemented here"), which concerns production certificates, not this test-environment renewal gap. No F-xxx finding covers it.
