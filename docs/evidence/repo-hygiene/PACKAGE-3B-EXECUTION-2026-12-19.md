# Package 3b execution record (Agent 2, 2026-12-19)

Authorization: the exact 184 Branch/Commit pairs of Package 3b (script modelled on the 2026-12-18 run; D-678 safeguards). Backup: residual bundle `<backups>/hasm-residual-20261217T2213Z.bundle` sha256 5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c (sha256 and `git bundle verify` re-run before this run: OK; restore of sample ref refs/hygbundle/claude/c11-review into an empty repository: OK, head ec7b8f19d). Other bundles re-verified: full acc09fd4..., integration fc5f6c9c..., hyg5 281bb554... Each deletion: expected-head lease (`git push --force-with-lease=refs/heads/B:SHA origin :refs/heads/B`, one push per branch), live head, open-PR, worktree, ancestry-or-bundle and 48h quiet checks immediately before. Extra guards in this run: never-delete list (chatgpt/*, codex/*, launch/*, local/review-*, named active branches) and register-mention report.

## Run 1 (2026-12-18): 53 deleted (log kept in the Local session scratch area)

## Run 2 (2026-12-19): 128 deleted

| Branch | Deleted head | Bundle | Bundle sha256 (first 12) |
|---|---|---|---|
| `claude/a7m1-review` | 751eddfd058e9e07b1fe033dcba59166b502ac49 | residual | 594897416725 |
| `claude/c11-delta-review` | c90fe58f76a958e1f3f5857da7429776bd845e28 | residual | 594897416725 |
| `claude/c11-review` | ec7b8f19d6d7c38e96d87d86447d2cb3270d5f69 | residual | 594897416725 |
| `claude/c16-confirm-review` | f6d0e5dd6d7dfcc8527045b791477930f2ad03d2 | residual | 594897416725 |
| `claude/c16-delta-review` | 40a2b36c57ac7bbd5434f82963eb4b2d52aa6bdb | residual | 594897416725 |
| `claude/c16-review` | c3018efad01a10a0be0447d6f46e286e3b35c1f5 | residual | 594897416725 |
| `claude/c17-confirm-review` | 1fdfb9c1c9c635e36f4816a9b1cb01916a19b37e | residual | 594897416725 |
| `claude/c17-delta-review` | d8827ec7b7cb4c291069d02ceceee75e8863f83b | residual | 594897416725 |
| `claude/c17-review` | d7988e1c02457195d1ed39253352917ebb68e2ab | residual | 594897416725 |
| `claude/c19-delta-review` | 9cbabcaf1ab859c2ee44945706120dc28f1e22ab | residual | 594897416725 |
| `claude/c19-review` | c979e410b883168d548946be2f042e4cc3fb7ad8 | residual | 594897416725 |
| `claude/c20-delta-review` | a02f21d6d67d7c3fa5cfee6452181de1b9ad8671 | residual | 594897416725 |
| `claude/c20-review` | 629a185cdfba50e7050718811fd2ed8d17a604d2 | residual | 594897416725 |
| `claude/c24-delta-review` | c1d126e7222dd1df80baab752f0d6787d1091842 | residual | 594897416725 |
| `claude/c24-review` | 8affd393deac734f26b3389df741ac4463cb54c5 | residual | 594897416725 |
| `claude/c27-confirm-review` | 60f332395cdeecd58661b336442b997435553801 | residual | 594897416725 |
| `claude/c27-delta-review` | 4d86aadabf7e5c3e8ce487d6771873c48673853d | residual | 594897416725 |
| `claude/c27-review` | 26235664fc720e5255be83b2a56b10225951fcb6 | residual | 594897416725 |
| `claude/c31-delta-review` | 3aef10e25916d13aa69183f540912d71614f6eb8 | residual | 594897416725 |
| `claude/c31-review` | 57c9779bd015ef82ccd4bfbb402a612593d10533 | residual | 594897416725 |
| `claude/c34-delta-review` | 09752741bb3eb51b055bb350bb671150e866c589 | residual | 594897416725 |
| `claude/c34-delta-review-2` | a9d510f585f033922885f15aeb5199ec79cc4af1 | residual | 594897416725 |
| `claude/c34-review` | 950d491635ca83a89984aa0fb65ec0eccdd001c0 | residual | 594897416725 |
| `claude/c34-review-2` | 305d41a81917acad55d98673a6d26e60cb9904c2 | residual | 594897416725 |
| `claude/c35-confirm-review` | 72b87079ca7674a13def79844215e78735557ebf | residual | 594897416725 |
| `claude/c35-delta-review` | 5ae1c7f38fc27f9ff77b8440a900ac239f555a97 | residual | 594897416725 |
| `claude/c35-rev4-review` | c086e82a51d372acffc7e4f60bc7f5e21e73ed3c | residual | 594897416725 |
| `claude/c35-review` | e65aa64c800d7816c864ace469395c20634197e8 | residual | 594897416725 |
| `claude/c5-delta-review` | b21a7f9e44bbf58f52a258f4fc1626d3bcf0379c | residual | 594897416725 |
| `claude/c5-review` | 388a000b492c34cf39598662fdf0296b21713f2b | residual | 594897416725 |
| `claude/c6-delta-review` | 997200648439ccc385aed2f0a93121630bad8265 | residual | 594897416725 |
| `claude/c6-review` | 97267bfa22f5716a65329a55d6bafd1386e89658 | residual | 594897416725 |
| `claude/c7-confirm-review` | fce8cdff61b9743fc25a6f458ef6bcd2166a3dd5 | residual | 594897416725 |
| `claude/c7-delta-review` | 872ad4f664203761fec955d536a6162b63cdeeb3 | residual | 594897416725 |
| `claude/c7-review` | 6dfcb1cd1623d952a3c50689fd6e525ca5e29727 | residual | 594897416725 |
| `claude/c8-confirm-review` | 32129fc3d4464f4673b0a4fe8de6bd68f4b7efea | residual | 594897416725 |
| `claude/c8-delta-review` | 674d155364fac88e6efeed30001620d09ce87592 | residual | 594897416725 |
| `claude/c8-review` | 7c9ddc0441caed21d5b708dc1c707e27f170647a | residual | 594897416725 |
| `claude/c9a-delta-review` | 73d73dbb3e373ad9703ea8888149fe5c1bbf972e | residual | 594897416725 |
| `claude/c9a-review` | 6a9a4d54f8db6de5a444f1664ab31915563c65a9 | residual | 594897416725 |
| `claude/c9bc-delta-review` | 29dc59350871ddca8f270643ef420d1672658de9 | residual | 594897416725 |
| `claude/c9bc-review` | ca4c0e6a976feb855f5e66b23f9bf153b60e4ba6 | residual | 594897416725 |
| `claude/cloud-audit-2026-12-17` | ea23e42b6e78d73bbabc743fe8278c4fdcb6d380 | residual | 594897416725 |
| `claude/codex-reconciliation` | f3e0b1339e49a03f1deb741feb49a29999588f58 | residual | 594897416725 |
| `claude/design-clearance-4` | ff8c6083ab42b9a101a1f51591a171537fd56891 | residual | 594897416725 |
| `claude/design-clearance-4b` | 813992b0222fa45a4909e1e7b2f7a1ede558c1c2 | residual | 594897416725 |
| `claude/design-clearance-c11` | c2279d7d7b3c89713693301dd6d7470d847105f6 | residual | 594897416725 |
| `claude/design-clearance-c11b` | 715dd3f0c71edb83f30a449b4769893919d66f23 | residual | 594897416725 |
| `claude/design-clearance-c16` | 1cd79d34471d5f50d2d4a1e41d07fc95e5146f70 | residual | 594897416725 |
| `claude/design-clearance-c16b` | f5f3132ed5df4a710a1bb71e20c5abb2b313ccc7 | residual | 594897416725 |
| `claude/design-clearance-c16c` | 31586beb9b9cc1adace80b2df81230dd76a5a990 | residual | 594897416725 |
| `claude/design-clearance-c17` | 1ce9ba0012575d03f65c663e23ac5d4b8552cf71 | residual | 594897416725 |
| `claude/design-clearance-c17b` | a13c44acd66f1ff99feebb0088b70c58f73e806e | residual | 594897416725 |
| `claude/design-clearance-c17c` | f185557c144b928dbb4f7db6e5754abedab64959 | residual | 594897416725 |
| `claude/design-clearance-c19` | 951ace9d01b0e108a241bfeeb69703262afa8a0f | residual | 594897416725 |
| `claude/design-clearance-c19b` | f2af19fe8866362f50818791650db2133d5ecbe2 | residual | 594897416725 |
| `claude/design-clearance-c20` | 06ab7ae2583feaff2c89bfe5109d8e1e92e1ca70 | residual | 594897416725 |
| `claude/design-clearance-c20b` | 95831dbe70e0367cc558fb45530b71f7054a90a1 | residual | 594897416725 |
| `claude/design-clearance-c24` | e8e94d32b11bf566600b2b118c556a6cbc929937 | residual | 594897416725 |
| `claude/design-clearance-c24b` | 618e8cdb96202fbdc38a4fabd0bf93c90a12867a | residual | 594897416725 |
| `claude/design-clearance-c27` | b61babd210fe8bdc1cd8c82bbe2916a51c1292cd | residual | 594897416725 |
| `claude/design-clearance-c27b` | 1d35f650b7d84d9680e76e95dbe40dff054526fc | residual | 594897416725 |
| `claude/design-clearance-c27c` | 7582a13beb4993be0e81e1adf1ce5896cbfd94e0 | residual | 594897416725 |
| `claude/design-clearance-c31` | ef1edfc12256e7c6e1dfcc5811666617c0bed032 | residual | 594897416725 |
| `claude/design-clearance-c31b` | e74b87a9e6d33d9d1e00dfcab6eccea9a695728c | residual | 594897416725 |
| `claude/design-clearance-c34` | 1f217b883aa9a774cda19d4903d416a89480d9ba | residual | 594897416725 |
| `claude/design-clearance-c34b` | abb9019b224e914bea03d2398f6479b085bff075 | residual | 594897416725 |
| `claude/design-clearance-c35` | aef0b89935f03062881389bd8978adae08a6850b | residual | 594897416725 |
| `claude/design-clearance-c35b` | 51e9ecd81759be5bab3cddb9c94f107c3310e3a8 | residual | 594897416725 |
| `claude/design-clearance-c35c` | b3f0844fb125e8d571d46b998404ce116b073ee5 | residual | 594897416725 |
| `claude/design-clearance-c35d` | de53be5c5fe4a44570ecfb81209737be62ef602c | residual | 594897416725 |
| `claude/design-clearance-c5` | 382dabfd60c7be409655069b0dd4eef5e0b2ab09 | residual | 594897416725 |
| `claude/design-clearance-c5b` | 72a0fde24692cd95502255f719879cd22de22124 | residual | 594897416725 |
| `claude/design-clearance-c6` | 2a263e475aa0ef5b1f8da8363b19aa0c93bd8e59 | residual | 594897416725 |
| `claude/design-clearance-c6b` | b816aa374a4aa8ccce45cc565ccf632b5a90d5dc | residual | 594897416725 |
| `claude/design-clearance-c7` | ad521908fc113b490a143c3dbb4507c5c7f21b7a | residual | 594897416725 |
| `claude/design-clearance-c7b` | 1d24ba5b0a5084ad0f2c19011b1e01a10089ec0f | residual | 594897416725 |
| `claude/design-clearance-c7c` | 7339f0af1c410454dc41c3931870a2928d7b4583 | residual | 594897416725 |
| `claude/design-clearance-c8` | 5bc00232b99e7f594b33f7f2e53a88e80dfeac36 | residual | 594897416725 |
| `claude/design-clearance-c8b` | fdc68509dfb2791ffa749e29494e279eb3cf9f19 | residual | 594897416725 |
| `claude/design-clearance-c8c` | e127d75a7aa1a352877da1dacc227c36dd84df81 | residual | 594897416725 |
| `claude/design-clearance-c9a` | 5e2f0ddb6b85192358ef7268e3e0a2b307a5a19a | residual | 594897416725 |
| `claude/design-clearance-c9ab` | 39414199a7713c01428f2034b65ef9fb7aa8b289 | residual | 594897416725 |
| `claude/design-clearance-c9b` | 3ef9dcea1aa0a2ff77afbdd9b6f3d82d8f6f1438 | residual | 594897416725 |
| `claude/design-clearance-c9bcb` | 1fbd8f764db3da1061b85917946aabd3b7c93f3a | residual | 594897416725 |
| `claude/design-gap-analysis` | 7ae47006cd60c2f6d657423664449cdab537a6ae | residual | 594897416725 |
| `claude/fd3-review` | 2feac7729303457a468bb78d144b7c76c1568b7a | residual | 594897416725 |
| `claude/fidelity-audit-a1-a3` | b4b37b11cdf42fe07a4cbd8c6e804ac6a4009e65 | residual | 594897416725 |
| `claude/fidelity-audit-a10-a12` | acb7caa3d3983b736f857a5e57b811ee5efc45ad | residual | 594897416725 |
| `claude/fidelity-audit-a4-a6` | 6d43bd619d29d212e480da0d6482c5cc2c3dbafb | residual | 594897416725 |
| `claude/fidelity-audit-a7-a9` | e1289bcad88ae2fac9ec603db732b68ceccc39dc | residual | 594897416725 |
| `claude/hygiene-03-recovery` | 9b71da44d6c3d466c66a447fa497d36dcf818e92 | residual | 594897416725 |
| `claude/hygiene-04-recovery-b` | 9d4341c5e8b455f2aecdd699f2e6f6f88bb58021 | residual | 594897416725 |
| `claude/hygiene-05-review` | baf63ea87c8bf5e19cb67cf24d1f8d3e4fb43716 | residual | 594897416725 |
| `claude/lb-master-01b-prep` | e012d5a51838117da39eacecf662456c53db66aa | residual | 594897416725 |
| `claude/lb-master-01c-prep` | 2a47adc40eb448c669790d83ef8f895ec0e7b97e | residual | 594897416725 |
| `claude/lb-master-02-full-prep` | 84f64a8dfdb72728cff775ce3bfcd5df72ad3d8b | residual | 594897416725 |
| `claude/lb-master-05-prep-a` | af657954fa553a506a35d398a6833da88c97873a | residual | 594897416725 |
| `claude/lb-master-05-prep-b` | 2ddae896f0f471b03e318a5ddadd277d62a47caf | residual | 594897416725 |
| `claude/lbm-m1-cloud` | e51b723a5fd0bc38fe52a95d919664a9906c9fe4 | residual | 594897416725 |
| `claude/m2-authorization-package` | 8b25bb5db54daf6f177d3f1906ca7289e4b3fb2c | residual | 594897416725 |
| `claude/n6-review` | 81d9fa6b80dfa9802292e29a7cf684250b6e3dd5 | residual | 594897416725 |
| `claude/n6-review-10` | bfef69379d36542ad41748c3a83263581d6ba5f8 | residual | 594897416725 |
| `claude/n6-review-11` | 431b46a6d0c60ae60d78679cbd548fbff2506f8c | residual | 594897416725 |
| `claude/n6-review-12` | c2e4cffdf4bb936545c51ab037ee8b7f42a60c37 | residual | 594897416725 |
| `claude/n6-review-13` | 6be1f2f11e97ac6528ff7979a8e7ed031ec91f74 | residual | 594897416725 |
| `claude/n6-review-14` | 61b3a745469be1aae6e19cee19411465eddce828 | residual | 594897416725 |
| `claude/n6-review-15` | 531542df4ae5f94a3db80f5a68b1bb16967aeac7 | residual | 594897416725 |
| `claude/n6-review-2` | e68925f77125713c0515de39928c2cacd66561c7 | residual | 594897416725 |
| `claude/n6-review-3` | eafb47e30bcaaa8478ae923bad110e3223ea8328 | residual | 594897416725 |
| `claude/n6-review-4` | 7f5358933149c4f0a274a27cb992119a7b68acf1 | residual | 594897416725 |
| `claude/n6-review-5` | ae0818d16223afb7aed7e6bbefee8908587724c2 | residual | 594897416725 |
| `claude/n6-review-6` | 4a44492d025be713c66553d9bb611646f9804937 | residual | 594897416725 |
| `claude/n6-review-7` | 753dfd1ea70302e3a04ec1f951a49376a0efbfd2 | residual | 594897416725 |
| `claude/n6-review-8` | 2c529a0f03fa97ff96196ac3c055ef0822d2d85c | residual | 594897416725 |
| `claude/n6-review-9` | 8b15a86e2521f7baaa6dc760922f33d1d75ec08c | residual | 594897416725 |
| `claude/ops1-rename-review` | 4d1ab40ae332eb431524f4c85753ca7d4902f3df | residual | 594897416725 |
| `claude/q-c2-review` | fc3ab064d610fd45ef05a505a62af7c913231fc8 | residual | 594897416725 |
| `claude/q-c9-review` | 47c8700737c52eaadc2140f68cd0ce4cc9176948 | residual | 594897416725 |
| `claude/qc17-review` | e2327cee793433a1d8adece11b0e176b1761f1d5 | residual | 594897416725 |
| `claude/qh2-review-a` | 684ea8b6127fbfd92a1f2a1a4330eec27472fec3 | residual | 594897416725 |
| `claude/qh2-review-b` | ed1e04c4e9128f691b6c4f1c5e56268e955aeb29 | residual | 594897416725 |
| `claude/ql10-review` | 3a68cca74efcfbb2e90021d47a063740cd0ce685 | residual | 594897416725 |
| `claude/ql11-review` | 01c7fda7e76804087d71c8208ec837f938475499 | residual | 594897416725 |
| `claude/ql12-review` | c8ce8b64dc4cb1e28557cb08538cd75d1eb3470a | residual | 594897416725 |
| `claude/ql2-review` | e016fb94cb9e1d898937b27d6ee1db1b2d6189d2 | residual | 594897416725 |
| `claude/ql4-review` | 1421ff0fc9cc8ba58d05b24c0af1de3a91431d1f | residual | 594897416725 |
| `claude/ql8-review` | 73a25a543314de2c4fe42979ad0bb7b821aa5624 | residual | 594897416725 |

## Skipped in run 2 (not deleted)
- SKIP chatgpt/lb-master-01 (head moved or gone)
- SKIP claude/adoring-keller-0esvwk (head moved or gone)
- SKIP claude/c1-generator-check-steps (head moved or gone)
- REGREF claude/codex-reconciliation (mentioned in active register row; manual check)
- SKIP claude/design-c5-c9-recon (head moved or gone)
- SKIP claude/foundation-guards-lw13 (head moved or gone)
- SKIP claude/lb-master-02-prep (head moved or gone)
- SKIP claude/lb-next-2 (head moved or gone)
- SKIP claude/ops1c-review (head moved or gone)
- SKIP claude/protected-diffs-c3-c6 (head moved or gone)
- SKIP claude/purchasing-s2-lows (head moved or gone)
- SKIP docs/lw-m13-package (head moved or gone)
- SKIP docs/lw-m14-package (head moved or gone)
- SKIP docs/protected-diffs-batch3 (head moved or gone)
- SKIP docs/review-3.15-s6-draft (head moved or gone)
- SKIP docs/review-3.20c (head moved or gone)
- SKIP docs/review-4.6-s2-s5 (head moved or gone)
- SKIP docs/review-41emac (head moved or gone)
- SKIP docs/review-batch-e-2 (head moved or gone)
- SKIP docs/review-batch1 (head moved or gone)
- SKIP docs/review-broker-single (head moved or gone)
- SKIP docs/review-console-flood-2 (head moved or gone)
- SKIP docs/review-ct1 (head moved or gone)
- SKIP docs/review-ct2 (head moved or gone)
- SKIP docs/review-ct2-2 (head moved or gone)
- SKIP docs/review-ct4 (head moved or gone)
- SKIP docs/review-esc (head moved or gone)
- SKIP docs/review-lw-m14-package (head moved or gone)
- SKIP docs/review-lw14 (head moved or gone)
- SKIP docs/review-lwm12-ma-mb (head moved or gone)
- SKIP docs/review-pr603-mc (head moved or gone)
- SKIP docs/review-pr603-r4 (head moved or gone)
- SKIP docs/review-pr614-r3 (head moved or gone)
- SKIP docs/review-pr615-r2 (head moved or gone)
- SKIP docs/review-pr625-r2 (head moved or gone)
- SKIP docs/review-pr625-security (head moved or gone)
- SKIP docs/review-pr633-r4 (head moved or gone)
- SKIP docs/review-pr635-r2 (head moved or gone)
- SKIP docs/review-pr662-r3 (head moved or gone)
- SKIP docs/review-pr678 (head moved or gone)
- SKIP docs/review-pr689 (head moved or gone)
- SKIP docs/review-pr702 (head moved or gone)
- SKIP docs/review-pr704 (head moved or gone)
- SKIP docs/review-pr709 (head moved or gone)
- SKIP docs/review-pr713 (head moved or gone)
- SKIP docs/review-pr717 (head moved or gone)
- SKIP docs/review-pr724 (head moved or gone)
- SKIP docs/review-pr727 (head moved or gone)
- SKIP docs/review-pr732 (head moved or gone)
- SKIP docs/review-pr733 (head moved or gone)
- SKIP docs/review-pr736 (head moved or gone)
- SKIP docs/review-s7 (head moved or gone)
- SKIP docs/review-ui001 (head moved or gone)
- SKIP docs/review-win007 (head moved or gone)
- SKIP feature/lw-batch1-refresh-base (head moved or gone)
- SKIP validation/r6-run-a (head moved or gone)

Branches already absent before run 2 (deleted in run 1) are reported by the script as 'head moved or gone'; their live heads are not covered by any authorization if changed.
