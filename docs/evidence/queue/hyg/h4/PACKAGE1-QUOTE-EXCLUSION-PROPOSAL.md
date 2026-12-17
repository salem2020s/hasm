# Package 1 (382 authorized rows): branch-name quote check (URGENT, Q-H4 review H1 follow-up)

Method: every row (branch name with word boundaries, and the 10-hex SHA prefix) searched in all of docs, .github, scripts and tools of integration 0b5307b3, excluding hygiene evidence (`repo-hygiene`, `archive`, `queue/hyg`, `Q-H*-STATUS.md`). 8-hex prefixes of the 120 hyg5 heads were also searched: no hits. Full per-row result: `PACKAGE1-NAME-QUOTE-CHECK.tsv` (kind AUTH = first hit in an authority-type file: owner, authorization, migration, decision, status, coordination, licensing, review-records, protected, resume, phase documents).

| Mode | Rows quoted in an authority-type document | Rows quoted elsewhere only | Clean |
|---|---|---|---|
| main (208 rows) | 109 | 25 | 74 |
| int (54 rows: B1, B2, E03, E08) | 31 | 2 | 21 |
| hyg5 (120 rows A5-A7, reachable only from the HYG5 bundle) | 36 | 0 | 84 |

(Corrected version: the first pass missed names written as `origin/<branch>` because of a word-boundary bug; the check now matches them. Four more hyg5 rows surfaced: `docs/review-3.20c`, `docs/review-pr702`, `docs/review-pr709`, `docs/review-s7`.)

Rows in modes main and int stay reachable from main or integration after deletion, so a quote only loses a branch name. The 36 hyg5 rows are the risk: their head commit exists only in the HYG5 bundle and the full bundle after deletion, while an integration document names the branch (all by NAME, none by SHA). They are listed below as the corrected exclusion proposal for package 1 (do NOT edit package 1; the owner or lead decides whether to skip them):

```
docs/review-3.15-s6-draft 498235c00b6c4c5fd3af0759a22f02a9fb6fcdc7 review-records/3.15-S6-draft-review-2.md:28(name)
docs/review-3.20c 9d5c6b8e69fb72f2f724ab67983ced931690ea49 review-records/3.20c-review-2.md:3(name)
docs/review-4.6-s2-s5 a8c3d329fd9c277faf7f40d4f0f86ecf1693c593 review-records/4.6-S2-S5-review-2.md:3(name)
docs/review-41emac f3fb4b260781249f0ec9c0e56fd78a9c5f708221 review-records/lb-launch-package-review-2026-12-15.md:7(name)
docs/review-batch-e-2 0cf1e212dec6c018037100b330caa684de4e32c4 review-records/batch-e-delta-review-2.md:5(name)
docs/review-batch1 ffb0732fba7ce9f2f0061afbede3a074e616d73e review-records/BRANCH-3.19-register-review.md:6(name)
docs/review-broker-single 2919c8a1130348f4dbda4152f440964b9d7965b6 review-records/local-broker-single-review.md:3(name)
docs/review-console-flood-2 5bd7bf126fdb9769078dec473d771e4182c8640a review-records/console-cr-test-review.md:6(name)
docs/review-ct1 63db3d16007686ae498b117e1e1dffe49cbd4320 review-records/CT-1-update-apply-db-review-2.md:3(name)
docs/review-ct2 48203a9bbfc29cb37cf87e2e61bb6db4424fc1f5 review-records/BRANCH-ct2-access-policy-review.md:5(name)
docs/review-ct2-2 4201a237b258a9e0d1d296a39690f14678572005 review-records/BRANCH-ct2-access-policy-review-2.md:5(name)
docs/review-ct4 1baedce02b3064ce53f72f43a0a66a5ad5f5077f review-records/ct4-batchd-lows-review-delta.md:5(name)
docs/review-esc 9019ee5d4eb4bec7da282d3f614f17d95a156698 review-records/ESC-1-ESC-2-design-review.md:3(name)
docs/review-lw14 4a9a7f9b0dc4654d36a08cbeabcf7ee9ce0ba425 review-records/lw-m14-review.md:5(name)
docs/review-lwm12-ma-mb 855e6971824acf933407675c71f7080895ef9595 review-records/lw-m12-review-ma-mb.md:5(name)
docs/review-pr603-mc 463af4fc732059a8257d2ec00b4e170dae70e760 review-records/PR-603-merge-confirmation-2.md:5(name)
docs/review-pr603-r4 bc8456793b9c4ac9638368281eb4953380b2f02b review-records/PR-603-merge-confirmation.md:5(name)
docs/review-pr614-r3 e5de2894371227d013ae92c2e00bc85c2e9c21ed review-records/PR-616-review-3.md:7(name)
docs/review-pr615-r2 cee50b5802b19f7a9da25eea8083ea9137dfa2bc review-records/PR-615-review-2.md:5(name)
docs/review-pr625-r2 e9b4ba873ec1180acebd34828778ebd8c5fe6f98 review-records/PR-625-review-2.md:5(name)
docs/review-pr625-security 176d6cfaabe439296959c2710e1f3c0acfca2661 review-records/PR-625-security-review.md:5(name)
docs/review-pr633-r4 caf27e0049b1261904f6a97f45b873960916fb2a review-records/PR-633-review-4.md:5(name)
docs/review-pr635-r2 200a5ddaf9053ded4d58438de9b288cab923b7fc review-records/PR-635-review-2.md:5(name)
docs/review-pr662-r3 0a1cbeebdb9ea0e5329cd7f0d03f82126bbd6006 docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md:5(name)
docs/review-pr689 c7514fa2056812892d244737ca962067b219d926 review-records/PR-689-review.md:5(name)
docs/review-pr702 3563b3c7bcf896b044d3a5b8714d17a420911f18 docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md:5(name)
docs/review-pr704 5877fd0c8ef35c13310475469a44e2d1c78944d1 review-records/PR-704-review.md:280(name)
docs/review-pr709 5e4ecb408d9a7f2b938a5973b3215cbda6f0f94e docs/PHASE-3.13-S4D3-5I-REVENUE-DATE-DESIGN.md:5(name)
docs/review-pr713 e769d0c7d91aa7385b613a8dbd41c434305d6286 review-records/PR-713-review.md:5(name)
docs/review-pr717 225aa5b72e11d44604a3aa6c883a268fb2555439 review-records/PR-717-review.md:39(name)
docs/review-pr724 f0952f9d55b906c9aec199552bb8475aac972d86 docs/PHASE-3.14-PA3-REVERSAL-DIMENSION-GUARD.md:3(name)
docs/review-pr727 d9a41a64b56a0cb7db5225fd9d762c7aa92bebba docs/PHASE-3.13-SHAPE2-O2-DESIGN.md:7(name)
docs/review-pr732 2bc27027bbbc1e5bc24e992454c77d868bcb796e review-records/PR-732-review.md:3(name)
docs/review-pr733 0af6813d39eda69a9b75a511c271e3e8bc141a4c docs/PHASE-3.13-O2-1-PLAN.md:13(name)
docs/review-pr736 19f326678e15d0d866b3c4e1e2f9266cabb760e8 review-records/PR-736-review-3.md:5(name)
docs/review-s7 4aaeebe7a648dd8b9db5797ba986381d27d5a553 review-records/4.2-S1-licence-verifier-review.md:6(name)
```

Exclusion mechanism without editing package 1: before running, delete these 36 `retire <branch> <sha> hyg5` lines from the saved script (all in groups A5-A7). Result if all excluded: 346 rows run. The `main`/`int` quoted rows can run: their commits stay reachable.
