# Owner retirement commands (Q-H3; prepared by Local agent D; NOTHING has been run by an agent)

Scope: exactly the owner-authorized groups A1-A4, C1, E08, B1, B2, E03, A5-A7 (decision of 2026-12-17, list at integration `45fff566fa6c`). Only rows with verdict PASS in `DRYRUN-<group>.tsv` appear below; the three SKIP rows (`docs/lw-batch1-master`, `validation/r7-run-b`, `launch/lb-master-01`: each is checked out detached in a worktree on the owner machine) are NOT in any block. The owner runs these commands in their own environment with their own credentials. No agent deleted, dry-ran a deletion or force-updated anything.

**Lease semantics (one line):** `git push --force-with-lease=refs/heads/B:SHA origin :refs/heads/B` deletes B only if the remote ref is exactly SHA at that moment; if B moved the push is refused, nothing is updated or rewritten, and each branch is a separate push (not `--atomic`).

## 1. Backups (owner-accessible; created and verified on 2026-12-17, paths are placeholders)
| File | Content | sha256 |
|---|---|---|
| `<backups>/hasm-full-20261217T1327Z.bundle` | every ref of a fresh mirror (1,134 branches, 1,946 refs), `git bundle verify` OK; recovery clone has the identical 1,134 heads, `fsck --connectivity-only` clean | acc09fd41e15cd006561c94209dea7e5ded50f70828fe2b8be6b737f6e974c42 |
| `<backups>/hasm-integration-20261217T1327Z.bundle` | `feature/batch-1-2-cloud` (ad5feaf051d0b437abc05bcc60139da1170c38da) and `main` (e1da178973991a8bea7467e3de24829a9cf6ba94), self-contained; recovery clone fsck clean; all 57 B1/B2/E03 heads are ancestors of the bundled integration head (checked in the recovered repository) | fc92eef35b04c16e351c50f9d6b9fe64cd5f5a71f323b28152f137de06df951b |
| `<downloads>/hyg5-unreachable-heads.bundle` | 183 heads under `refs/remotes/origin/<branch>`, verified | 281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f |

## 2. How to run (read this first)
Save the preflight block below and the group block(s) you want into ONE file, for example `retire.sh`, and run it with `bash retire.sh` (do not paste into an interactive shell and do not `source` it: the preflight uses `exit`, which would close your shell). Run it first with `DRY=1` (default: every `git push` gets `--dry-run`), then with `DRY=0`.
Limits stated plainly: the worktree check sees ONLY the worktrees of the clone in which the script runs (other clones and other worktrees on the machine are NOT detected; the three known detached-worktree rows were removed from the lists after the dry run, and the owner should not run this in a clone that has any listed branch checked out); the open-PR check covers the repository `salem2020s/hasm` through the public API (unauthenticated limit 60 requests per hour; a rate-limit or any non-200 answer STOPS the script).

## 3. Preflight (stops on any failure)
```bash
set -u
BK="<backups>"; DL="<downloads>"                                # placeholders: the owner's folders
FULL=$BK/hasm-full-20261217T1327Z.bundle; INTB=$BK/hasm-integration-20261217T1327Z.bundle; HYG5=$DL/hyg5-unreachable-heads.bundle
chk() { [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$2" ] && git bundle verify "$1" >/dev/null 2>&1 && echo "OK $1" || { echo "BUNDLE NOT VERIFIED: $1"; exit 1; }; }
chk "$FULL" acc09fd41e15cd006561c94209dea7e5ded50f70828fe2b8be6b737f6e974c42
chk "$INTB" fc92eef35b04c16e351c50f9d6b9fe64cd5f5a71f323b28152f137de06df951b
chk "$HYG5" 281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f
git fetch origin '+refs/heads/*:refs/remotes/origin/*' || { echo "git fetch FAILED"; exit 1; }   # needed for the ancestry checks
# --- open pull requests: head AND base refs of ALL open PRs; any API or parsing problem stops the script
API="${API:-https://api.github.com}"
TMP=$(mktemp -d)
refs_of() { grep -oE '"ref": *"[^"]+"' | sed -E 's/^"ref": *"(.*)"$/\1/'; }
FIXTURE='[{"number": 1, "head": {"label": "x:fixture/head", "ref": "fixture/head"}, "base": {"label": "x:main", "ref": "fixture/base"}, "merge_commit_sha": null}]'
[ "$(printf '%s' "$FIXTURE" | refs_of | sort | tr '\n' ' ')" = "fixture/base fixture/head " ] || { echo "SELF-TEST of the PR parser FAILED"; exit 1; }
OPENREFS=""; page=1; total=0
while :; do
  code=$(curl -sS -o "$TMP/p.json" -w '%{http_code}' -H 'Accept: application/vnd.github+json' "$API/repos/salem2020s/hasm/pulls?state=open&per_page=100&page=$page") || { echo "curl FAILED"; exit 1; }
  [ "$code" = 200 ] || { echo "GitHub API answered HTTP $code: STOP"; exit 1; }
  body=$(tr -d ' \t\r\n' < "$TMP/p.json")
  case "$body" in '[]') break ;; '['*']') ;; *) echo "response is not a JSON array: STOP"; exit 1 ;; esac
  n_refs=$(refs_of < "$TMP/p.json" | wc -l); n_pr=$(grep -o '"merge_commit_sha"' "$TMP/p.json" | wc -l)
  [ "$n_pr" -gt 0 ] && [ "$n_refs" -eq $((2 * n_pr)) ] || { echo "PR parse mismatch (refs=$n_refs prs=$n_pr): STOP"; exit 1; }
  OPENREFS="$OPENREFS
$(refs_of < "$TMP/p.json")"; total=$((total + n_pr)); page=$((page + 1))
  [ "$page" -le 50 ] || { echo "more than 50 pages: STOP"; exit 1; }
done
OPENREFS=$(printf '%s\n' "$OPENREFS" | sed '/^$/d' | sort -u)
echo "open PRs: $total (head and base refs: $(printf '%s\n' "$OPENREFS" | sed '/^$/d' | wc -l))"
DRY="${DRY:-1}"                                                  # 1 = git push --dry-run only; DRY=0 for the real run
retire() {   # retire <branch> <expected-head> <main|int|hyg5>
  b=$1; sha=$2; mode=$3
  [ "$(git ls-remote origin refs/heads/$b | cut -f1)" = "$sha" ] || { echo "SKIP $b (head moved or gone)"; return; }
  printf '%s\n' "$OPENREFS" | grep -qxF "$b" && { echo "SKIP $b (open PR uses it)"; return; }
  git worktree list --porcelain | grep -qE "^(branch refs/heads/$b|HEAD $sha)\$" && { echo "SKIP $b (checked out or detached at this head in THIS clone)"; return; }
  case $mode in
    main) git merge-base --is-ancestor "$sha" origin/main || { echo "SKIP $b (not in main)"; return; } ;;
    int)  git merge-base --is-ancestor "$sha" origin/feature/batch-1-2-cloud || { echo "SKIP $b (not in integration)"; return; } ;;
    hyg5) git bundle list-heads "$HYG5" | grep -qxF "$sha refs/remotes/origin/$b" || { echo "SKIP $b (not in HYG5 bundle)"; return; } ;;
  esac
  if [ "$DRY" = 1 ]; then git push --dry-run --force-with-lease=refs/heads/$b:$sha origin :refs/heads/$b; else git push --force-with-lease=refs/heads/$b:$sha origin :refs/heads/$b; fi
}
```
Every branch stays recoverable from the full bundle if anything unexpected happens (`git fetch <bundle> 'refs/heads/B:refs/heads/B'`, then push it back).

Modes: `main` = ancestor of `origin/main` (permanent); `int` = ancestor of the integration branch, also preserved by the integration bundle independently of the remote branch; `hyg5` = exact head listed by the verified HYG5 bundle (REFPFX `refs/remotes/origin/`).

## Group A1 (46 of 46 rows PASS; mode main)
```bash
retire batch/10-local e83da02e11e785244afc2ab45286296126806672 main
retire batch/8-9-integrated 865a7f4d5bf27e404287d19dc53b9df6436c5b84 main
retire batch/8-local 8c8d023eb9d75c677ea276350b6fbb7756cce35f main
retire batch/9-local 9cca62a183be592aeb58530f2315550073a0e92d main
retire claude/312-q3b-legacy-unscanned 0b04ea0afb8cc98f2228907a93363fe8f9ff3a3f main
retire claude/324-aggregation-endpoint b8fac17388e65a6b32a09ac3d1b61347384b335b main
retire claude/324-refresh e46272c6de5cd6874b1473c4c31e3a3cec53481d main
retire claude/bold-mayer-0mkioe 1e0b30b0e48dc40fe660cb0c86e78c316e0379a2 main
retire claude/cloud-pg-lows 780fa690f9d52d82ef03ceb2ccc8ac3b30d9d18d main
retire claude/console-terminal-flood 19b5f41ab9ee30d61e5ba8b99104a5275482bdf4 main
retire claude/ct1-update-apply-db da70c082cd1bb17acf7975ee5faffa3ef1585b77 main
retire claude/ct2-access-policy c5aa9c5c66c886a66501585253d1b43dba3dbf69 main
retire claude/local-sdk-followups bbfe16ab2387119165b219a67132677e73f7c046 main
retire claude/local-sdk-lows2 c02416e9edf228640bf2c71929281b6e5376aecc main
retire claude/local-sdk-p0-fixes-2 82967a45dad7be68f24a8fbc1be4cb34df608e98 main
retire claude/local-worker-sdk-console b5c4e79094741403b0c547ed452bdeb9f27162dc main
retire claude/ls-fix-encoding 44f77c875e1da0f97c193ad54d3a1197ce3fafb8 main
retire claude/ls-fix-lifecycle 1eeff88b4aeaae366f81027c185546c4a85e96ca main
retire claude/ls-fix-powershell a631cc9e01deb43243d16bbac380136b8c52ed5d main
retire claude/ls-fix-wsl 0fb0bed8840fb2383991b0a0495c4f2a9bdbc0aa main
retire claude/lw-console-noprogress 6d2ff5c832d3240572a49c3cef458662474a5ac7 main
retire claude/lw-m2-integration 7f0ead5394e2c3b8d478ba3b22c8ec8419e97c3c main
retire claude/lw-m3-integration 56618044bf4d9e299a7cfd0c0cd13aef61b33d73 main
retire claude/migrations-0072-0075-integration bc7a219d760d09a519890dcbcb269b475709bccd main
retire claude/quirky-thompson-ft4dp5 2e7fc1ba327e078b98f4a26dd51971b1295fe903 main
retire claude/quirky-thompson-xt0dhn d9f526aea28f3d7a97a6e835c05e21fd6022a2e7 main
retire claude/ui-wave2-a4 141e0d42eee407fba64b3fc9a37534e36db77c88 main
retire claude/ui-wave2-a5 199b66cfce2dffe02f89cffe6b3ce262116908de main
retire claude/ui-wave2-l3 66f11531e411ccc978debf5bdc4d849f1bdf11f6 main
retire claude/v24-nc-t12-flake a3b25868099e2d62ba3b6b63e9450a5920c05bed main
retire claude/wire-4-1-s5a-notices 098ac5d29e92383a3b73e7d625455505724967d1 main
retire claude/wire-expiry-correction 7681af93fb5cf2b9d8efeec4c138b146920d04de main
retire docs/3.8e-readiness fba08c5e72889b31e3324e8b006310f141aa6cbe main
retire docs/4-1-s5-owner-request cc0cf943cde7db3ed50c2d879bb8cdfa819f1ef5 main
retire docs/accounting-m2b d67b8781a80b2fe6cca5d399105ca10ef8546e7d main
retire docs/batch0-decisions 3bb05f80fc9fdda19a80d704d7e3961beb4f9ec2 main
retire docs/batch0-design1 36738c8b3cf0f5d9d5d27fce6b40fda64469057c main
retire docs/batch0-designfix 32ea013c5d047aa04dec30c99755d5f509b5fc81 main
retire docs/batch0-docsA e5dde96625e300c4a3fcd47a31d3d8d1b7795658 main
retire docs/batch0-docsB 361e57222509856f27035ca04a4d9b337f48e6af main
retire docs/batch0-fix 41b7555d482f8dc4c125ef0e5cac922e73536c80 main
retire docs/batch0-localfix 35658592e0ebe461254215d666e1a43cf0af44ca main
retire docs/batch0-localpkg 3e4fe63588e20cdeb834b96f4afbff4954414a2f main
retire docs/batch0-patternfix d233b26c31041f5ad8d3b99cc2c290385e5d3ede main
retire docs/batch0-patterns bc3fe2484c6a4dc5c049f9fa84f40f631a497c13 main
retire docs/batch0-recon1 23206426819c835d6eebad55ea907c373bc0af00 main
```

## Group A2 (46 of 46 rows PASS; mode main)
```bash
retire docs/batch0-recon2 72e9bc8c8a5bc74d8363b6d4c4b7473b6d836ff6 main
retire docs/batch0-recon3 a5a2b2aff2f86c11ba971994f2be175294c473d9 main
retire docs/batch0-review13 22c7688b7cb5266ad057483224a5e64779611e38 main
retire docs/batch0-review2 26232cd83aec9ea1f145ca77b2da916e09b5ffdc main
retire docs/batch0-reviewdesign 4ef8bc172c8f70b7aebd3a525e8ec201e69b6999 main
retire docs/batch0-reviewlocal f66dce4a3810298294b2686e81e01d3a3fe319e2 main
retire docs/batch0-reviewpatterns 6605d1744f691742a84afd4990fe64eff2b1fc5c main
retire docs/checkpoint-policy 47a6327273ccf206247c9a859e64a8090f8fdf03 main
retire docs/ci-gate-audit-2026-12-04 c67492a825065ac69035dae96fb37e9a9097d945 main
retire docs/cloud-next-tasks d01d80d8cda3ed00195fd547ee059e2257ba44db main
retire docs/d5-identity-investigation e4c3bb16828643e49170a44e937ba41e4c77996a main
retire docs/d5-webssetup-investigation 1c4ad6c7910942c229822b81ab15e7a27767ce64 main
retire docs/esc-design c08c88cb24982f9e11104d01cc017185e9867239 main
retire docs/handover-2026-12-08-final 373681ab08a38ff89966576af66c93187bdd2ac9 main
retire docs/licensing-arch-2 fd8577f3f683dda564b8767770bb8ea43039d286 main
retire docs/licensing-architecture 11a5479f17fec6ffd3b22ea99cc57a62119dd7b4 main
retire docs/local-first-policy a02b8a30258bc008d105455c86aa7783d7db14ed main
retire docs/ls-broker-push-design 3e1c9f440876686b5c5e01b593a71418731e16ae main
retire docs/ls-windows-evidence 621a551c5b73ed90cc397d32c99ba14fec6cd642 main
retire docs/migration-authorization-index ca7722a6002c9fc1f1cdffa246934e40a1fd730f main
retire docs/notification-center e7710799d2b59f603ed18cd6f90cb4855eaa6d70 main
retire docs/owner-decision-package-2026-12-14 adc326b9272cf0149dd8c67291a7a1b75bc1134c main
retire docs/owner-decisions-2026-12-11 c4c7528f1042da0b440c348f784053a5b34c206f main
retire docs/owner-directive-2026-12-13 a3fbdb6f14966f6788a2009bb3390aebad171025 main
retire docs/owner-evidence-pg-runner 253766ec5c9e7808bfab2d8519a02feaa72ed6f8 main
retire docs/owner-package-2026-12-12 36e574d7c508679c13c8738fabd215a873ec8391 main
retire docs/owner-package-2026-12-13 c21f4bb1f39f858acbac85438bad6f7683ff7bc3 main
retire docs/owner-package-delegation 70ddbe8ebd6954cb2adba8491a52a7d1d7e6479b main
retire docs/phase-3-8c-slice1-plan d353c2bcb6a0336e606f9a8fe48a2c780c118fd6 main
retire docs/phase-3.18-plan bed0f36b5b68b2576f1cfcb3afed5e1517feb101 main
retire docs/plans-4x 8407d354aaa4f973bd179e591b98694657f72870 main
retire docs/pre-assignment-audit 402c48d1c6b354182ab12e62342e0c17daf44e8d main
retire docs/progress-audit-2026-12-14 d973d686f23f8cfdd2bed260b2ffc764b035670c main
retire docs/progress-audit-2026-12-14-v2 fd7410b0132880740ccc76ee8f6115718f44c0a4 main
retire docs/progress-history-batch5-6 c1e76aa26618d8dbbc5624da95dfb4d9acb4b37d main
retire docs/r3-questions 29bab85fdeaecbcb1e5b55058c732505e7c25c0c main
retire docs/register-sync-2026-12-13 1249dcdcfd3772e2c5afdcaf864d8e3c16091518 main
retire docs/register-sync-3 a8fb59686333600ac3b814c974fe9a81022c58b0 main
retire docs/review-batch5 323ff61e7b5d5678b608b13f13682612b3242b56 main
retire docs/review-batch6 a8bf0b851dcaf467eb27debd26068b7338d363fb main
retire docs/review-batch6-2 1182954e3f362b78ce7830ac7667df1fb3d1baeb main
retire docs/review-batch7 85669b185d2ec5627a6d011d20a4c7319ff054fc main
retire docs/review-binary-policy-3 6d98fd26b10bed755f24f0ee2cc4ca94a7bad1d7 main
retire docs/review-policy-abm dc3d977bdb16fcb458210a86185f19a999e0baee main
retire docs/review-pr614 eb94e36359b5a213f7af940adc7bd41e5f717da2 main
retire docs/review-pr615 a99e03a6db176ae915123ff59390fc6036c658e5 main
```

## Group A3 (46 of 46 rows PASS; mode main)
```bash
retire docs/review-pr617 fc93664ab94bffa25156f0eac6b1c330b07052fe main
retire docs/review-pr618 c769ae1cfe2f18adc19adb4f9d49f09cfdcd6b7c main
retire docs/review-pr619 a14fae466cd3a6f0e72106d8cf81aab19ebc488d main
retire docs/review-pr620 99aa70c651812f580d67ab7651fe90877ca4aa0f main
retire docs/review-pr621 e6b2294f8219f07746e72653aec73cbc11917076 main
retire docs/review-pr623 fe5c57e664bc74c88c08b004125418a86a49d4a7 main
retire docs/review-pr624 5263e82595a4d31cc140718f4c281788b856a2bb main
retire docs/review-pr626 9c2b0f66787ee23a958d2e3bd26f867aea007847 main
retire docs/review-pr627 c32031f4a1285a81ff333f0b18e828990983c190 main
retire docs/review-pr632 9bfdc33d02246ee20e63bfb8fb23065d9e5f1743 main
retire docs/review-pr633 0d1a8172f229668fd7b4d89f0fd6f23cd77bddf0 main
retire docs/review-pr635 4c0ce17d543efe03b18d9d82eb033c46176178d4 main
retire docs/review-pr636 e568f300b7db3b13e71e6007b90a938b1c709ab7 main
retire docs/review-pr637 7e9116b047feed7a973dd9876785f82e6b0fb4df main
retire docs/review-pr638 c0f57b3da0cef579c4ee2d186418b128b2368cfe main
retire docs/review-pr641 09f0cb50eed535943735a09335084782cc68cf21 main
retire docs/review-pr642 fcdf9d3d3c9c65208bd5c2b56eeed17d847555d6 main
retire docs/review-pr643 308b91a1d579fd82c120e5bd6ad96bb7a21a8055 main
retire docs/review-pr645 5bde7bb1c2ced51872af7dad4db1e13965eb73c0 main
retire docs/review-pr646 726d8781bd257aa945adb642c8875724bb8622e5 main
retire docs/review-pr647 81d5ab3a2c654735088af37b876fa4a7c00d70ca main
retire docs/review-pr648 e5caea67ca01bd25bce8d7e1a8ef2e08d2cb7b09 main
retire docs/review-pr649 f9cb9f1edf74bd74e019dc2f66c42aebacb7cf1b main
retire docs/review-pr650 f608c35f5db310dca1859724268dd25c54517d31 main
retire docs/review-pr651 279a22a907846e6ed631073a2d1f0d02ac6379a2 main
retire docs/review-pr652 33681fee25ecd2d0fbdadea3c88e29ac26427773 main
retire docs/review-pr653 5c5b8ef6c12dcf38b710cff3e16b553897acf909 main
retire docs/review-pr654 1bd1a5e6f686ffc0092c7aba7ce5402c521bf46e main
retire docs/review-pr655 5105a9e281f46ac988fcac60a8ca723a63d43f3a main
retire docs/review-pr656 8862f6fdf759ff6d1432e18b46525bb6af85cda6 main
retire docs/review-pr657 3b6f081d8eb4f1c520d8eca4acc45449272cef00 main
retire docs/review-pr658 82bfe24a68ce5ea19760edb2839abd8d58bc45e7 main
retire docs/review-pr659 7d4f56b6547a969c8196b0fc742167f26f2004db main
retire docs/review-pr660 7aa06aeb4ead71e40bf14589f640c1857cc29fd0 main
retire docs/review-pr661 72f31341b4e25390e9c3a93fefe92c18c4d190b8 main
retire docs/review-pr662a 3315d0b06aa5c8e86ca166169a183392c93a6d58 main
retire docs/review-pr662s a05c788ef53e715a80d133eb5deb6bddca5146af main
retire docs/review-pr663 b7e56daac5f7ec17803f58fa7449a8d55283721e main
retire docs/review-pr664 d0075465b50e2b306655dfa3583ebb3ea86050f5 main
retire docs/review-pr665 9a85879d7fabd50f1bf77cfb34a1661aed9aebde main
retire docs/review-pr666 a223e375e0961dc236e33026582fd7893a7c6648 main
retire docs/review-pr667 602727efb371432b09f75c777d2eec467a8b5caa main
retire docs/review-pr668 c9c74e929c8d6f048112514fadbe25894bd1a18e main
retire docs/review-pr669 45ec5ce47d4e424c4e291afd64c0a2a4bacc25b9 main
retire docs/review-pr670 9eef57c03eac95a91c41d49edc6df14715cdf9ea main
retire docs/review-pr671 fa96b2d36ec475b001aeaacd023deb4b6ecb7b80 main
```

## Group A4 (45 of 45 rows PASS; mode main)
```bash
retire docs/review-pr673 8d626674f155f2cd8837cd7a76f9917a93f47747 main
retire docs/review-pr674 a8da143c9150aecd4deeca3173c56b69d4a6b849 main
retire docs/review-pr675 3403faaa5afdfa578c166214486d0241124df181 main
retire docs/review-pr676 14853a3b2cfc25fbf7c6556b790eac3d7397d459 main
retire docs/review-pr677 e4e77dc78ae5fa96f368aa27d1b6690b2ba2a8b8 main
retire docs/review-pr822 ea2e1719fbb009be9ad2e76c81087ab499f97ecf main
retire docs/review-pr822b dd59fcbc8119de8a15bcb91f14196dd1740aecd4 main
retire docs/review-progress-report-2026-12-11 a4c6ee8d23085f293de8aa625ef1e632246973cc main
retire docs/review-ui-consolidated e084d84de336abaec6ef6c69ff7875321f0428e1 main
retire docs/roadmap-reconciliation-2026-12-13 e03871b98cfc85ba0b6a5d5ad5fbfaa62eef1233 main
retire docs/security-audit-52 b9f948e20508df2ae1973a16323e1dcc42587435 main
retire docs/strategy-batch0-questions e4245bca8369e3466a9327ef556e6a650954bb56 main
retire docs/strategy-batches e894ebe814bb2d21234a5b8794303a14c12ba02c main
retire docs/strategy-final e056e9bea8da39de1a95d1ef5ffecc11ddc53f1f main
retire docs/ui-modernization-batch 0fa9dd1c3352791a37449f6d411563e5297178ec main
retire feature/3.13-s4d8-r2 1220cb574f1536c4c7a7f25075a1aa00f1d61dfc main
retire feature/3.15-s6-matcher-parity-local af2453f31eadcf92adbb2f93b142a7c402cbd1f4 main
retire feature/3.15-s6-register-draft 38d7697ba8471c81a857b7ca0a224b806379bbbd main
retire feature/3.15-s7-local 4d4582b173acab74851e5c07fa7524c8ef07a602 main
retire feature/3.15-s7-owner-dec 4d4582b173acab74851e5c07fa7524c8ef07a602 main
retire feature/3.17-3.19-read-local 8418ec08c3c56594a97a33f5d3854ee605e9f20e main
retire feature/3.20c-local 11588dbf6d6f07487813310dd813c867b6b32548 main
retire feature/3.27-m2-local fcee7ce4f22faa7ac84025ee4fae5838fe099166 main
retire feature/4.1-emergency-mac aa7c1d6115fa1ce4263109f724bac1c8147cac4c main
retire feature/4.1-s5-read-local 39296fbc63a85a06311635c6e04aedd682c99e15 main
retire feature/4.1-s8-local b896be5b3f1f0f08dc4ae3bc8acc67d5c48fb46b main
retire feature/4.2-integrated 211af1c3de055291ec6f64d41d18cfd3dd85d4cd main
retire feature/4.2-l2-local 44c69a02c77f64743caf6a1d469e72e7b1ae4e17 main
retire feature/4.2-l3a-local 87b9066ecf3e33b59397dc3b253da9756f80c4cc main
retire feature/4.2-l4bc-local dddcbb53b982302ee29c15476e2c70fcfaf7f45e main
retire feature/4.3-4.8-eligible-local 1c459217b39fc8c5e51355d2f5e01d986b75924c main
retire feature/4.6-s2-s5-local 1e71f66b06f354fbb06198c3ec86456713af981c main
retire feature/5.2-h1-approve-show-local 586727ecdd661ddd45af3ca11a2d403b3176221e main
retire feature/b3-inventory-completion f02a5367952717e66cfaf50e80a2f04dec2c96d8 main
retire feature/b6-cash-recurring-ib 838d3abb0897c0c2fbd9d516545b58e2d97ce0e1 main
retire feature/b7-reporting 116c1a5cf760bcb45df7ecd296bc112ec38b38a2 main
retire feature/b9-platform 80bbefcf2943d80b9d740a2243b72eefe9258095 main
retire feature/cors-expose-etag-local e89c9b159910ca1afb35914758d03f65aef22b8e main
retire feature/fx-rate-validation 323af9202e1a69ffd81c229a7d4f10976f5d8d58 main
retire feature/local-ci-e2e addde811fba2412ba01a865928c7d0da8afe03e3 main
retire feature/local-sdk-broker 842004d2d52f54c4ddc379d3505cd3e407720224 main
retire feature/nc-followups-local e119fc091266acba56c674e0cfa825f531c553ec main
retire feature/nc-s4-s7-local 299db59ff7e49b6abcff2537654f6468b879fbec main
retire feature/plans-3.16-3.27 f276f3dd18c1dce3a25d4c717c6f677613d34730 main
retire feature/security-hardening-2 55f310b75cf75c6f32341619b496a180b7f32b73 main
```

## Group C1 (23 of 23 rows PASS; mode main)
```bash
retire docs/agent-limit-eight 9268b783e003b531cfa035f1104613600bbb05b6 main
retire docs/batch0-chatgpt-review e74d71f09e74fdfbf4b72aeb665d15137825d157 main
retire docs/state-update-2026-12-14 ba7ba37c4ff726ee05a1c402c486a25b1cea46e5 main
retire feature/3.12-remainder-local d1108298a5e4d02489d657e7ae6a93198eb1afe5 main
retire feature/3.14-pa7-local 8358db2e1146e9b4c8228d686a8ee4487d06aca4 main
retire feature/3.15-s5-design 8b142023f87967b37e7857146b5820e3bcff881e main
retire feature/3.15-s5-local f310483e0b213ab5f463d8996f1a494e86f0049f main
retire feature/3.15-s6-local 7d7ee95c182a2ed1f4965e683c8064d442b34874 main
retire feature/3.16-sales-local 84ae721f0244b7202bf125b940d39bbac9315bfc main
retire feature/3.17-pfx 359134b72473f3437a94f1bfc2b6a599ac5037be main
retire feature/3.17-r3-local f790919b7e2658e46de31c08aa0905a543330ec7 main
retire feature/3.18-fx-arith afee350a5e0231ca70158da128cff879bc0d8491 main
retire feature/3.19-register-local a34d62e3aa71d28018c2524f51f5ff013fa75b46 main
retire feature/3.27-local 85554cb39bd5db0f7855fa2d1388c8eaa52162cf main
retire feature/3.8d-e3-local cf2a064b1700cda03befc5a74a94f9f87f70f4ca main
retire feature/4.1-s5-s6-local 0b1f4394c850a39dd1b5e4547acf1e1ba5e46a00 main
retire feature/4.1-s7-local 7c2f423d6f5f2c51bfb2090ccf45138dbebc25dc main
retire feature/4.2-l4a-local 0ce8a22acabe3c9e7b99171e527701f3a31d4b6c main
retire feature/4.2-s1-local 4ce09131d4ed32011f79917a923ddff9b2f83eb2 main
retire feature/b6-drafts-local 3bf5513e1e0853e3033fe3dffb1c3f52cc2bd19e main
retire feature/cloud-pg-validate bab19266a36b87114146864ae821205c717c3194 main
retire feature/local-sdk-verifier 8f686b756a2b242a03f3e2bef1ca979a186d65a4 main
retire feature/security-hardening-1 4706f592531483855f10a58fc69891c8461b3f2e main
```

## Group E08 (2 of 2 rows PASS; mode main)
```bash
retire codex/rm8-frontend baa40a412c1016372e06e4dde35d7686d7eb391f main
retire codex/ui-f1-f6 aa4f4ef69be5c1b022a0db6f6e144697a00db1de main
```

## Group B1 (19 of 19 rows PASS; mode int)
```bash
retire docs/review-cu10 aed90c680e280bda5521e021762c49eb161c54f0 int
retire docs/review-cu1b f8efcdfc0902b49814f2e95762dd010b2145b617 int
retire docs/review-cu6 2b8aa547ebf21b948f9acf1dfc58456deb05393a int
retire docs/review-cu6b 154dfc4fa3697af2be7ac744892be20e4b1f9427 int
retire docs/review-cx6 3f760787bf8c0a21e6dcb7b8e4d992681f54340b int
retire docs/review-idn002 3134d3aab8f073d175698b1412ce6dbe58067587 int
retire docs/review-idn003 362afc171308abf3041ec5784e52745699d4a5bf int
retire docs/review-idn004 6bf8657c4d1ff34ccecd76442f5778896ec58997 int
retire docs/review-lic001 e8557da2d8a818c7c395b6990ed270b2bcf5ca47 int
retire docs/review-lw-batch1-intake 3daffa0fb8f08aebbea4e021e1f4c2428ec52f55 int
retire docs/review-perm-prereqs 35956aa4bb54d45379399051ed3fbbda310333d1 int
retire docs/review-recon b8de706b8b36379d996869ff160d98c371336800 int
retire docs/review-recon2 114292a1ad3525616bb4d5b29e421e16502402fc int
retire docs/review-resv 1d04038ad513354c6dc47b6e90f2438302c3d189 int
retire docs/review-resv2 611c253732374d5773d1d6f3cee1056ac231b9de int
retire docs/review-route-slash 017edd55ee2e36f5d3f563bf095c4465caa0d3b6 int
retire docs/review-sql-drafts 03443211ca786472e476f11a5bc752669cc47581 int
retire docs/review-sql-drafts2 e0784e027e098d1df6e7c23e4382ae27187d44e5 int
retire docs/review-sql-drafts3 a4cc7b7b92e319457ad0b4cbe3cc4b3636911a15 int
```

## Group B2 (4 of 6 rows PASS; mode int)
```bash
retire feature/lw-batch1-refresh-base-v2 a7bcfa4ec3ca28f7569642cd5630ee0af75661b5 int
retire validation/r8-run-b ad1ea8f198dc00171863f346588b929d473dbb7a int
retire validation/s6d8-unreg7 bbe2d590ae3506b0b4bc468bb5a106325bddf784 int
retire validation/s6d8-unreg7-fix 6e3f3e34becef91d5515913e882af706fea86771 int
```

## Group E03 (31 of 32 rows PASS; mode int)
```bash
retire claude/cloud-ops-1-b c31e7cb364ec2afcce0380aba1198245491f45a6 int
retire claude/design-clearance-1 26cc208e449b9c073e4bbfdb90f8866fad82ff4d int
retire claude/design-clearance-2 8cf16dc1ccdac4dfcc7ee865828866d15205c3fc int
retire claude/design-clearance-3 fc05fa42d13abceae6295d13bb240027a6a8b112 int
retire claude/mig-0055-resolve cfedb5c5aa5a1c97da4f64ed468772fbeaf9b65b int
retire claude/mig-company-final 870de0145b4715cfc8b1201480ed43414a9bf3b2 int
retire claude/mig-company-review 280bff5c672821d95f0bde5049f7998c22f06d92 int
retire claude/mig-company-review2 781dbfc8003c995d1fc787fba1a6ad4f2bd1cd13 int
retire claude/mig-company-review3 2f36d76edf1c7e1fb84771b53efb36e638bfb957 int
retire claude/mig-defaults-reconcile 8cf1fbf61860429fcf543a86bfc5a7a762578f4b int
retire claude/mig-delta-review 21979666a44fd1252b2cf5297a80416da7e37f9b int
retire claude/mig-design-inputs 7279093e44b8838c07d3f75fba02e30f6effa402 int
retire claude/mig-drafts c763c174f82485ef2f3a084e2aa51c2441fe1fbd int
retire claude/mig-prep-0049-v58 e376c81ecda1db41a09a7eda6f699ea77f6aa92b int
retire claude/mig-s6-final 431e336ab16f2cd286bf63192cde0735c37c017d int
retire claude/mig-s6-review aa8db72de9a743093a38d5bd1eca9e99edcb2c7b int
retire claude/mig-s6-review3 d1e97b0342583aefb7d3db983e35c588f9ff659d int
retire claude/mig-s6-review4 3fb273a14cf6a84302ad2f806d3dccac7d28e520 int
retire claude/mig-s6-review5 81056d4905a8b6f511ec347b2fb95bda086cdf4c int
retire claude/mig-system-final a4ac59ce9a3dbb9b522e34d326e69e011d6998dc int
retire claude/mig-system-review 10fd1754d98d211ed1745209de803ca9eef62733 int
retire claude/mig-tail-chq 2110aa829a1f0b7afdf7c2c054d57042b38b91f3 int
retire claude/mig-tail-work 45470154e95de95cf2f3ada1f5f6b22c6922d407 int
retire claude/phase-3.8D-owner cc748cdb071976c5361069014102fe68ebbe1663 int
retire claude/phase-4.1-owner 896fe8a3997cbf89132bf8dd5bd764990140a448 int
retire launch/lb-master-01c 32c9d8604c535d8917ec00c3f7331687f6106cd2 int
retire launch/lb-master-03-full 9b9a8a9baafc049dbc859b21df39fbae7515db65 int
retire launch/lb-next 94bd6ecc3bb336d27eaea1e65ddfc0c0356f4c6a int
retire launch/lb-next-2 a92a0b5c3782eb1bee59f2f4f1e455c271ad3129 int
retire validation/cand-final 32c9d8604c535d8917ec00c3f7331687f6106cd2 int
retire validation/cand-m2full 128b5c0808f0981f2cc58374626459d83a44e482 int
```

## Group A5 (40 of 40 rows PASS; mode hyg5)
```bash
retire docs/licensing-azure e231bd19a5dabbcaafb7ff01f68de0b658f72e07 hyg5
retire docs/review-3.15-s6-draft 498235c00b6c4c5fd3af0759a22f02a9fb6fcdc7 hyg5
retire docs/review-3.20c 9d5c6b8e69fb72f2f724ab67983ced931690ea49 hyg5
retire docs/review-3.20c-2 a259e4f24d7714820fdd385f85b85261bf6d7d8b hyg5
retire docs/review-315-s6-s10 0cc3bf3e5bbf7812859bb7d66ad0d9b468a64294 hyg5
retire docs/review-4.6-s2-s5 a8c3d329fd9c277faf7f40d4f0f86ecf1693c593 hyg5
retire docs/review-4.6-s2-s5-2 e5c9165f71b5aceabde9f69a94e7bba20bbd342e hyg5
retire docs/review-41emac f3fb4b260781249f0ec9c0e56fd78a9c5f708221 hyg5
retire docs/review-batch-e 532af51e927cd70b9b613695861c6b146a2206ba hyg5
retire docs/review-batch-e-2 0cf1e212dec6c018037100b330caa684de4e32c4 hyg5
retire docs/review-batch-e-3 00ce664003b3c1bc97133df6064b27b4e1fa90c3 hyg5
retire docs/review-batch1 ffb0732fba7ce9f2f0061afbede3a074e616d73e hyg5
retire docs/review-broker-single 2919c8a1130348f4dbda4152f440964b9d7965b6 hyg5
retire docs/review-broker-windows-compat 9516b812c954ecb283d0ae7a5ab5bfb4382d5b07 hyg5
retire docs/review-console-cr-test d33b5dad8a8d6a9ad33339141d9debf13c7b31e8 hyg5
retire docs/review-console-flood a5e948deb86265794b09e014e296f07f24137621 hyg5
retire docs/review-console-flood-2 5bd7bf126fdb9769078dec473d771e4182c8640a hyg5
retire docs/review-console-interactive-launch 009394583278b323cfa0f1b3f75650180016e9f2 hyg5
retire docs/review-ct1 63db3d16007686ae498b117e1e1dffe49cbd4320 hyg5
retire docs/review-ct1-2 fbddd07f8a3d86e5618749bd127e66933fcec9c8 hyg5
retire docs/review-ct2 48203a9bbfc29cb37cf87e2e61bb6db4424fc1f5 hyg5
retire docs/review-ct2-2 4201a237b258a9e0d1d296a39690f14678572005 hyg5
retire docs/review-ct2-lows-delta c7034a35f463a45508017bb179d0f7799fe26501 hyg5
retire docs/review-ct4 1baedce02b3064ce53f72f43a0a66a5ad5f5077f hyg5
retire docs/review-esc 9019ee5d4eb4bec7da282d3f614f17d95a156698 hyg5
retire docs/review-flake bee57c1f5866e3de781353b009a04158f021671c hyg5
retire docs/review-installer-exemption 68f08eb6c6e378632e35157d8240a45d57f64fa7 hyg5
retire docs/review-licensing-delta2 226cd8f1d2a3dcc1627e60bb6926fb7ad81f4ac5 hyg5
retire docs/review-lw13-int f10a34d25c8febe67d6d74cf0f740eb8033a4d30 hyg5
retire docs/review-lw14 4a9a7f9b0dc4654d36a08cbeabcf7ee9ce0ba425 hyg5
retire docs/review-lwm12-integration f4fa7b492f3a7c0f586ee446cd03401af98738ed hyg5
retire docs/review-lwm12-ma-mb 855e6971824acf933407675c71f7080895ef9595 hyg5
retire docs/review-lwm12-mc-md a82b17ee9d947b64b0ff7e1ba689627abff10504 hyg5
retire docs/review-lwm6-integration c207c9270e8a31d3884d876c4a00b0b813fb3f54 hyg5
retire docs/review-ncs7-d2 6794f388916f667802ad6847f5a7ea62a0fa6ff8 hyg5
retire docs/review-pkg-backup 91523733c4698abf7a5d4f36a32e11356ccea1f5 hyg5
retire docs/review-pkg-backup-d b96a28af6904273e873de9c7f8fbd5b162242cff hyg5
retire docs/review-pkg-m2b-d 7db9ec9c000eebee40b88e91ead7778cd5a20df3 hyg5
retire docs/review-pkg-purch 5058f5bbb07ee34458523cd3ade836ee10aa80d1 hyg5
retire docs/review-pkg-purch-d2 3bc12008ea638d2042b235af2d6162ae5ba3c00a hyg5
```

## Group A6 (40 of 40 rows PASS; mode hyg5)
```bash
retire docs/review-pkg-stock 88face8f2e62e57273281276ef33dbfc5885bbcb hyg5
retire docs/review-pr603-mc 463af4fc732059a8257d2ec00b4e170dae70e760 hyg5
retire docs/review-pr603-mc2 a7d14dbce7a1102abd8e453056f95493f2f76397 hyg5
retire docs/review-pr603-r4 bc8456793b9c4ac9638368281eb4953380b2f02b hyg5
retire docs/review-pr614-r3 e5de2894371227d013ae92c2e00bc85c2e9c21ed hyg5
retire docs/review-pr615-r2 cee50b5802b19f7a9da25eea8083ea9137dfa2bc hyg5
retire docs/review-pr623-mc 38da44e8d03176570ba5af341c76cab990874a02 hyg5
retire docs/review-pr625-integrity c6af490a2588f405a73c6f14cc66c9b2e1f16e30 hyg5
retire docs/review-pr625-r2 e9b4ba873ec1180acebd34828778ebd8c5fe6f98 hyg5
retire docs/review-pr625-security 176d6cfaabe439296959c2710e1f3c0acfca2661 hyg5
retire docs/review-pr627-r2 239e1b4dbc797b67b0b488d9c155ae6b6e2dcf92 hyg5
retire docs/review-pr633-r2 980b982c058375b334f281826ba0d8635a8eceec hyg5
retire docs/review-pr633-r4 caf27e0049b1261904f6a97f45b873960916fb2a hyg5
retire docs/review-pr635-r2 200a5ddaf9053ded4d58438de9b288cab923b7fc hyg5
retire docs/review-pr635-r3 4c67d62c0ee28ed3bbfd5404fac0a8d43a23c508 hyg5
retire docs/review-pr638-r2 047af8cc7adb7175c56c43044f2d4bc67c4d3523 hyg5
retire docs/review-pr641-r2 a1954c5340bd52eb869b1ce2b882ea55aa092aed hyg5
retire docs/review-pr662-r3 0a1cbeebdb9ea0e5329cd7f0d03f82126bbd6006 hyg5
retire docs/review-pr678 27057a70c57c22a42822c8edb8db0aa84284e938 hyg5
retire docs/review-pr679 64d8bad9d6774ceb69a947b0cbf3a8e094032048 hyg5
retire docs/review-pr680 bb5e1841edfa5a9a29e141f695d5c0b7f5237c45 hyg5
retire docs/review-pr681 bbeeea6f9ed6c4553080cf79fb79234b151de4b3 hyg5
retire docs/review-pr683 8dffa906f335b821daafe87c0ae29a282a07f298 hyg5
retire docs/review-pr684 a2187ca5510c44e9d6f14bc36c7ffa6e61b1830d hyg5
retire docs/review-pr685 979289c7c7e13da6421be0da9a8098f72f1e9a63 hyg5
retire docs/review-pr686 f8df347d7bca6e4cc2fb7b4b2476d8ac0db916a4 hyg5
retire docs/review-pr689 c7514fa2056812892d244737ca962067b219d926 hyg5
retire docs/review-pr693 2a8a95a659289885357656b7279b7e74a64b608d hyg5
retire docs/review-pr694 46e0889ea48fb524eb80c9f48b394ab9341bd8fd hyg5
retire docs/review-pr696 6f63282fa908925a1ef6107276978c0a0f238dca hyg5
retire docs/review-pr697-695 26023ef0b6eccf97668d01b235af2e2e2b24a9ef hyg5
retire docs/review-pr698 e8a5b234cb7752de073c87814512d256ae876d9c hyg5
retire docs/review-pr699 07b6115957f584e363225adb339a7658fe59fbec hyg5
retire docs/review-pr700 36da5c55609c04afafd7e41777343683b7c7d8ef hyg5
retire docs/review-pr701 2b643ea80a55002f76a4604aefd7dbbc9ac8e993 hyg5
retire docs/review-pr702 3563b3c7bcf896b044d3a5b8714d17a420911f18 hyg5
retire docs/review-pr703 df0e27fcae3cbcbb946f3abefd55ac4fc3d03812 hyg5
retire docs/review-pr704 5877fd0c8ef35c13310475469a44e2d1c78944d1 hyg5
retire docs/review-pr705 c0e6f407b7308280073ebb100e70e038ae08324d hyg5
retire docs/review-pr706 b5641086a0d368dc3b48014c502bbcdb6b705489 hyg5
```

## Group A7 (40 of 40 rows PASS; mode hyg5)
```bash
retire docs/review-pr707 07e0b1b1dea16b14cff6b16f9ea1050378122b06 hyg5
retire docs/review-pr708 556ef821cb79fc80821ae6b98bb6641b33fd6da9 hyg5
retire docs/review-pr709 5e4ecb408d9a7f2b938a5973b3215cbda6f0f94e hyg5
retire docs/review-pr710 c5627ac98f54303ae7b15c95c2dd91e5778d1652 hyg5
retire docs/review-pr711 94f8bf549be4648674172cfd7957e56be511e892 hyg5
retire docs/review-pr712 b6cdba9d755ca5de2453d5b90ec524c8c0321cef hyg5
retire docs/review-pr713 e769d0c7d91aa7385b613a8dbd41c434305d6286 hyg5
retire docs/review-pr714 0764b9412126c1cd48f1ec46c74600c83d482374 hyg5
retire docs/review-pr715 e4fd389544a06c1a19fcbc8fabcda3ccd87b32e2 hyg5
retire docs/review-pr716 98f306aba455753d2ed0715a7a1a2017b30d1c26 hyg5
retire docs/review-pr717 225aa5b72e11d44604a3aa6c883a268fb2555439 hyg5
retire docs/review-pr718 eeb97ae5490e52b4459469bc1547e9355bb3c0ab hyg5
retire docs/review-pr720 1cfbae85d8d9851b9a0c6a57e4751da4fd74eec1 hyg5
retire docs/review-pr721 e43b10040eb258982f5a6bf413822cb6c49be598 hyg5
retire docs/review-pr722 c687ecfa4b7f128ccf3d74e2a232d4884dcf5215 hyg5
retire docs/review-pr723 a7aad32dea25d6a50d6df85ffc221aea81b62afe hyg5
retire docs/review-pr724 f0952f9d55b906c9aec199552bb8475aac972d86 hyg5
retire docs/review-pr725 d3ee99e083a88f90c933c7919e0910b6627b16aa hyg5
retire docs/review-pr726 273e9b889161fa899e9426225e77f4be21b5394b hyg5
retire docs/review-pr727 d9a41a64b56a0cb7db5225fd9d762c7aa92bebba hyg5
retire docs/review-pr728 765c7dd5d99cae5d1668265d52a22f26aaa0351a hyg5
retire docs/review-pr729 14e829f9cfb9de5f94d2a2ecf7cd716f81110125 hyg5
retire docs/review-pr730 1e073568bf870bb629bd61e52a17e272719905c4 hyg5
retire docs/review-pr731 d1b0819e73dc4254065b796a4a2b6172e9e1eb15 hyg5
retire docs/review-pr732 2bc27027bbbc1e5bc24e992454c77d868bcb796e hyg5
retire docs/review-pr733 0af6813d39eda69a9b75a511c271e3e8bc141a4c hyg5
retire docs/review-pr734 8a58bb0964fbdbf6456e5f13983e240bd37411e7 hyg5
retire docs/review-pr735 dff8f5934c7bac33204dbc39ac90ebd2f7bccd6a hyg5
retire docs/review-pr736 19f326678e15d0d866b3c4e1e2f9266cabb760e8 hyg5
retire docs/review-pr736-3 2c50b65da098e1972656498b7ce391c97bc2ce19 hyg5
retire docs/review-pr737 a4477bb2d581eba0cdfe1bde8f02779fccd40380 hyg5
retire docs/review-pr739 e7f8fa92cf3ca54ed58a5ec8bdd1b76abf89f96b hyg5
retire docs/review-pr803 0daa490a2107b8ef72460adca6a3bda375e5771b hyg5
retire docs/review-pr805 6916f739642ff2c72d580014d71d0b5da4572e25 hyg5
retire docs/review-s7 4aaeebe7a648dd8b9db5797ba986381d27d5a553 hyg5
retire docs/review-sh1 6b261f680edef218eec7a38b7e7e9541da8c83d1 hyg5
retire docs/review-strategy-docs-d e42d6f3eff921901f142e8786f45b23278150bf0 hyg5
retire docs/review-ui-mod-1 1772528e98c29a2610619087eeb262bca03ce694 hyg5
retire docs/review-wire-expiry 33b2af4c11d29a3a7fd08242c73fb3d78dda2c64 hyg5
retire docs/review-wire-notices 418b80d6b5718b4652107331f7cc665fb5b90f6f hyg5
```

