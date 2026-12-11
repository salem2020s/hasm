# Independent review record

* **Pull request:** none (branch `feature/3.19-register-local`, owner-gated Class B migration authorization package; no PR is open, nothing merged or applied)
* **Head SHA reviewed (full 40 characters):** 218b1a55437a6829dd1dc91c527671829ddc2d1f
* **Reviewer context:** separate Claude agent (model family Claude Opus), spawned by the lead for an independent adversarial accounting and database-safety review; NOT the author's context. Round 1 reviewed the full diff at 123e6b34 (request changes, M-1). Round 2 (this record's binding head) is a delta confirmation of 218b1a55 against the round-1 findings, added to and not replacing the round-1 full-diff review; the branch diff against its base was re-read at the new head. Prompt summary, round 1: review the branch against its base `origin/batch/inert-backend-1` (8c543851) and confirm the base is unchanged; verify the SQL sha256, the embedded SQL, the generator, additivity, numbering honesty, grants, the SQL rule function against the C# `ChequeStateMachine` for all pairs, raw-SQL bypasses, idempotency, concurrency, revision fencing, company isolation, policy versioning, test non-vacuity, invented accounting/legal assumptions and the registry delta. Round 2: recompute the new sha256 8a70d4ea..., reproduce both M-1 attacks on the new SQL, check that the deferred triggers do not break legitimate flows, check the loader rules, check the L-1 to L-5 fixes, rerun the 14 tests and run one mutation.
* **Scope read:** full diff `git diff origin/batch/inert-backend-1...218b1a55` (11 files: migration 0071 SQL, generator `tools/schema/company-0071-cheque-register.cjs`, `CompanySchema.ChequeRegister.cs`, `CompanySchema.cs`, `CompanyRuntimePrivileges.cs`, `Cheques/ChequeModel.cs`, `ChequeRegisterService.cs`, `ChequePolicyService.cs`, `ChequeRegisterTests.cs`, `docs/PHASE-3.19.md`, `docs/PHASE-3.19-REGISTER-MIGRATION-AUTHORIZATION-PACKAGE.md`), and the delta `git diff 123e6b34 218b1a55` (7 files). Dependencies read: `Ledger/ChequeStateMachine.cs`, the referenced dictionaries (Branch, LocalParty, CompanyCurrency, Account) and `BranchTests.InTx`. Base: the merge base with `origin/batch/inert-backend-1` is still 8c543851, the batch tip already reviewed in `BATCH-1-inert-backend-review-3.md` (branch `docs/review-batch1`). The branch touches no base file.
* **Checks run (commands and results):** Round 2 at 218b1a55:
  * Hashes: `sha256sum` of the SQL = 8a70d4ea6e5ae998b55fbefa4307888c6dac707451a3cf04e039d22788bae62d. The generator (530fbba1...) and the dictionary (c0707106...) also match the package.
  * Embedded SQL: the single SQL block of the package is byte-identical to the file (`cmp`).
  * Generators: every `tools/schema/*.cjs --check` passes. The SQL contains no `pg_` name, DROP, ALTER or SECURITY DEFINER.
  * Scratch copy: `HASM_MIGRATION_NUMBER=0067 ... --write` produced a copy whose body is identical to the 0071 file.
  * Tests: `scripts/test-pg/run-isolated.sh "$PWD" --build --filter FullyQualifiedName~ChequeRegisterTests` passed 14/14.
  * Mutation: with both `CREATE CONSTRAINT TRIGGER` lines removed, the run gave 13/14 and the new test `The_log_and_the_register_must_agree_at_commit_...` failed, so the mutation was killed.
  * Scratch PostgreSQL 16 instance (stub referenced tables, new SQL applied verbatim):
    * attack 1 (a log row INSERTed on its own) is refused at COMMIT;
    * attack 2 (log row plus update, then `ROLLBACK TO SAVEPOINT` of the update) is refused at COMMIT, and 0 log rows remain;
    * the cheque is not stuck afterwards: 0->1, then 1->2->4 in one transaction, reached state 4 at revision 4;
    * registration plus a first transition in one transaction is accepted;
    * an outgoing cheque can be cleared;
    * registration at SERIALIZABLE is accepted;
    * `SET CONSTRAINTS ... DEFERRED` does not let an orphan row through;
    * `SET CONSTRAINTS ALL IMMEDIATE` refuses even a legal pair. This fails closed (the service never sets it);
    * 8 concurrent raw rival sessions on one cheque produced 1 log row at revision 2.

  The scratch instance and the throwaway worktree changes were removed.

  Round 1 at 123e6b34:
  * Hashes and embedded SQL matched; all generators passed.
  * Own comparison of the SQL rule function with the C# table: equal for all 2x7x7 combinations.
  * `run-oneshot.sh --force-shared --build` on the 0067 copy passed 11/11. One mutation run (removed the `cur <> from` check) was killed.
  * The raw-SQL probes are described in M-1.
* **Findings:** round 1 had 1 Medium (M-1) and 5 Low (L-1 to L-5), all now closed. Round 2 adds 1 new Low (L-6). No Critical or High. Details:
  * **M-1 Medium, CLOSED in 218b1a55.** A log row could be committed without the cheque moving: an INSERT on its own, or a savepoint rollback of the update. That left the log ahead of the register and stuck the cheque.
    * Fix: function `f_a2f1151a`, called by two DEFERRABLE INITIALLY DEFERRED constraint triggers (`r_4f54ab6d` on the cheque table, `r_095bcf09` on the log). At commit it requires revision = log row count + 1, and the state equal to the target of the newest log row (highest from state). With no log row, the state must be Portfolio.
    * The "highest from state" rule is valid because every allowed move goes to a higher state number, so a cheque's from states strictly increase.
    * Both attacks are now refused, there is no new way to get a cheque stuck, and legitimate flows and concurrency hold.
    * New test, proven non-vacuous by mutation.
  * **L-1 Low, CLOSED.** The payload hash now length-prefixes every field (`n:text;`). A null field becomes `\u0000`, which cannot collide because control characters are rejected. Test: `A|B` + `C` vs `A` + `B|C` returns `idempotency_key_reused`.
  * **L-2 Low, CLOSED.** The actor is now in the transition hash, so another actor reusing a key gets `idempotency_key_reused`. That is sensible: it fails closed, keeps per-actor audit truthful and never silently attributes another actor's transition. The cost is that keys are effectively scoped per cheque across all actors, which is acceptable for client-generated keys. Tested.
  * **L-3 Low, CLOSED.** The policy service now re-reads by (actor, key) after a unique violation or a guard refusal. Identical concurrent requests produce one version plus replays (tested with 6 concurrent requests).
  * **L-4 Low, CLOSED as recorded.** The package now records it as a slice e requirement: re-check `ChequePolicyGate` and the evidence, never `Enabled` alone.
  * **L-5 Low, CLOSED as recorded.** The package now carries the allocation text for `docs/INTEGRATION-STATUS.md`, which still has to be entered when the register is next updated.
  * **L-6 Low, NEW, open, recorded.** Section 1 of the package still says "one rule function, three guard functions, six triggers". The new SQL has 5 functions beyond the rule function (3 guards, the consistency check and 2 commit wrappers) and 8 triggers, 2 of them deferred constraint triggers. The SQL header and section 2b are correct. Correct this text before presenting the package; it does not change the SQL or its hash.
  * Verified without finding:
    * the migration is additive only; grants are least privilege;
    * revision fence (412), replays and the 8-rival concurrency test hold;
    * company isolation holds; nothing posts; endorsement is refused from every state;
    * open questions Q-CHQ-1 to Q-CHQ-5 and R-01/D-550 are stated honestly;
    * no protected file changed;
    * no instruction-like text in the reviewed documents.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the following were not checked in either round:
  * the two pinned unit tests the package reports as failing as expected (not rerun);
  * the full PostgreSQL suite and every class pinning 66 migrations (they cannot load with the gap);
  * the full unit project;
  * hosted GitHub CI (no PR);
  * the loader with 0071 in a contiguous migration set;
  * the performance of the deferred check (`count(*)` per cheque per commit; logs are at most 3 rows per cheque, so negligible);
  * the legal and accounting correctness of the proposed transition table (an owner and R-01 evidence matter).
* **Verdict:** approve
* **Verdict rationale:** the approval covers fitness of the package to be presented to the owner for the individual Class B authorization of the exact SQL (sha256 8a70d4ea...), after the L-6 text fix, which does not touch the SQL. It is NOT a merge approval: the migration stays NOT AUTHORIZED, and merging still needs the owner's authorization, the renumbering and pinned counts, the registry and workflow steps the package lists, and the full exact-head gates.

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none; no UI effect (backend services, a migration draft and documents only; no frontend file in the diff)
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable, no UI effect
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable, no UI effect
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source and real PostgreSQL only (isolated test clusters and a scratch instance); no browser or native layer applies
* **Design verdict:** no UI effect (no visible screen, component, token or UI string changed)
