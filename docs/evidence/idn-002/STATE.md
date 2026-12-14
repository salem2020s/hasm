# T-IDN-002 / T-IDN-003 state (branch claude/idn-002-003, base origin/main e1da17897)

Status: IN PROGRESS (wip). Source only; no migration, no SQL, no protected file.

Done (source, builds): EmergencyAccountService (create/activate/deactivate/expire/rotate), EmergencyAccessPolicy allow-list, DrResetService (mfa.dr.reset), Admin commands
emergency-approval-request, emergency-create, emergency-activate, emergency-deactivate, emergency-rotate, mfa-dr-reset, routing entries, describer lines, audit-report support,
notice codes 8-10, ApprovalOperation EmergencyCreate/EmergencyRotate wired.
Open: unit tests, PostgreSQL tests (cannot be run by this branch: cloud-validate.sh accepts only origin/main commits), runbook text, REQUESTS.md. T-IDN-004: not started.
