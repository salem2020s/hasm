# PROGRESS (consolidated; per-phase detail in n1..n7/PROGRESS.md)

- M-REC-03, M-REC-06 implemented and tested (n1).
- Review corrections (LOCAL EVIDENCE, each with a killed-and-reverted mutant): F8 supplier-scoped GRNI close verdict redacted (1e40ab7b7); unknown expected tax cannot become accepted zero-tax (1e40ab7b7); F5 tracked return of a serial carrying an expiry date refuses `sales_return_expiry_policy_undecided` (policy stays undecided; lot expiry is not readable via the current facts interface). Sales filter 182 passed.
- Independent review findings F2-F13 handled (N-7 cleared); per-finding verdicts, commands and counts are in FINAL.md. Commits: c495ccc60 (F3/F10), b127d384c (F4/F5/F7), a693d87aa (F7 GRNI), d298127ce (F7/F9 FX), a416f5bad (F7 recurring), e4454a810 (F6), da053cefd (F11), 2a60dc7e1 (F3/F13). New Cloud-side items: N-8, N-9, N-10.
- Still blocked: recurring SQL store (N-2/N-3/N-5), M-QA-01; N-6 guard allow-lists and SqlReportDesignStore relocation are Cloud-owned. Finding texts F3/F4/F6/F7/F9-F13 were not available to the worker; only inferable items were handled.
