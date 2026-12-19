# Package 3c candidate list: independent review (2026-12-19)

Reviewer: independent Claude agent (Sonnet 5.5), not the author of the list. Read-only on all remote branches; nothing was deleted or modified. Input: `docs/evidence/repo-hygiene/PACKAGE-3C-CANDIDATES-2026-12-19.tsv` and `BRANCH-INVENTORY-2026-12-19.md` at `origin/local/hygiene-2026-12-19` 940662f06. Integration branch `feature/batch-1-2-cloud` live head e842ef96637ff662c4ac1f8868d888a7e289a6f1 (the inventory used a5c9406df; the check was repeated against e842ef96). main = e1da17897 at review time.

## Result
- Candidates read: 159 (144 CANDIDATE, 15 HOLD-REGISTER-MENTION).
- Checks 1 to 4 (live head equals TSV head; ancestor of origin/main or e842ef96; exact head present in a verified backup bundle; not on the never-delete list, not an open-PR head, not checked out in a worktree): 158 pass, 1 fails.
- OUT: 1 (`claude/vite-lockfile-bump`: open PR head, also an ACTIVE register row Q-C13).
- HOLD verdicts (15): 9 CLEAR (register mention only cites history, content preserved), 5 KEEP (pending or explicit keep reference), 1 OUT (above).
- CONFIRMED FOR DELETION: 153 = 144 clean + 9 cleared HOLD. KEPT back: 6.
- Ancestry split over all 159: 9 ancestors of main; 150 ancestors of the integration branch only (counted by first match, main first).
- Zero live-head drift, zero missing branches.

## HOLD verdicts
| Branch | Mention (at e842ef96) | Verdict |
|---|---|---|
| claude/c1b-lwm14-wiring | INTEGRATION-STATUS owner-decision row (LWM-14 codes): "routes WIRED on branch (not on main until merged)" | CLEAR: location note; head is an ancestor of the integration branch, so the work is preserved. Register wording should be updated at the next docs PR. |
| claude/cloud-ops-1 | no own mention (substring of `-e` and `recover-` rows) | CLEAR |
| claude/cloud-ops-1-e | COORDINATION Q-C9 row INTEGRATED @ a20b32979 (Opus APPROVE); queue row 355 still says READY (stale); Q-L4 cites it as history | CLEAR: integrated, ancestor of integration. Stale READY row to be corrected. |
| claude/local-batch-prep | INTEGRATION-STATUS record RECORDED: document `docs/strategy/mig/final/LB-NEXT-LOCAL-BATCH-PREPARATION-2026-12-15.md` | CLEAR: file exists at e842ef96. |
| claude/q-c10-n6-guards | COORDINATION retrospective tree check: ancestor of HEAD | CLEAR |
| claude/q-c15-l7-fixes | same | CLEAR |
| claude/q-c16-e2e-fixes | same | CLEAR |
| claude/q-c2-wiring | Q-C2 row INTEGRATED; retrospective tree check | CLEAR |
| claude/recover-cloud-ops-1 | Q-C9 row INTEGRATED; Q-C9r DONE; retrospective tree check | CLEAR |
| claude/q-c14-l5-fixes | COORDINATION correction text: "Source branches ... stay undeleted" | KEEP: explicit keep instruction in the register. |
| local/q-l10-draft-sync | same sentence | KEEP |
| claude/r7-0078-apostrophe | INTEGRATION-STATUS MIG-R7-0078-APOSTROPHE: owner authorization of the 0078 hashes stays PENDING | KEEP: pending owner item names the branch. |
| claude/sql-drafts | INTEGRATION-STATUS MIGRATION-NUMBER-ALLOCATION-DRAFTS: OPEN, drafts for 0089 and system 0049/0055 still pending exact-hash authorization | KEEP |
| validation/r7-run-b | same MIG-R7-0078 row (throwaway validation branch, r7 execution NOT VERIFIED) | KEEP: tied to the pending item. |
| claude/vite-lockfile-bump | Q-C13 row ACTIVE; also an open PR head | OUT |

Two clean-marked branches gained a mention in the newer register: `claude/m2-cloud-fixes` (DECISIONS D-675, review citation) and `claude/perm-prereqs` (DECISIONS D-640, "D-639 is on origin/claude/perm-prereqs"; D-639 exists in DECISIONS at e842ef96 and the head is an ancestor of it). Both are history only: kept in the confirmed list.

## Method and commands
- Live heads: `git ls-remote --heads origin` (517 lines at review time). A candidate passes check 1 only if the live sha equals the TSV `exact_head`.
- Ancestry: `git merge-base --is-ancestor <head> origin/main`, else `... e842ef96637ff662c4ac1f8868d888a7e289a6f1`; also confirmed that e842ef96 is an ancestor of the live integration branch.
- Bundles (under `<backups>`): `git bundle list-heads` of `hasm-full-20261217T1327Z.bundle` (1,947 refs, `refs/heads/<branch>`) and `hasm-residual-20261217T2213Z.bundle` (624 refs, `refs/hygbundle/<branch>`); a candidate passes if either lists the exact head under its own branch name (157 matched in both bundles, 2 only in the residual bundle, 0 in neither). sha256 recomputed: full `acc09fd41e15cd006561c94209dea7e5ded50f70828fe2b8be6b737f6e974c42` and residual `5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c`, both equal to the recorded values. `git bundle verify` was not re-run; list-heads and sha256 only.
- Never-delete: name patterns (main, feature/batch-1-2-cloud, claude/adoring-keller-0esvwk, feature/m1-docs, codex/*, chatgpt/*, launch/*, local/review-*, design-artifacts/revision-3-final); open PR heads from `gh pr list --state open --json headRefName` (4: claude/vite-lockfile-bump, feature/m1-docs, feature/batch-1-2-cloud, claude/repo-hygiene-01-archive); `git worktree list` branches. Only vite-lockfile-bump hit. None of the 159 is in the owner-blocked H set of the inventory.
- Register: `grep -F` of every branch name in docs/INTEGRATION-STATUS.md, docs/COORDINATION.md, docs/DECISIONS.md at e842ef96, for the 15 HOLD and, as a cross-check, the 144 clean branches.

## NOT VERIFIED
- `git bundle verify` and restore of the bundles were not repeated here (recorded as done in the Package 3b record).
- Open-PR list is a point-in-time read; the executor must re-check live head, open PR, worktree and the 48h quiet rule immediately before each deletion.
- Branches with GitHub-only metadata (PR comments, checks) are not covered by bundles.

## Confirmed list (153 Branch/Commit pairs)
Branch	Commit
claude/allocwrite-seam-fix	eda12a42afe4cd2b08bb6c65d2f041676987b04b
claude/ar002-codes	52501b7aa9e3ae3aeec95cd50f656188b43eb3d0
claude/c1b-lwm14-wiring	6a9105e220b9e56ad5a5f43dd2deee1c77ee1771
claude/cheque-b-0084-design	182675ab0cabab4810142b01ea41dbb572ed5325
claude/cheque-b-review	2f445afef989d677f3f842147555c65f36c8ef5f
claude/cloud-night-data	da09981ddeb87f4295e48565525d5df29e617244
claude/cloud-night-data-3	c605ffea216a8e9a4ff816b9e72f38f2a21bcb1d
claude/cloud-night-fin	99c71147d297e7144f43571aa918a965d2b070b6
claude/cloud-night-fin-2	a43cd203e8e7741cac592cbe2ef7141c7c8cc8dc
claude/cloud-night-fin-3	857022de8c11b2df3d9bcf153ef5a68c3b4eb638
claude/cloud-ops-1	2a64d7987b88299b659bdca29efe80ca4a639ea8
claude/cloud-ops-1-c	efa48e61f031afafae9094be3902d26a001e5f4a
claude/cloud-ops-1-e	f2c41199839553b32d01a62632a529cf69b9b6f8
claude/company-0079-d5m1-review	b087d3f301c667fe9575ea3b13a32eb954027912
claude/company-header-cleanup	1c8fd804f6c1c862ef794190915430b73aed8c85
claude/cu1-codes-2	66a555530a40b4ae6988bfc8545b2b15072f4bd1
claude/cu10-fx	37d13338bf6bc4997e42a3d8beffee918fa23edc
claude/cu6-d214-test-composition	ef36772a484f8bbbf7082a2b732eaf65266a8751
claude/cu6b-rounding	157bb5ff2323696a6c0aae9751a2d746492d42fc
claude/cw5-cw6-contracts	4b01a23871bffecbb021d3ec357f17f817dc4bf6
claude/cx6-providers	20e16c201a545c9e9172f90dfe467dd68ff10fc8
claude/d668-stale-test-refs	910d681095957135df2af7259c614aec573b017a
claude/dev-base-lb-master-01	1255ff80f97169af1a05353e9862ad1897021353
claude/dp02-auth-request	34d43cae20cea72869f3dbdf2ce35ce6d6fc609b
claude/ds16-review	85dbedecc866b3b8f3bd0d099d795eefbbc220f1
claude/ds17-review	73ed84663b20f5d9229b82234dff7eef1aaaf9ed
claude/ds17-spec	a04fa61d73108bcdd55b268762cfcdf1d9995f50
claude/e2e-fixture-mfa-enrolment	a31f4b37fb266f2783045b86ea7a460f450ad331
claude/e2e-fixture-v4-permissions	fd1335d781d9707fb78f4b2d15c89ea09c8dc7ca
claude/effort-plan-2026-12-16	cb83b5400f4d5b3ed1e17ab83dd1d29dd9e3d794
claude/emergency-mac-analysis	098ffc2627b3aa3ee1dfc9ce523eccbb2c5ad662
claude/emergency-test-fix	a8d786120512ba657e5445c9fa64c9856c21e6cb
claude/errorcodes-parity	a54cbc39fd34bd3931c09c2ec0eccf6476d10aea
claude/fin-delta-review	205c19ac2e9ad797bc816a097e93b79aa15e7416
claude/fin-review	e5d90236e86f0025f737890bf3b05a526ae061fa
claude/final-cand-lb-master-01	693211b671c2725269973db0e71a75a67e2021c9
claude/final-cand-lb-master-01-reg	838cf9537bd7a09cd8658548c2929630f56791cd
claude/finish-binary-policy	32d787751ac23322c742f0eda169780f80746d81
claude/fix-update-ops-flake	e8e8f2a344073e08e7cc7c88db258d3d149f207b
claude/followups-idn004-cu10	2bcb866092376699070a44c10090e99eedf8d7d8
claude/fx-closing-rate-reconcile	bc60bdc7325063565c619e36bf0e0d9764b3b108
claude/fx-reconcile-delta	0a34695cb50cf0a119276c4692991ba671b475ff
claude/identity-probe-cloud	124677b730906202dc2ccd7641120930351a69b5
claude/idn-002-003	8a9341319f4b62cb55a217702586d49f2de80dc7
claude/idn002	d579aa2c023c7c6169f06af5e8c39bc904bcdee9
claude/idn003	28637e1cfaad7d0270518f0e0e7653bcfc841e57
claude/idn004	b404309894d64d91f135f0ebf0d79f62fa028579
claude/lb-corrections	877f25185f95895042b488a5b851d98764db8e63
claude/lb-integration	1a8bf72c27b10d50e98a357971984739d6d908f4
claude/lb-launch-package	10da3d5acc8802f10319eebc8796840f6a843e05
claude/lb-next-batch1-fixes	68a4c4eac00cf1b6ab65e3cde8f03569d1004c7f
claude/lb-next-batch1-review	2ba91166f88ad7003c44c141fc3fd3a90b6e0401
claude/lb-next-batch2-fixes	81217a8757511ce586bb99ede6a219703d452c5b
claude/lb-next-batch2-review	92126d945ebf436e1c32d4cf67f45aabd9ca3829
claude/lb1-corrections	9499f17ec043d433f4ac6cd7a569ebd71221e212
claude/lb1-corrections-2	a3bb9f168e0217fb0d9dddd6ca91aa8a219033c5
claude/lb1-corrections-3	4c0b270c0013f97bc7af957254850a846d118437
claude/lb1-followups	f1d72eecde11cc61a7cc2e5c3e095a4bbe75af4c
claude/lb1-review	4605ac3c7d3be592e2230846885260290172b2ad
claude/lb2-cloud-requests	9445723b2bad17265ebe88b1fac84db212077710
claude/lb2-delivery-review	343bfb541f4ef2fb3c64b535ad779d54ee5d0850
claude/lic-001	e7fe4d6c49bd577d1355d0e3b7b3fa625400b8d1
claude/lic001	dcf427a2ae62f806f8fdec140f59a4effaeddf5b
claude/local-batch-prep	62cb2f64618c0b0cb6f01b8c58a4fb3a1c58ab1d
claude/local-v2-intake-mech	259fc139c707293ccf811ead1854dcbe23c4909f
claude/local-v2-integrate	ce74179d321003393cf61600748274a7e288a4cf
claude/local-v2-integrate-fixes	c8b0068775ebb70ecfc04b19c3d6301ea6e025b6
claude/lw-m14-integration	2f1de9f2536d795b475d714cb0e05f7d18f568e4
claude/lw-v4-launch-candidate	dc476ca7553e110cb2f62d70f3d88d440832bc98
claude/m2-cloud-fixes	d9161bd968629764ccb527361523caa49d392cc3
claude/m3-wiring	b02a69cec6200e8b08d5866300008ee3023153c5
claude/n4-entity-lookup	dc1bc35717cbed1915453e04ec87a46a3dea680d
claude/n4-repin-confirmation	71a966d00b11ceadcef8ac42da875aea1e2ecd13
claude/n4b-lookup-route-mapping	1eafff948d22a594520cca60cc3eaf4c0f57b822
claude/ops1-delta-review	dcaf97afb7f83cd66c14034d26d9d5d68ad76e5c
claude/ops1-review-a	b1b148e69ec063c9242b49f1c1334dd7c1e44eac
claude/ops1b-review	c2d242b22428700eaea61c77d8ef8d0cb8f8818d
claude/owner-authorization-package	bbaf9db93f80e7fa5f4db696e5c911c1fe199772
claude/owner-decisions-2026-12-16	d2006aa919d2fde971ddb031238b5134d5df4f31
claude/owner-package-r3	4b0789780b854aae60629dea33ad5ad588cea7ad
claude/owner-package-r4	7d71caea3377966fea512321ff6d60a2eb2e5c85
claude/owner-pkg-r5	0ded0479fd7f8d0330a0f49eb9c356c00aa945e6
claude/owner-unlock-register	24e5b42a0a39f7fe82d389bce87289a1ff754d11
claude/perm-prereqs	6c18689821df5b7ef52711e21703479c9b97ab79
claude/pg-fixes-1	d80e4a3dc0fd4522271f2ecb2fd15280380861e1
claude/pg-fixes-2	2a907f8e7782f33d7cd24250baf4320faab54f3d
claude/pg-fixes-3	1387a42ef738fe60a95464741b19a77e294e09c1
claude/pg-fixes-4	f98a4b6c89a639087f9d9fbca86b236480d50608
claude/phase-3.13-owner	efbcaffb3a4c0d41ebfedd66616b57b41252c5eb
claude/pkg-backup	b7f55d2289403bb22910e2c7a974291101b5ad82
claude/pkg-lic	f6cdd2716aac14685e1ed5861ffd222a3a729a22
claude/pkg-m2b	90be46c2cbd2c7ef7254be2993dd38606d5e7611
claude/pkg-purch	703d50da7c2f671f8f3e4ffd30252d674c0ae69f
claude/pkg-stock	9751a25c3cc0f6588e8be4c085c57833e9cb0de4
claude/progress-recon-2026-12-16	df2b1cef80ee2da7852f848a2ece1c6f2ec5715a
claude/q-c10-n6-guards	4c4fa4773a68dab8fe84e63611c4cd97cdec7003
claude/q-c11-warn-and-allowlist	f336b3c3f81dc882ed1ae568d2ba5653ff433730
claude/q-c15-l7-fixes	4612437b47b827d4d8508e1e146ef64122ab241d
claude/q-c16-e2e-fixes	3c987b9e4e5a774415c78013d255928532cd1506
claude/q-c17-fix	2fe3a86d153ceea3d9ddd233376cdc58c8b97817
claude/q-c17-grni-predicate	57445ed4cd14223e283c6e2d5e1995578309dd05
claude/q-c2-wiring	f75d44858eae6a7d3a6b3732d4d5caa1b786aece
claude/q-l2-intake	5207756e427ba2c855ca60f7522b5b6fbc47adac
claude/q-reconcile	459fbcba74957980b0bd6e67151b8b14d5b2e962
claude/qr7-guard	9362d3207da85286669866d5af684be96751604b
claude/qr7-guard-pgfacts	46fed9bb18b2be63dda2bb512316223a3965635d
claude/qr7-guard-review	e478e61206ae5c33c2068189ba920c02b2c15e58
claude/qr7-pgfacts-delta	0fc398c509d93ec2fcdfe4b88e4f63bcdddde5f9
claude/qr7-pgfacts-review	b63d34ea793fafeb7125a4608f516196bb858d01
claude/r5-equivalence-review	84f086115df53f49118efbeb1699e39fc2af7043
claude/r6-delta-review	baf24aad28c6126d72113c1a12ec5cacd8de496f
claude/r7-delta-review	c66419318fe45b0569177199fc61caf0c8c581f1
claude/r8-package	73e5ac374b44ef88a2a84bc320cc1e126cc6d751
claude/recon-close	d267044321bbcd81772902b99cb87092baa6503c
claude/recover-cloud-ops-1	d522b8d54de8c5630fad75868e3d4be27090a253
claude/resolve-code-review	2914f64b96d1ba750e87fe65fcead75013e67a9b
claude/resolve-two-codes-review	d9537383c4daf481fa39301e6fb1e86651e55044
claude/resv-backend	6ece4a54c4a5078e14d3308940fdc55f07e31a8a
claude/resv-backend2	0f7c3388d5abdee337a4d5ee22771334634ce5b5
claude/resv-qr7-review	eb94bf32a57648d89b6aba4f0d46f836b9bb60e9
claude/resv-qr7-review2	4679608ab3fd15b474c10be00c7d8f1d4c9b705c
claude/resv-qr7-review3	60b5ccc2387b104eec53247531606fe7dfad05ee
claude/resv-qr7-review4	977962636b3c1ba1a232ec96244f77ada4fe7be6
claude/resv-qr7-review5	2802750593119f858ec9aa2b61dcf78e1df299f9
claude/resv-resolution-service	5bbe9b3b32a0fbe2e2382e55524afd64d971092c
claude/resv-resolution-sqlstore	36957648b1f5d4b7eb7898bc6aa35f062ad63aa8
claude/retention-0086-design	a7ddbb36613a66d4d6e53acaaadcc8829326b7dc
claude/retention-0086-review	3643aaa48f493d9d20099c49c8cd2787b8f698a5
claude/roadmap-generator-request	e812c2481eb444634dd11d1c2e8a596509701be5
claude/sec-005	9b02b0a5c4ff584aa314e7da97e6d6cb127977b1
claude/sp-1-3-shared	01c6190244e34d8a2c7d1fe8736241e1abe539fe
claude/sql-drafts2	589242b5094d9a25c5a97ea82b3d617001db1712
claude/stage-persistence-delta-review	2b367b0af2c14819becb92e79332054751a4a48c
claude/stage-persistence-design	31221917599e159f8b623b9f92e6c0ab4fe7b89a
claude/stage-persistence-review	b4e56a2ba5a57e4435d57c3dd46158cc7cfa44aa
claude/supplement-reconcile	3f150c3f2b7ae10984f475c6639aad86f7b7b434
claude/tail-delta-review	9d1d5fe44ab166fe414db27c2cdda198e65ab9b5
claude/tail-review	e5e1c74b923115968257a6112c93480dece041a3
claude/tail1-review	2e0a0034606db0e0f81e9730a02eb7f8c3563281
claude/tracked-return-expiry	d028e798029ee95f1384ae5a8b99b40aa0db2621
claude/ui-001	5e3955c4c5458bef17252d0b589508fc5ffd5595
claude/ui-datatable-rowfocus	a21e5d077f9e1a3cc418f3796de081804f5f023a
claude/v3-shared-wiring	e432a5880c8002a8d5889ccfdc2fe9b060e58032
claude/v3-sp-audit	569e8d0b198d7ab7f535b372902fb7bbffc570af
docs/lw-batch1-master	c0f0b6facb042c3aa3a07bd2d130217794754334
local/q-l34-c1-shell	c1b462cb3d107380878c04ab7f38bb0f3edd0423
local/q-l36-ready-packages	17f301686eb27d0c2581c90be54cf3633c260672
validation/tail-chq-run	1440156067e3f42c1d76a2605b1ca2094d30157a
validation/tail-chq-run2	25c5147bc7a86050f282ed3cef550622e74d1417
validation/tail-chq-run3	02ca2b39d979110af292089f6bb237289d05c55a
validation/tail-chq-run4	5ba9ff1e89f58460e60c84f3a0bcce4c60aa9a7a
validation/tail-chq-run5	5c25d0bf0b4b4b8658de69daf5891ebe3bf55c8e
validation/tail-chq-run6	2110aa829a1f0b7afdf7c2c054d57042b38b91f3
