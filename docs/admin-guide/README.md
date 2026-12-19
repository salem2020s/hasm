# Administrator guide (LW-M15 draft)

Reference material for the person who operates a Hasm installation.

| File | Content | Machine-checked |
|---|---|---|
| [cli-reference.md](cli-reference.md) | every `Hasm.Admin` command accepted by the strict usage switch: synopsis, exit codes, notes | yes: `AdminCliReferenceConformanceTests` |
| [backup-restore.md](backup-restore.md) ([AR](backup-restore.ar.md)) | backup, restore and recovery drills (DRAFT, step-to-source checklist) | no: source-cited, not machine-checked |
| [audit-and-retention.md](audit-and-retention.md) ([AR](audit-and-retention.ar.md)) | audit keys, verify, export, retention (DRAFT) | no |
| [identity-and-approvals.md](identity-and-approvals.md) ([AR](identity-and-approvals.ar.md)) | administrators, independent approvals, role grants, emergency account (DRAFT) | no |
| [updates.md](updates.md) ([AR](updates.ar.md)) | update verify, pre-flight, approval, status; apply is not wired (DRAFT) | no |
| [linux-operations.md](linux-operations.md) ([AR](linux-operations.ar.md)) | Linux server operations after install (DRAFT; NOT VERIFIED on a real server) | no |
| [troubleshooting.md](troubleshooting.md) ([AR](troubleshooting.ar.md)) | exit codes and codes seen in source (DRAFT) | no |

Rules of this folder:
- It documents what the code states and says "NOT RE-VERIFIED" or "NOT DESCRIBED" where it does not. It makes no accounting, legal or operational promise.
- No secret, key, token, one-time code, real company name or real personal data appears in any file here.
- It does not replace the runbooks in `docs/runbooks/` and does not change any procedure.
- The HTTP interface is documented in [../api-reference/README.md](../api-reference/README.md).
