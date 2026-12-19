# EmergencyAccountDatabaseTests: diagnosis of two PostgreSQL failures (2026-12-15)

Scope: static reading only (no build, no PostgreSQL). Evidence: Cloud run 1797360662 (LOCAL EVIDENCE, `validation/s6d8-unreg7-fix` @ 6e3f3e34b, shard 8: Failed 2, Passed 502, Skipped 0), `shard-8.out`, `raw/shard-8/*/pg-integration.trx`, `run.log`, `postgres.log`. First ever execution of the class. No production code, migration or protected file was changed.

## Failure 2: Activate_needs_a_token_a_valid_window_... (test line 115) - TEST DEFECT (fixed)

Expected "not_disabled", actual "already_active". At line 115 the account is Active (activated at line 107, still Active at 112 where the same state already yields "already_active"). `EmergencyAccount.cs` line 179 (ActivateAsync): `cause = row.State == Active ? "already_active" : "not_disabled"`, evaluated right after `LoadAuthenticAsync` and BEFORE `AuthorizeAsync`, so the verifier-less public-constructor service reaches the state refusal first. The code is deliberate (the two causes are distinguished; "not_disabled" is the cause for non-Disabled, non-Active states and for RotateAsync line 269, which line 165 of the test covers). The test's "not_disabled" is a stale expectation from before the split (same commit as the line-112 expectation).

Changed expectation (only this one): line 115 `"not_disabled"` -> `"already_active"`. Not weakened: the assertion still pins that the public constructor cannot activate an Active account; it is strengthened by also asserting the row (State, Revision, PasswordHash) is unchanged after the refusal. The "dr_verifier_unavailable" path of the public constructor stays covered by `The_public_constructor_never_activates_and_never_changes_the_row` (Disabled row). Source of the specified behaviour: `EmergencyAccount.cs` line 179 and the XML doc of ActivateAsync ("Refused unless the account is ... Disabled").

## Failure 1: A_row_tampered_without_the_key_... - TEST HARNESS DEFECT (superseded earlier "unexplained" finding; fixed)

My first static reading could not explain the result; the independent Opus analysis (`docs/review-records/emergency-mac-tamper-analysis-2026-12-15.md`, branch `claude/emergency-mac-analysis`) found the cause, and I verified it in the code: the test wrote through `Exec`, whose hook `IdentityTestBase.AfterExecAsync` (`IdentityDatabaseTests.cs` 70-73, `WritesUsers` 57) re-tags every user row after a write to the user table (`PostgresFactAttribute.cs` 168-180), so the "tampered" row was an AUTHENTIC administrator-flagged emergency row and production correctly returned `emergency_is_administrator` (authenticity check at `EmergencyAccount.cs` 320 passes, defence-in-depth check at 321 refuses). No production defect. `SecurityNoticeApiTests.cs` 181-191 already documents the same pitfall.

Test changes (assertions kept, arrangement fixed and strengthened):
1. The tamper UPDATE is now a direct owner-connection write (not `Exec`), asserting 1 row affected, then `forged.IsAdministrator == true` and `forged.IsValid(TestIdentityKeys.Instance) == false`; both `emergency_row_not_authentic` assertions and the Disabled-state assertion are unchanged.
2. New fact `An_authentic_administrator_flagged_emergency_row_is_never_activated_or_rotated_defence_in_depth`: the same UPDATE through `Exec` (authentic row, `IsValid == true`), expects `emergency_is_administrator` from Activate and Rotate, state still Disabled. This pins the branch the failing run exercised by accident.

Expected-count note for the registry owner (not edited here, `.github` is protected / DP-02 bookkeeping): `EmergencyAccountDatabaseTests` +1 fact.

## Not verified
The integration test project compiles (Release, 0 errors) but no test was run; both fixes need a class-exact Cloud PostgreSQL re-run via scripts/test-pg/cloud-validate.sh.
