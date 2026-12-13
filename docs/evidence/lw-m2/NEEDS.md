# LW-M2 NEEDS (blockers and requests to Cloud)

## 4.2 L4b/L4c
1. **Existing architecture pins fail by design (3 tests).** Any new file under `Licensing/` must break: `EntitlementVerifierTests.The_licensing_folder_holds_only_the_named_files_and_no_dependency_injection_or_hosting_code` (directory list `["Identity","State"]`), `EntitlementVerifierTests.Nothing_outside_the_licensing_folder_references_its_types_or_namespace_anywhere_in_src` and `LicenceStateTests.Nothing_outside_the_state_folder_references_its_namespace_or_types_and_the_folder_has_no_wiring_or_io` (the Gate layer necessarily references the State types). I may not change existing tests and no allowed path outside `Licensing/` could host the layer. Cloud: add `Gate` (4 files: CountedActionGate, OverLimitSelection, TrialFloorReconciler, LicenceStatusProjection) to the allow-lists (`AllowedGateFiles`, directory list, `InStateFolder`-style predicate for the Gate folder). My own scan `CountedActionGateTests.Nothing_in_the_product_references_the_gate_namespace...` keeps the gate layer inert (nothing outside Licensing references it) and bans hosting/IO code in it, so the intent of the old pins is preserved.
2. **Open question (owner/lead): option A before any selection exists.** D-595 says the customer selects the writable companies. I made "no selection yet" fail closed (no company writable; licence management stays allowed) because choosing a default writable set would be an invented rule. If the owner prefers a deterministic default (for example the oldest company within the limit), say so. Also open: may the customer re-select freely (audit only) or with a cooldown?
3. **Migration request** for the registry, selection table and local file: `phase-4.2/MIGRATION-REQUEST-1.md`.
4. **Wiring** of the gate into the posting services (L4c call sites, with the architecture test "no call site takes the key from input") and the status endpoint (L6) are not done: wiring is out of scope and activation is blocked by D-569.

## 3.8C S2.0
0. The assignment's premise is stale: S2.0 (and S2a to S2e, S4, S5 parts) is already on main; no migration request is needed for S2a/S2b (0056/0057 exist). I added only a guard test. Cloud: confirm nothing else of S2.0 is wanted.

## 3.17 R4 (credit-limit seam)
1. **Refuse mapping.** `CommercialDocumentService` (not in my scope) refuses any outcome other than `NotEvaluated` and an existing test pins `CreditLimitOutcome == [NotEvaluated]`. So `Refuse` can only abort via `CreditLimitExceededException`; a 409 `credit_limit_exceeded` mapping needs a Cloud change of the call site and of the pinned test, only when the owner answers Q-R6 other than warn-only. Done instead: seam contract untouched, warn-only default.
2. **Persistent warning record** needs a company table: `phase-3.17/MIGRATION-REQUEST-1.md`. Done instead: null sink.
3. **Permission code** for reading warnings: none added (no endpoint exists); the lead allocates the name with the migration.
4. **Production composition** `ReceivableCreditLimitCheck` is not registered (no DI edit allowed). Cloud wires it when R4 is activated.
