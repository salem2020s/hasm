# P0-3 Broker: real Windows target-platform validation (owner-reported, 2026-12-14)

Exact validated head: `99872b9274c8acf0ba9221816a9c0f32c7c76af6` (PR #804, branch claude/broker-windows-compat).
Environment: Windows NT 10.0.26200.0, Git 2.56.1.windows.2, Node v26.15.0, Windows PowerShell 5.1.26100.9818, symlink capability YES (Developer Mode).
Worktree `C:\HASM\broker-wt` clean; all 13 SHA-256 pins verified (`True`).
Result of `Test-HasmBroker.ps1`: SUMMARY tests 96 pass 96 fail 0 skipped 0 cancelled 0 todo 0, node exit code 0, not-ok lines 0, `BROKER VALIDATION PASS`.
Owner evidence log (on the owner's machine): C:\Users\Salem\AppData\Local\Temp\hasm-broker-validation-20261214-111405.txt

History of this branch's Windows rounds (all owner-run on real Windows): 7cb65ed7 (72/80), d1ae8290 (82/86), 1c79e536 (87/88: EPERM on the audit-anchor rename), 99872b92 (96/96).

Scope of the claim: the Broker self-test (git isolation, e2e delivery, fault injection, launcher static checks, binary policy) on Windows. NOT claimed: real GitHub delivery, the GitHub App, rulesets, launcher execution (P0-3 stays NOT operational until real Windows-to-GitHub automatic delivery is validated, rows D0-D6 and N1-N14 of docs/LOCAL-WORKER-P0-VALIDATION.md).

Later head: the merge-to-main head of this PR differs from 99872b92 only by normal merges of main and review-record docs; `git diff 99872b92 HEAD -- scripts/ops/local-worker` is empty (0 files), so every pinned Broker file is byte-identical to the validated one.
