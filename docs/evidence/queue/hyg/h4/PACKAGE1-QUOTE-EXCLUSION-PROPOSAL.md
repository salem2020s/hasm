# Package 1 (382 authorized rows): branch-name quote check and exclusion list (Q-H4 review H1, D-H1)

Method: every row (branch NAME with word boundaries, where a trailing `.`, `,`, `;`, `:`, `)` or quote ends the name, and the NAME written as `origin/<branch>`; plus the 8-hex SHA prefix) searched in docs, .github, scripts and tools of integration d6a9f5368 and later (the branch merges it), excluding hygiene evidence (`repo-hygiene`, `archive`, `queue/hyg`, `Q-H*-STATUS.md`). Per-row result: `PACKAGE1-NAME-QUOTE-CHECK.tsv`. AUTH means the first hit is in an authority-type file (owner, authorization, migration, decision, status, coordination, licensing, review-records, protected, resume, phase documents).

| Mode | Rows | quoted in an authority-type document | quoted elsewhere only | clean |
|---|---|---|---|---|
| main | 208 | 120 | 23 | 65 |
| int (B1, B2, E03, E08) | 54 | 33 | 2 | 19 |
| hyg5 (A5-A7; heads reachable only from the HYG5 bundle after deletion) | 120 | 37 | 0 | 83 |

Rows in modes main and int stay reachable from main or integration, so a quote loses only a branch name. The 37 hyg5 rows below are the risk (all named, none by SHA). The first pass missed names written as `origin/<branch>` (four rows) and names followed by a full stop (`docs/review-pr678`, quoted in PR-678-review.md line 5).

## Ready-to-apply exclusion: delete these exact 37 lines from the saved package 1 script
Package 1 itself is unchanged. All 37 lines are in groups A5, A6 and A7 (mode hyg5). After deletion 345 rows remain.
```
retire docs/review-3.15-s6-draft 498235c00b6c4c5fd3af0759a22f02a9fb6fcdc7 hyg5
retire docs/review-3.20c 9d5c6b8e69fb72f2f724ab67983ced931690ea49 hyg5
retire docs/review-4.6-s2-s5 a8c3d329fd9c277faf7f40d4f0f86ecf1693c593 hyg5
retire docs/review-41emac f3fb4b260781249f0ec9c0e56fd78a9c5f708221 hyg5
retire docs/review-batch-e-2 0cf1e212dec6c018037100b330caa684de4e32c4 hyg5
retire docs/review-batch1 ffb0732fba7ce9f2f0061afbede3a074e616d73e hyg5
retire docs/review-broker-single 2919c8a1130348f4dbda4152f440964b9d7965b6 hyg5
retire docs/review-console-flood-2 5bd7bf126fdb9769078dec473d771e4182c8640a hyg5
retire docs/review-ct1 63db3d16007686ae498b117e1e1dffe49cbd4320 hyg5
retire docs/review-ct2 48203a9bbfc29cb37cf87e2e61bb6db4424fc1f5 hyg5
retire docs/review-ct2-2 4201a237b258a9e0d1d296a39690f14678572005 hyg5
retire docs/review-ct4 1baedce02b3064ce53f72f43a0a66a5ad5f5077f hyg5
retire docs/review-esc 9019ee5d4eb4bec7da282d3f614f17d95a156698 hyg5
retire docs/review-lw14 4a9a7f9b0dc4654d36a08cbeabcf7ee9ce0ba425 hyg5
retire docs/review-lwm12-ma-mb 855e6971824acf933407675c71f7080895ef9595 hyg5
retire docs/review-pr603-mc 463af4fc732059a8257d2ec00b4e170dae70e760 hyg5
retire docs/review-pr603-r4 bc8456793b9c4ac9638368281eb4953380b2f02b hyg5
retire docs/review-pr614-r3 e5de2894371227d013ae92c2e00bc85c2e9c21ed hyg5
retire docs/review-pr615-r2 cee50b5802b19f7a9da25eea8083ea9137dfa2bc hyg5
retire docs/review-pr625-r2 e9b4ba873ec1180acebd34828778ebd8c5fe6f98 hyg5
retire docs/review-pr625-security 176d6cfaabe439296959c2710e1f3c0acfca2661 hyg5
retire docs/review-pr633-r4 caf27e0049b1261904f6a97f45b873960916fb2a hyg5
retire docs/review-pr635-r2 200a5ddaf9053ded4d58438de9b288cab923b7fc hyg5
retire docs/review-pr662-r3 0a1cbeebdb9ea0e5329cd7f0d03f82126bbd6006 hyg5
retire docs/review-pr678 27057a70c57c22a42822c8edb8db0aa84284e938 hyg5
retire docs/review-pr689 c7514fa2056812892d244737ca962067b219d926 hyg5
retire docs/review-pr702 3563b3c7bcf896b044d3a5b8714d17a420911f18 hyg5
retire docs/review-pr704 5877fd0c8ef35c13310475469a44e2d1c78944d1 hyg5
retire docs/review-pr709 5e4ecb408d9a7f2b938a5973b3215cbda6f0f94e hyg5
retire docs/review-pr713 e769d0c7d91aa7385b613a8dbd41c434305d6286 hyg5
retire docs/review-pr717 225aa5b72e11d44604a3aa6c883a268fb2555439 hyg5
retire docs/review-pr724 f0952f9d55b906c9aec199552bb8475aac972d86 hyg5
retire docs/review-pr727 d9a41a64b56a0cb7db5225fd9d762c7aa92bebba hyg5
retire docs/review-pr732 2bc27027bbbc1e5bc24e992454c77d868bcb796e hyg5
retire docs/review-pr733 0af6813d39eda69a9b75a511c271e3e8bc141a4c hyg5
retire docs/review-pr736 19f326678e15d0d866b3c4e1e2f9266cabb760e8 hyg5
retire docs/review-s7 4aaeebe7a648dd8b9db5797ba986381d27d5a553 hyg5
```
Applying it: save the 37 lines to `exclude.txt` and run `grep -vxFf exclude.txt retire.sh > retire-345.sh`, then run `retire-345.sh` (check `grep -c '^retire [a-z]' retire-345.sh` shows 345 plus nothing else removed).
