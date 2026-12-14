# T-IDN-002 / T-IDN-003 state (branch claude/idn-002-003, base origin/main e1da17897)

Status: source, unit tests and runbook DONE; PostgreSQL tests written and compiled but NOT RUN (see REQUESTS.md R-6). Source only; no migration, no SQL, no protected file.
T-IDN-004: NOT STARTED (blocked on 4.3 slice 7 / CUTOVER-ACT and the S7 stores, docs/PHASE-4.1.md section 12 S8 note).

Delivered: EmergencyAccountService (create / activate / deactivate / expire-due / rotate; Approvals/EmergencyAccount.cs), EmergencyAccessPolicy fixed allow-list (pinned), DrResetService (mfa.dr.reset; Approvals/DrReset.cs),
admin commands emergency-approval-request, emergency-create, emergency-activate, emergency-deactivate, emergency-rotate, mfa-dr-reset (all classified in ApprovalRouting), describer lines, identity-audit-report support for events 1354-1356,
notice codes 8-10 appended to SecurityNoticeCatalog, ApprovalOperation EmergencyCreate/EmergencyRotate now wired (consumed by the emergency commands), runbook sections 10-11.
Security shape: the DR verifier is NOT selectable (single public ctor uses UnavailableDrTokenVerifier); the wiring scan was extended BY NAME to the two new seam consumers (EmergencyAccount.cs, DrReset.cs), still banning the real verifier/registry/nonce store everywhere else.
Blocked on owner/lead: REQUESTS.md R-1 (persistent DR stores: registering DrTokenVerifier), R-2 (revocation reasons), R-3 (window end + session flag), R-4 (API allow-list mapping), R-5 (access-layer guard), R-6 (PG run via --trusted-ref).

Review fix round (Opus review c944f01c): H-1, M-1, M-2 (nonce), M-3, L-1, L-2, L-4, L-5 fixed; L-3, L-6, login alerts and failed-attempt counting are tracker rows (REQUESTS.md R-7). 12 PostgreSQL facts compiled, NOT RUN.
