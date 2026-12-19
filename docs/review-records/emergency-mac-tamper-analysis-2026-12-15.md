# EmergencyAccountDatabaseTests: tamper test failure, root-cause analysis (2026-12-15)

Reviewer: independent Claude subagent (model family: Claude Opus 5.5), NOT the author's context. Prompt summary: the lead asked for a read-only security analysis of the failing PostgreSQL test `A_row_tampered_without_the_key_is_never_activated_or_rotated_and_the_emergency_account_is_never_an_administrator` (expected `emergency_row_not_authentic`, actual `emergency_is_administrator`): decide between (a) test expectation defect, (b) real security defect, (c) harness issue, from the code only; no PostgreSQL, no dotnet, no production edits.
Base: `origin/feature/batch-1-2-cloud` @ 7955ac3ddc19b288ec47945f3bccee335ec2f301 (the failing run was on `validation/s6d8-unreg7-fix` @ 6e3f3e34b; the test body is unchanged since, only shifted by 4 lines: old 173-176 = current 177-180).
Commands run: `git fetch`, `git worktree add`, `git log`/`git show` on the three files, `grep`/`sed` reads. Nothing compiled or executed.

## Verdict: (c) HARNESS ISSUE, i.e. a test-arrangement defect. NOT a production security defect.

The "tamper" in the test is not a tamper: the test harness re-tags the row with the real key immediately after the raw UPDATE, so the row is an AUTHENTIC administrator-flagged emergency row when `ActivateAsync` loads it. The production code then behaves exactly as designed (authenticity passes, the defence-in-depth administrator check refuses).

## Evidence (line references at 7955ac3dd)

1. The test writes through `Exec` (`tests/integration/Hasm.Database.IntegrationTests/EmergencyAccountDatabaseTests.cs` line 177): `await Exec($"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = true WHERE {U.Id} = @i", ...)`.
2. `Exec` (`PostgresFactAttribute.cs` lines 168-177) calls `BeforeExecAsync(sql)`, runs the SQL, then `AfterExecAsync(sql)`. Its doc comment (line 179) states the identity suites "re-tag users after a direct write to the user table, which stands for 'the row was set by a legitimate writer'".
3. Inheritance: `EmergencyAccountDatabaseTests : ApprovalToolTestBase` (`ApprovalAdminToolTests.cs` 18) `: FileEvidenceTestBase` (`AuditSafetyTests.cs` 343) `: AuditTestBase` (`AuditTestSupport.cs` 16) `: AccessTestBase` (`AccessDatabaseTests.cs` 24) `: IdentityTestBase` (`IdentityDatabaseTests.cs` 27), which overrides the hooks.
4. `IdentityTestBase.AfterExecAsync` (`IdentityDatabaseTests.cs` 70-73): `if (WritesUsers(sql)) await RetagAllUsersAsync(except: tamperedBeforeExec);`. `WritesUsers` (57-61) is true for an UPDATE containing `U.Table`. `tamperedBeforeExec` (63-68) only holds rows that were ALREADY invalid before the statement; the emergency row was valid, so it is not excluded.
5. `RetagAllUsersAsync` (88-106) reloads every user row and writes `ComputeTag(keys, key)` under `SessionKeys.Active()`; `SessionKeys` is `TestIdentityKeys.Instance` (line 39, not overridden in this class), the same key set the service uses (`Svc()`, test line 33). The recomputed tag covers `IsAdministrator = true` and `IsEmergency = true` (`UserIntegrity.cs` 43-51), so the row verifies.
6. Production load order (`EmergencyAccount.cs` 314-323): line 320 authenticity (`TrustedEmergency != true` -> `emergency_row_not_authentic`) runs FIRST, line 321 administrator check SECOND. For the re-tagged row line 320 passes and line 321 returns `emergency_is_administrator`. This is the observed failure, at the first assertion (Activate, old 174 / current 178); Rotate would give the same cause.
7. The same pitfall is already documented and avoided elsewhere: `SecurityNoticeApiTests.cs` 181-191 ("NOT Exec: the identity suites re-tag users after every Exec on the user table ..., which would bless the forged row; a direct owner connection is a write without the key") and asserts the arrangement with `Assert.False(... IsValid(SessionKeys))`.

Why (b) is excluded: the MAC encoding is a fixed TLV list with a typed bool for `IsAdministrator` (`IdentityKeys.cs` 55-87, `UserIntegrity.cs` 43-45); `IsValid` uses constant-time comparison under an accepted key (58-62); no trigger can re-tag (the database holds no key); the only writer that blessed the row is the test helper in step 5. Why (a) is excluded as a pure expectation defect: the check ordering (authenticity before administrator) is by design and is the correct order; the expectation `emergency_row_not_authentic` is the right expectation for a genuinely keyless write. The defect is that the arrangement never produced a keyless write.

## Required test change (keeps and strengthens the tamper-detection property; for the implementer, not applied here)

Replace line 177 with a direct owner-connection write that bypasses the `Exec` re-tag hook, assert the arrangement, then keep both original assertions and the state assertion:

```csharp
await using (var owner = new NpgsqlConnection(Owner))
{
    await owner.OpenAsync();
    await using var up = new NpgsqlCommand($"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = true WHERE {U.Id} = @i", owner);   // NOT Exec: Exec re-tags users (IdentityTestBase.AfterExecAsync) and would bless the forged row
    up.Parameters.AddWithValue("i", row.Id);
    Assert.Equal(1, await up.ExecuteNonQueryAsync());
}
var forged = (await Row(login))!;
Assert.True(forged.IsAdministrator); Assert.False(forged.IsValid(TestIdentityKeys.Instance));   // the arrangement: a covered field changed WITHOUT the key
Assert.Equal("emergency_row_not_authentic", (await s.ActivateAsync(5, "x", EmergencyAuthorization.Token("OK"), Ex)).Cause);
Assert.Equal("emergency_row_not_authentic", (await s.RotateAsync(EmergencyAuthorization.Token("OK"), Ex)).Cause);
Assert.Equal((short)UserState.Disabled, (await Row(login))!.State);
```

Recommended addition (cheap, pins the second half of the test name and the defence-in-depth branch at `EmergencyAccount.cs` 321, which the current failing run accidentally exercised): a separate `[PostgresFact]` that performs the same UPDATE THROUGH `Exec` (so the row is authentic, as if a keyed writer had made it an administrator), asserts `IsValid == true` and `IsAdministrator == true`, and expects `emergency_is_administrator` from both Activate and Rotate, with the state still Disabled. Expected-count registry: adding a test raises the class count by one (routine bookkeeping per DP-02).

## Findings

- Medium (test defect, security-relevant coverage gap): `EmergencyAccountDatabaseTests.cs` line 177 uses `Exec`, whose identity-suite hook re-tags the row; the test therefore never tested keyless tampering and fails for the wrong reason. Fix as above.
- Low (process): the earlier diagnosis record's open item "possible PRODUCTION DEFECT" is resolved by this analysis: no production change is needed.
- No production code, trigger, migration or MAC defect found.

## NOT VERIFIED

Nothing was compiled or run (by instruction: a PostgreSQL shard run was in progress). The conclusion is from code reading only; it explains the exact observed cause deterministically, but the proposed test change still needs a compile and a class-exact Cloud PostgreSQL run via `scripts/test-pg/cloud-validate.sh`.
