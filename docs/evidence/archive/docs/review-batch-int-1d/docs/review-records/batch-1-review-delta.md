# Independent review record (delta confirmation)

* **Pull request:** #816
* **Head SHA reviewed (full 40 characters):** 1782fbf237b84ca5432f9cb7349789b1a41310ce
* **Reviewer context:** separate Claude Sonnet 5.5 agent, not the author's context; prompt: delta confirmation of `git diff 40678b32 1782fbf2` against the fully reviewed head 40678b3226e8aa0dff094f1162f865e3bdfe15aa (record batch-1-review.md, APPROVE); this adds to and does not replace that full-diff review.
* **Scope read:** the whole delta (3 files, +3/-2): TrackingReassignmentApiTests.cs, TrackingReassignmentTests.cs (Holder), docs/VERIFICATION-BACKLOG.md; plus the Holder body and AccessService.CreateRoleAsync callers' usage.
* **Checks run (commands and results):** git diff 40678b32 1782fbf2 (3 files only, no src, .github or tools path, no backend.yml registry change); grep of V ids in the backlog (no duplicate id, V-71 follows V-70, one V-71 row); dotnet build of tests/integration/Hasm.Database.IntegrationTests: 0 errors.
* **Findings:** none. (1) The cast `Status::bigint` only types the selected column for Sql<long>; the asserted tuple (2L,0L,0L) is unchanged. (2) Holder: CreateRoleAsync (AccessService.cs:429) inserts the passed permission list via InsertPermissionsAsync, so the role is created with [ConfigView] explicitly in the Holder body, so skipping ConfigView in the insert loop and de-duplicating leaves the granted permission set identical (the privileged permission under test is still inserted as before); assertions and 403/200 expectations untouched. The earlier PK violation came from inserting ConfigView twice. (3) V-71 is a documentation-only mapping note, numbering and id unique.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** PostgreSQL tests were not run (not permitted on the Cloud VM outside cloud-validate.sh; hosted CI runs them); that the Holder fix resolves the hosted failure.
* **Verdict:** approve

## Design fidelity
* **References inspected:** no UI effect (test and documentation change only)
* **Requirement checklist:** not applicable
* **Side-by-side image paths:** not applicable
* **Measured values:** not applicable
* **Evidence layers:** source only; no browser, real-backend or native evidence claimed
* **Design verdict:** no UI effect
