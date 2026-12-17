# Q-H4 owner request text: the 231 extra rows (D1, D2, D3, E01, E10-E12, F01, F02) (preparation only)

Status: UNAUTHORIZED. Nothing here may be run until the owner decides. Agents never run these commands.

## Backup and checks (done 2026-12-17)
Extra bundle `<backups>/hasm-extra-20261217T1327Z.bundle`, sha256 `c8d0f015eaf5023a1c9bf5e05adce8a1dc5239802789b6b713b3794efa89c9bc`: `git bundle verify` OK; holds the exact head of every one of the 231 rows under `refs/remotes/origin/<branch>`; restored to a scratch clone with identical refs and `git fsck` clean. The full bundle (1,134 heads) additionally covers them. Evidence documents of E10-E12 and F01/F02 are archived in `docs/evidence/archive/<branch>/` (archive index `ARCHIVE-INDEX.tsv`).
Per-row read-only dry run: `DRYRUN-EXTRA-231.tsv` (live head equals listed head for all 231; bundle membership; open PR (only PR 826, unrelated); worktree; documents quoting the exact SHA outside hygiene evidence).

## Result
| Group | Rows | READY-WHEN-AUTHORIZED | OWNER-CONFIRM-QUOTED (SHA appears in a non-hygiene document) |
|---|---|---|---|
| D1 | 10 | 9 | 1 (`integration/chain-with-security`, AUTONOMOUS-STATE.json) |
| D2 | 3 | 1 | 2 (`feature/tooling-linux-pg-test-harness`, `claude/v20-fix2`) |
| D3 | 2 | 0 | 2 (`claude/c7-merge-gate-patch`, `docs/owner-auth-package`) |
| E01 | 14 | 13 | 1 (`claude/lb-master-03-base`) |
| E10 | 39 | 39 | 0 |
| E11 | 39 | 39 | 0 |
| E12 | 37 | 34 | 3 |
| F01 | 44 | 44 | 0 |
| F02 | 43 | 42 | 1 |
| Total | 231 | 221 | 10 |
The 10 quoted rows are NOT in the command blocks; they need an explicit owner or lead confirmation that the quote may point to a bundle-only commit (documents: AUTONOMOUS-STATE.json, a review record, `docs/QA/.../ui-mod-wave3/README.md`, `OWNER-DECISION-REPORT-2026-12-13.md`, `TRANSITION-2026-12-17.md`; row-level file names via `grep` of the SHA).

## How to run (only after authorization)
Same procedure as `OWNER-RETIREMENT-COMMANDS.md` (preflight section 3 there, saved as one script, `DRY=1` first). Set `HYG5="<backups>/hasm-extra-20261217T1327Z.bundle"` and drop the other two `chk` lines; use mode `hyg5` (it checks `<sha> refs/remotes/origin/<branch>` in that bundle). Rows below are generated from the dry run; groups are limited to 50 rows.

### Group D1 (9 rows)
```bash
retire docs/phase-4-1-plan 3771ffa299f690e49cc9e1085420f55139976733 hyg5
retire docs/ui-wave2-plan 5996dbaa91b6c41f2f30a0e7900edbee3df3b2aa hyg5
retire measure/a1-record-only 257ae68947d68da7a98e6e0500a273629f959c2e hyg5
retire feature/session-rotation-review-test-r2931612124 9a8c118255bdf1a1771f888643d664baa617f4aa hyg5
retire docs/lw-packages-2 3ee5323c098603ce0065d312a92646112707d930 hyg5
retire docs/lw-m12-package 6544ae2d5658a92fa3f8203792522d140b0168b3 hyg5
retire docs/local-worker-packages eb9c01600440c8985a9950dd744c5aff4e10d952 hyg5
retire docs/lw-m6-package f9bf7e4618d8392a4a113816118125d2570ec5a9 hyg5
retire claude/v20-totp-flake f543a27b83dfa9b4bc484355b3b84f7c0b6b6e85 hyg5
```
### Group D2 (1 rows)
```bash
retire docs/review-v20-fix2 0f68f816e84bbfc8e85f484589fe1163a8714224 hyg5
```
### Group E01 (13 rows)
```bash
retire claude/audit-tree-1 afe9af07ccd889fd20e193f8802995b9c222d22e hyg5
retire claude/design-review-1 f7026f2d2058a4d9cca3607071bd5fc6336e469e hyg5
retire claude/design-review-2 6016dba5397df51479c199d78d9b254fd2919ea2 hyg5
retire claude/lb-master-03-recon 4c8eadc1aa4dc221b033c7fc272a11214dc65499 hyg5
retire claude/lb-master-04-analysis d8630315f1e89817ee3800cd7096a8cf0e80f330 hyg5
retire claude/lbm-04-delivery-review 53a2125c476e6ed264b7d54511eca75d15bd1715 hyg5
retire claude/q-l12-review 871e9147736a0f58908287d686f7ed8e12418690 hyg5
retire claude/q-l356-review 95296dd5fa6b53c37d056d80a7d62074066fad4c hyg5
retire claude/q-l7-review 5f4e3ed6e7f51b70d5428b336a2215e09b5b829c hyg5
retire claude/queue-replenish 2da9001a572a1e8925d63b4bfb3c6dbcca428608 hyg5
retire docs/local-sdk-operating-model 2ad02c388430c3cf20888afae9b3b7a4d31d85b8 hyg5
retire docs/roadmap-backlog-2026-12-08 9977bb44a781afa8ef6a71e2f4a831905cf58be4 hyg5
retire validation/s6d8-emerg-fix 9308d774889c0731c898c1c8c40d375710c4e27e hyg5
```
### Group E10 (39 rows)
```bash
retire claude/grni-breadth-review 3e5c6a7eb923eb21efc80d9d47b79556ff55f1e5 hyg5
retire docs/assist-628 3ed48614e51b9d1f95abcd8509af2427294cabf7 hyg5
retire docs/coord-rm7c-3-2026-12-09 021684c765c4789d326ffce5e089163c89153f46 hyg5
retire docs/handover-2026-12-01 4c5f4eabc3aa6b5867d3f0906c263ef9323897a1 hyg5
retire docs/handover-2026-12-10 9fd68e8f238ad801b7f74c63751ef5a85ea92462 hyg5
retire docs/handover-2026-12-11-final 70c4c120104649212dc9286b12dafff10855559f hyg5
retire docs/handover-local-sdk f58243542531e09d20b742b1295de5a394c2f386 hyg5
retire docs/handover-local-sdk-2 e922a4fd7e0f516b3122e69de977b370105371bc hyg5
retire docs/progress-2026-12-12 849611264503017106a7707dc09e61b2604f175b hyg5
retire docs/review-3.20-0074-rev2 4b2d378543b37048e330147f3ec95633f24d05bf hyg5
retire docs/review-3.20-0074-rev3 885a1a084f0d8c42abd45df9ace393d857fe2da0 hyg5
retire docs/review-3.20-0074-rev4 b9f4bbf495ca5befe3374187aa9a2725e1cbc142 hyg5
retire docs/review-3.20-0074-rev5 50553b9569a327143c86b3e53c8bff0dc9b7c44d hyg5
retire docs/review-3.27-m2 e21dd3cf4970ad019feb6f50619015f24716571b hyg5
retire docs/review-312-rev4 463ff3150dd8a78c5e7aa30ab9e59711c6650c8d hyg5
retire docs/review-312-rev5 0866d45b711688a728b63059650c7fcb35d5edb7 hyg5
retire docs/review-312-rev6 fc07a8c8c187628e83e6d91cd792f96a8e861927 hyg5
retire docs/review-312-rev7 f9f1deaeb0acd72d1d24317dbeef6cdc728c6b34 hyg5
retire docs/review-312-rev8 305155f901fb9d67c0f82b058c5761997e000b14 hyg5
retire docs/review-315-owner-dec 834c805237282af27342e481886da69b8041c15a hyg5
retire docs/review-324 c50fe4132594226c97f333ef5ab3dd01c540354c hyg5
retire docs/review-327-d578 0438c2c6544411e1ab299fd4b99bb68ce388f411 hyg5
retire docs/review-327-m1 cc8f37cba02da2be562bac0883fbbf7a39216f4c hyg5
retire docs/review-4.2-hsts2 f50913b5c90ac0d4786597c6c086acb647ae850f hyg5
retire docs/review-4.2-hsts2-2 31521d0e55548f4fc31b18344742c5a749193801 hyg5
retire docs/review-42-integrated fd5e0e9b990d07c7998b05af477dd87159d27b8e hyg5
retire docs/review-42-l2 26658a43d12cc6d7fbdef942397bf3119a156ae1 hyg5
retire docs/review-42-l3a 6717d91abf2fd3b836b73a29bd5e4757b9cbca2c hyg5
retire docs/review-42-l4a 71b81638abd2e784d3e0008f5b354f70ae2df1be hyg5
retire docs/review-42-s1 66e2c99454c40c49cfcbeda51eb55c741d5d58c0 hyg5
retire docs/review-46-s7 367a92816a3d5331c3a97150b08c024a794fa19e hyg5
retire docs/review-46-s7-lows 7868262f6d05751f8d810364c598c2e7ca15acd6 hyg5
retire docs/review-5.2-h1-fix ea4e6632a934fac81178063e4165ca26a491382b hyg5
retire docs/review-5.2-security 77eee2dcfe8fd5b6f07dfd9f97eadb1a4a51044c hyg5
retire docs/review-52-followups 7ca6370d8db40a68925221e51930d474747815c2 hyg5
retire docs/review-754-local-sdk-policy 2607f2515675fef6c1822a0374c3c94361fdb065 hyg5
retire docs/review-approval-read-lows a9719ba1659336a12d9b3cc975b541b739a850c6 hyg5
retire docs/review-batch-8-9-10 694eca7150039df1a810a9c50d4e4c29a1ccb1a1 hyg5
retire docs/review-batch-8-9-integrated df609bf40dead0a4d667401dc6ab73d558f77250 hyg5
```
### Group E11 (39 rows)
```bash
retire docs/review-batch10 20274c04050372ca725990318e09b2a28ba79e4c hyg5
retire docs/review-batch2 3d7324a23fe7ea2a4124f10eb0156764122109f4 hyg5
retire docs/review-batch3 e27bfbb788755801cc5532d258a2223733d918c2 hyg5
retire docs/review-batch4 3f56f2bf8ec55c9a1b884eca7bf9430ba79cb217 hyg5
retire docs/review-batch46 81287a8bae367b2a8def371ff28575f214008e4f hyg5
retire docs/review-batch8 cfe4af7880321436a6f61f25aee3f7edc1ec24e3 hyg5
retire docs/review-batch9 add4a9b42bac5ba11607e39a2190c4d45f6959c5 hyg5
retire docs/review-batch9-delta 3d86b7f28248ea793f1a15dc3f9a686a9fa0104b hyg5
retire docs/review-cloud-pg-lows 939fe56de358efa02d10ea1724e43f138298c592 hyg5
retire docs/review-cloud-pg-validate ae9c3998ac3e5ccdb77d27c88187d6520b57a643 hyg5
retire docs/review-cloud-pg-validate-merge 191b2d1d4f0e7ea1874753e480c82e605c8b502b hyg5
retire docs/review-codex-approval-read 875184ceed36dbc0d64adb93b0c7ee40eb488d4a hyg5
retire docs/review-docs-prs fb332327dd9aa7673e00aaa6fea852660db703b5 hyg5
retire docs/review-e3 fb2f7b2d34b6598b84daa0eb3be6a1d2890bbc5a hyg5
retire docs/review-hardening2 9efd396edd54cac1474c1336cf9b31666cf8c0a7 hyg5
retire docs/review-local-sdk-broker 7c4a25dcd297b8066d23abf435b50d5c9300a753 hyg5
retire docs/review-local-sdk-followups 3f1448c62032fc0029abc8a01a671c6499c9a9ed hyg5
retire docs/review-local-sdk-kit 6e227223e3a4bfb7d65ae415d84c0fe0524fe3ad hyg5
retire docs/review-local-sdk-lows2 a3414863d711c4d085f3388fcf69bba3ff5fe6fe hyg5
retire docs/review-local-sdk-verifier 0dd2fd825f61071c8629eafd49d3700375aa648a hyg5
retire docs/review-ls-bundle 7cadf5372ddc5352f76b0499099bd4efee3f8d58 hyg5
retire docs/review-ls-bundle-delta 559c92e917ce5e0c68416e0af03b321a48f69442 hyg5
retire docs/review-lw46 3f2a1cd766e032447d81eed18dce53d906f064c6 hyg5
retire docs/review-lw47 0257b7d6eed0deeda1008478a7114dc2cdf1bdd0 hyg5
retire docs/review-lwconsole-noprogress 726faaf321421ac32a7806ddb038daee2198d895 hyg5
retire docs/review-merge-768-772 073215fc264ffb0fdeca970fb6214981fc0b1fc0 hyg5
retire docs/review-merge-773-772 4a5bad67e84508e0161d9918a7e0509dae7fb46b hyg5
retire docs/review-mig-delta 723b7cbccb762cbd99945dc1fd61271ad73f1f4d hyg5
retire docs/review-mig-integration 08861a72b7331c2953f3bedf6a771c8056b76ed9 hyg5
retire docs/review-mig-option-a 7f9ab9bd678e2fbdc2a1613266322c6ce747cd99 hyg5
retire docs/review-nc-d1 0060b9a066eaacb544a9c75801ba8b1c48a80374 hyg5
retire docs/review-nc-s1s3 f10e777d0d192af01fb2be2d2bf958632c62772f hyg5
retire docs/review-nc-s7 f2d6569d5037565a13f3a99ed4396e0bdbb00217 hyg5
retire docs/review-noprog-merge b99f3bd8440e2d5daa7d1283236cdaedd8d11b0c hyg5
retire docs/review-pr682 98d15aa3b314a8185dfacaaf66611afb4c1d5d28 hyg5
retire docs/review-pr688 115892470bb5fda4c5dcfce75ea696a6a73897f8 hyg5
retire docs/review-pr690 06588e2b48c733f3a704ad868977c7dec3694209 hyg5
retire docs/review-pr691 8cefe47fc54da2f0d0c9b4d0b2e3cc13adea456b hyg5
retire docs/review-pr692 2895ebdba1fa650ded6500ebb4713d9ea8e2793d hyg5
```
### Group E12 (34 rows)
```bash
retire docs/review-pr751 5dc636ff97f31d6c3089fc8f2631abd8faeed7ec hyg5
retire docs/review-pr751-2 71aad38e974d82a224703fb61f69f6f4d5920ffd hyg5
retire docs/review-pr762-merge-only b044df4049e4196617731267a9a574586721a18b hyg5
retire docs/review-pr763 91c86329062bf6ee118e00c230ed279169bca420 hyg5
retire docs/review-pr768-merge-only 602af3c027f4f5125f7263f89c09b176b971d27a hyg5
retire docs/review-pr769 41f857da9f10d0cdb19746e780a51863ddf6fde2 hyg5
retire docs/review-pr770 710d2e47b29492d0d2225d79afed7bfd22a4da1e hyg5
retire docs/review-pr770-delta 8b9246fa301f23d87b129cdfea2561eb380e9fd7 hyg5
retire docs/review-pr770-merge-only a2b3094aafd984070dd06e9166e30ad21512ac08 hyg5
retire docs/review-pr770-merge-only-2 50daa36dc0edf794ac1c720a4deb3d69b6423819 hyg5
retire docs/review-pr771 02d4e436b99efa25777a0bcd5484368506a3f2e0 hyg5
retire docs/review-pr772-merge-only 89e56ecda05f737c177ba50a08e32d2131ef328c hyg5
retire docs/review-pr773 f09293fa8c4cc002f930c8326d2eae0324eb2f1d hyg5
retire docs/review-pr773-merge-only-3 966055cd7e95a8603d706aa9dbe534a6cf0114c4 hyg5
retire docs/review-pr773-merge-only-4 c8e4a5503fa8b17101ecfcf865f48ba2f721f2bc hyg5
retire docs/review-pr777 ff4568ad99d3813a3144a1892b2c2443ee4fb0d7 hyg5
retire docs/review-pr778 6f7373574e1945eccce1f229f595096142a241ca hyg5
retire docs/review-pr779 662ff737dda0b2b6b0066dec0499295e8f375f7d hyg5
retire docs/review-pr781 77f9a4f7c905e16328013e46fde2a24d42f1d100 hyg5
retire docs/review-pr783 f6bd75ee5a07986e8bc1daeab01dbacb853c53c2 hyg5
retire docs/review-progress-2026-12-13 edadbd1c2e502eb1d87a84c78cf5c0adba16de99 hyg5
retire docs/review-ps-count-fix fe0ac62a34b29979091812d8f06ff784094f6066 hyg5
retire docs/review-s6-matcher-parity 9be6ce76d4c88b3b7c11e99b02e0e03c5ed011d9 hyg5
retire docs/review-tooling-batch-2 931dbde66e50b66bf134967fa743a6375e42b783 hyg5
retire docs/review-ui-mod-wave1 7c1f4983ea142088609fb328d76604ec8b8705de hyg5
retire docs/review-ui-wave2 c266b0c443a15369eeaab481a55dd73ae27da70b hyg5
retire docs/review-ui-wave2-followups df7a529bf18aa08645ae2bc185d7329f799f9f32 hyg5
retire docs/review-v19-v21 89b4e076065c84636a6633a16add0033733ba96c hyg5
retire docs/review-v20-fix3 7666475fe97ab91b3373d61a7d89768c442a914d hyg5
retire docs/review-wave3-2 f7522f8f14c24f392b5902b064ac4109bef95106 hyg5
retire docs/review-wave3-design e0914ba62ed0dde2f804d123ce8bd2c2211a5edd hyg5
retire docs/standing-instructions-2026-12-13 4f22b3db19c8a24b108fb5436510ce1ded7a1bfd hyg5
retire docs/validation-ui-f1-f6 f179faecedc9fb4c967fa19cf1cd9e460709aea4 hyg5
retire validation/merge-gate-green 56592af49b7cb589efc6d07baa92f207a17d4b14 hyg5
```
### Group F01 (44 rows)
```bash
retire chatgpt/lb-master-02-preparation d0438a554f442ff4ac0e1555e281310262ebd9e6 hyg5
retire claude/hyg-review-1 28065841d471032a047f2cf8a2d7b5eba471e1a4 hyg5
retire claude/lb-master-03-full-prep-b 7d0a3bdba821dcdacb374af89ba58ccbc90e2d19 hyg5
retire claude/lbm-cloud-response b5992d1723f426ad22675ac8bff7ce69c77437a4 hyg5
retire claude/ls-blocker-audit-a 71b5ade9ec756de01a8eb893b3f49dc9eee3389c hyg5
retire claude/ls-blocker-audit-b f2342aa64a5d7faabf7b1e891ba422ab1e333625 hyg5
retire claude/ls-ls001-rehearsal d1604b295c53d448f1e04bb621e36f43d2659347 hyg5
retire claude/lw-m13-continuation fd72c957fb4297b54f4a88a5c52cd7996bbd2606 hyg5
retire claude/mig-0076-0082-final 5b96964eb1e29bfe14254f84f5f71c0ac64b946f hyg5
retire claude/mig-s6-review2 ece66f54e1a0e00e24882c2c064e542ff8a5549f hyg5
retire claude/mig-tail2 7da28f89da655483d64cb063171834853328cf23 hyg5
retire docs/3.13-readiness b93e619e26b53f0c2c34b253093255a69b63c3ac hyg5
retire docs/3.18-readiness 24817689c632b4be89441c21c1b20f8d3a62a0ac hyg5
retire docs/batch-baseline 9a3d5cb8258be964ee24521b489c646a9b8fdc61 hyg5
retire docs/batch0-execution-readiness-supplement 0a4de93dad865fb719c33c6542f4b193973d4e40 hyg5
retire docs/handover-2026-12-13b bc94ec5721e31bd2a5dc6f89b3e8af841d017d7c hyg5
retire docs/local-v3-final-preparation 27b0904fd758ff0e5a8b61d05deaad7655628c62 hyg5
retire docs/lw-next-packages f32361de03cf5001e2e09bd58586dae1f7461326 hyg5
retire docs/p0-1-evidence e2f636754b5c23ef40084703d32f9a096d185f27 hyg5
retire docs/review-0055 1a2074d613a4a18b89244287d9e6bdae0f9be84a hyg5
retire docs/review-0055-r2 f119d89436cc8cb8f392c36b2921dd29139d2939 hyg5
retire docs/review-0055-r3 ddabea437b460782f51ba3e623cdab84b27939db hyg5
retire docs/review-0055-r4 a43f526ab5c92caf14b13561b06ad5b74f3daa57 hyg5
retire docs/review-accounting-m2b cff85edcfba07087db388c832dfbbdaebd4e413b hyg5
retire docs/review-accounting-m2b-2 883ff093dfd0f425ca47ca1fa8dbaa1dfe59c874 hyg5
retire docs/review-ar002 82e7bb63f3eb74bc2b709b7554f65db016277db5 hyg5
retire docs/review-batch-c5-lows ecf2e0cd96d8493abf9a7f03a2128f1daa53390b hyg5
retire docs/review-batch-d 5c2227e8c0bfcd3b6c8ac8ef3a9b7c0494804818 hyg5
retire docs/review-batch-int-1 a48fbc6b32b338498bfd891945416d86bc01114e hyg5
retire docs/review-batch-int-1d af9cd52cd974a7a6d6f54e7a3de7c81a10374340 hyg5
retire docs/review-batch-int-2 080b3143ec37e802c3dc0a4d28de72e5dcc0c837 hyg5
retire docs/review-batch-int-2d a5bce856673e595164916fda84aaa6ebbe45957a hyg5
retire docs/review-binary-policy 9ba749106e9c3348a35d678b3756134460901609 hyg5
retire docs/review-binary-policy-2 fae34a832fae6ab5a4d6b9f5d99abb4a82ccf913 hyg5
retire docs/review-broker-b2 89fdfc3892cd74510f2f8f84bac8b93e1968da38 hyg5
retire docs/review-broker-b3 ba6137e90791f7c0683604111c29e9715c7647ff hyg5
retire docs/review-broker-b4 cdc74c0399c2e724c70ad3c87f05a901dbcf2fff hyg5
retire docs/review-c1b fa4af58ea8c08bfa5e6c393a908b58edcff12f4f hyg5
retire docs/review-c1b-r2 2448e43eeafcb66e43a49efa239f23339470b935 hyg5
retire docs/review-c1b-r3 4bb7bec5cba100dbbd55226c4d4cd1f5e85b998b hyg5
retire docs/review-c5 ad1c97b341590fea209ff8587fba03588e4f7a33 hyg5
retire docs/review-c7 9373f5572cb77985d9c107d71ec3a0498ef38e74 hyg5
retire docs/review-codex-file-import-fixture 56bec7a4d7b65ff025b3e1ad925996f47cfeeb75 hyg5
retire docs/review-console-reliability edf3f9dac6ab566640dbf33774b8fab8c43b52e6 hyg5
```
### Group F02 (42 rows)
```bash
retire docs/review-ct2-lows a46696b4bdcf624f135b087c6cdec0fe148105e8 hyg5
retire docs/review-ct2-lows-merge 88951bc42a6912592e34de6a98b38e4a3622d151 hyg5
retire docs/review-handover-final c661de558344d2c88cf709076714b8427e436bdd hyg5
retire docs/review-idn 7ba6a2026a5b04cf26b00aec83bc676bc946afa0 hyg5
retire docs/review-local-direct-push a26882fe16d6177e836262fa019982e76f6f00a1 hyg5
retire docs/review-lows-cleanup 2eff633d2bb95e3156d851c17566c62038e97a4b hyg5
retire docs/review-lows4647 5dbb329d03eb1a18a78db8103c636feed8aa066e hyg5
retire docs/review-lows4647-delta 7d7689bb25006cbfc730eef3da4b0b58cd3999a9 hyg5
retire docs/review-lw13-foundation-guards 6d1999b612b842571b4e2fa6feaf8d296c2717a9 hyg5
retire docs/review-lwm1 85e5cbb34ad0e783d493222c81b85a8adf57dc7a hyg5
retire docs/review-lwm1-integration e342a5c42452e3f90139284e7f13db0b1d8cd62f hyg5
retire docs/review-lwm1-integration2 a2476d3521dea8a76307ef4da5433377ff5683db hyg5
retire docs/review-lwm2 9df2c5d0d418e86dafd66fb4f3f2c4e6139afd29 hyg5
retire docs/review-lwm2-integration a1e23087a14c062d4018ab5cd528bf59fe67855a hyg5
retire docs/review-lwm3-integration efbfd4a12a33370789ed395c3307185109d0a6fa hyg5
retire docs/review-lwm6 cc048bef58acd2adbb2df44c971b99583928ec28 hyg5
retire docs/review-migrations-0072-0075 1ab36e7d5193954ad698b5827e47396f2dad6c0f hyg5
retire docs/review-multi-agent2 077bc5723669ab50f756763f4a21c0c09fe9d55c hyg5
retire docs/review-multi-agent3 aedd283da5cb41148f795cd039b235c019890678 hyg5
retire docs/review-multi-agent4 9928a89ecb2b09daa487d174f81c8712d5520b07 hyg5
retire docs/review-pg-gate-recursive 9e9e6d231c771a0ada8d040d2af8d53ef5291dfa hyg5
retire docs/review-pg-runner 916744c1ca2906a6811f675ab5b10b408d6480cc hyg5
retire docs/review-pg-runner2 294885b7104bc08748fe76138397d6a69c4b7a1e hyg5
retire docs/review-pg-runner3 719f29b8ebc222687ca1ab7b855ca760d220a83f hyg5
retire docs/review-pr324-e46272c6 4822778c87e07c66f8558e0dbd9f12f8f0a916a6 hyg5
retire docs/review-pr775-0f3eb656 2d27f1db9fda303dfa43a4ca1f0586ed28c2596a hyg5
retire docs/review-pr775-confirm d546aa490516d3cb18b4e0ee9395ee93bcde6ae8 hyg5
retire docs/review-pr788 71b4779fffba3e442bce8132a5a3292ead97516c hyg5
retire docs/review-pr790-efcee52 0b4bcd3460ed11daa8a3e3d7033b63ae058b6e9a hyg5
retire docs/review-pr791-e87bf903 72356446583399d1d57579a350ae6890c7a8e140 hyg5
retire docs/review-pr792-0d4093a5 8d2070bb7ef3b90cd55e26463948889cdc1b6898 hyg5
retire docs/review-pr792-7f0ead53 387144ef2a2284bc0751a98785c2833ac4180ac8 hyg5
retire docs/review-pr794-56618044 7fab8d7d3729e579493b71fc8e0fbdbf8af8adda hyg5
retire docs/review-pr795-fcc3cbb0 b9461d41be636358d8cf6be141c0cb6bea1b68b2 hyg5
retire docs/review-pr799 6a7f6d1d440a497a4d21294738df47316d903283 hyg5
retire docs/review-sec005 f8cb8a0f5b507f63956a11c01df0a94b25aefb2e hyg5
retire docs/review-sec005-r2 455b4c59366b45c59fcc95e5e75051eb6bb299d3 hyg5
retire docs/review-shutdown-handover ac88ae3d807cb734a6eb068aae4ca8fa4c1b9e53 hyg5
retire docs/review-sp13 f4e76cc98ea33008141846766a53e8923ff13609 hyg5
retire docs/review-ui-f1-f6 5608953337eab2898d09629578ffb217099ea2cf hyg5
retire docs/review-ui-f1-f6-2 f5ee40ad9d8b38f0665133cdd4ba85f85677a440 hyg5
retire validation/merge-gate-red 60b234bed9447749ff173707b80f1102c3385749 hyg5
```
