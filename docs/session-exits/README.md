# Session exit records

One file per UTC day (`YYYY-MM-DD.md`), appended by `scripts/ops/pre-exit-audit.sh --record --class A|B|C|D --reason "..."` (docs/SESSION-CONTINUITY.md section 4.3). Each entry: reason class, stated reason, audit verdict, constraint, pending work and next executable assignments. Committed with the handover. No entry exists before the first audited exit.
