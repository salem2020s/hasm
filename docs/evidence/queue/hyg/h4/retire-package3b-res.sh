set -u
BK="<backups>"; DL="<downloads>"
FULL=$BK/hasm-full-20261217T1327Z.bundle; INTB=$BK/hasm-integration-20261217T1327Z.bundle; HYG5=$DL/hyg5-unreachable-heads.bundle
chk() { [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$2" ] && git bundle verify "$1" >/dev/null 2>&1 && echo "OK $1" || { echo "BUNDLE NOT VERIFIED: $1"; exit 1; }; }
chk "$FULL" acc09fd41e15cd006561c94209dea7e5ded50f70828fe2b8be6b737f6e974c42
chk "$INTB" fc92eef35b04c16e351c50f9d6b9fe64cd5f5a71f323b28152f137de06df951b
chk "$HYG5" 281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f
RES=$BK/hasm-residual-20261217T2213Z.bundle
chk "$RES" 5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c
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
retire() {   # retire <branch> <expected-head> <main|int|hyg5|res>
  b=$1; sha=$2; mode=$3
  [ "$(git ls-remote origin refs/heads/$b | cut -f1)" = "$sha" ] || { echo "SKIP $b (head moved or gone)"; return; }
  printf '%s\n' "$OPENREFS" | grep -qxF "$b" && { echo "SKIP $b (open PR uses it)"; return; }
  git worktree list --porcelain | grep -qE "^(branch refs/heads/$b|HEAD $sha)\$" && { echo "SKIP $b (checked out or detached at this head in THIS clone)"; return; }
  case $mode in
    main) git merge-base --is-ancestor "$sha" origin/main || { echo "SKIP $b (not in main)"; return; } ;;
    int)  git merge-base --is-ancestor "$sha" origin/feature/batch-1-2-cloud || { echo "SKIP $b (not in integration)"; return; } ;;
    hyg5) git bundle list-heads "$HYG5" | grep -qxF "$sha refs/remotes/origin/$b" || { echo "SKIP $b (not in HYG5 bundle)"; return; } ;;
    res)  git bundle list-heads "$RES" | grep -qxF "$sha refs/hygbundle/$b" || { echo "SKIP $b (not in residual bundle)"; return; }
          [ $(( $(date +%s) - $(git log -1 --format=%ct "$sha") )) -ge 172800 ] || { echo "SKIP $b (quiet for less than 48 hours; rerun later)"; return; } ;;
    *)    echo "SKIP $b (unknown mode $mode)"; return ;;
  esac
  if [ "$DRY" = 1 ]; then git push --dry-run --force-with-lease=refs/heads/$b:$sha origin :refs/heads/$b; else git push --force-with-lease=refs/heads/$b:$sha origin :refs/heads/$b; fi
}
retire chatgpt/lb-master-01 b90e232aaa2706f070ad242b995177723f41b8a6 res
retire claude/a7m1-review 751eddfd058e9e07b1fe033dcba59166b502ac49 res
retire claude/adoring-keller-0esvwk bc56e3e8e736fd70104a886587321bfa335c4388 res
retire claude/c1-generator-check-steps 3a4cc28f1c5fb7d9ae1c25fc76560560403843fb res
retire claude/c11-delta-review c90fe58f76a958e1f3f5857da7429776bd845e28 res
retire claude/c11-review ec7b8f19d6d7c38e96d87d86447d2cb3270d5f69 res
retire claude/c16-confirm-review f6d0e5dd6d7dfcc8527045b791477930f2ad03d2 res
retire claude/c16-delta-review 40a2b36c57ac7bbd5434f82963eb4b2d52aa6bdb res
retire claude/c16-review c3018efad01a10a0be0447d6f46e286e3b35c1f5 res
retire claude/c17-confirm-review 1fdfb9c1c9c635e36f4816a9b1cb01916a19b37e res
retire claude/c17-delta-review d8827ec7b7cb4c291069d02ceceee75e8863f83b res
retire claude/c17-review d7988e1c02457195d1ed39253352917ebb68e2ab res
retire claude/c19-delta-review 9cbabcaf1ab859c2ee44945706120dc28f1e22ab res
retire claude/c19-review c979e410b883168d548946be2f042e4cc3fb7ad8 res
retire claude/c20-delta-review a02f21d6d67d7c3fa5cfee6452181de1b9ad8671 res
retire claude/c20-review 629a185cdfba50e7050718811fd2ed8d17a604d2 res
retire claude/c24-delta-review c1d126e7222dd1df80baab752f0d6787d1091842 res
retire claude/c24-review 8affd393deac734f26b3389df741ac4463cb54c5 res
retire claude/c27-confirm-review 60f332395cdeecd58661b336442b997435553801 res
retire claude/c27-delta-review 4d86aadabf7e5c3e8ce487d6771873c48673853d res
retire claude/c27-review 26235664fc720e5255be83b2a56b10225951fcb6 res
retire claude/c31-delta-review 3aef10e25916d13aa69183f540912d71614f6eb8 res
retire claude/c31-review 57c9779bd015ef82ccd4bfbb402a612593d10533 res
retire claude/c34-delta-review 09752741bb3eb51b055bb350bb671150e866c589 res
retire claude/c34-delta-review-2 a9d510f585f033922885f15aeb5199ec79cc4af1 res
retire claude/c34-review 950d491635ca83a89984aa0fb65ec0eccdd001c0 res
retire claude/c34-review-2 305d41a81917acad55d98673a6d26e60cb9904c2 res
retire claude/c35-confirm-review 72b87079ca7674a13def79844215e78735557ebf res
retire claude/c35-delta-review 5ae1c7f38fc27f9ff77b8440a900ac239f555a97 res
retire claude/c35-rev4-review c086e82a51d372acffc7e4f60bc7f5e21e73ed3c res
retire claude/c35-review e65aa64c800d7816c864ace469395c20634197e8 res
retire claude/c5-delta-review b21a7f9e44bbf58f52a258f4fc1626d3bcf0379c res
retire claude/c5-review 388a000b492c34cf39598662fdf0296b21713f2b res
retire claude/c6-delta-review 997200648439ccc385aed2f0a93121630bad8265 res
retire claude/c6-review 97267bfa22f5716a65329a55d6bafd1386e89658 res
retire claude/c7-confirm-review fce8cdff61b9743fc25a6f458ef6bcd2166a3dd5 res
retire claude/c7-delta-review 872ad4f664203761fec955d536a6162b63cdeeb3 res
retire claude/c7-review 6dfcb1cd1623d952a3c50689fd6e525ca5e29727 res
retire claude/c8-confirm-review 32129fc3d4464f4673b0a4fe8de6bd68f4b7efea res
retire claude/c8-delta-review 674d155364fac88e6efeed30001620d09ce87592 res
retire claude/c8-review 7c9ddc0441caed21d5b708dc1c707e27f170647a res
retire claude/c9a-delta-review 73d73dbb3e373ad9703ea8888149fe5c1bbf972e res
retire claude/c9a-review 6a9a4d54f8db6de5a444f1664ab31915563c65a9 res
retire claude/c9bc-delta-review 29dc59350871ddca8f270643ef420d1672658de9 res
retire claude/c9bc-review ca4c0e6a976feb855f5e66b23f9bf153b60e4ba6 res
retire claude/cloud-audit-2026-12-17 ea23e42b6e78d73bbabc743fe8278c4fdcb6d380 res
retire claude/cloud-warn-triage a761c111d0f51bcf5d6459c106a589b419ca4fe8 res
retire claude/codex-reconciliation f3e0b1339e49a03f1deb741feb49a29999588f58 res
retire claude/design-c10-fidelity 658ff1b1e8f9b6987f073d548563d7a11320244d res
retire claude/design-c5-c9-recon 73526880ba5566eaaf96dbe7c1cd96e63991b6ec res
retire claude/design-clearance-4 ff8c6083ab42b9a101a1f51591a171537fd56891 res
retire claude/design-clearance-4b 813992b0222fa45a4909e1e7b2f7a1ede558c1c2 res
retire claude/design-clearance-c11 c2279d7d7b3c89713693301dd6d7470d847105f6 res
retire claude/design-clearance-c11b 715dd3f0c71edb83f30a449b4769893919d66f23 res
retire claude/design-clearance-c16 1cd79d34471d5f50d2d4a1e41d07fc95e5146f70 res
retire claude/design-clearance-c16b f5f3132ed5df4a710a1bb71e20c5abb2b313ccc7 res
retire claude/design-clearance-c16c 31586beb9b9cc1adace80b2df81230dd76a5a990 res
retire claude/design-clearance-c17 1ce9ba0012575d03f65c663e23ac5d4b8552cf71 res
retire claude/design-clearance-c17b a13c44acd66f1ff99feebb0088b70c58f73e806e res
retire claude/design-clearance-c17c f185557c144b928dbb4f7db6e5754abedab64959 res
retire claude/design-clearance-c19 951ace9d01b0e108a241bfeeb69703262afa8a0f res
retire claude/design-clearance-c19b f2af19fe8866362f50818791650db2133d5ecbe2 res
retire claude/design-clearance-c20 06ab7ae2583feaff2c89bfe5109d8e1e92e1ca70 res
retire claude/design-clearance-c20b 95831dbe70e0367cc558fb45530b71f7054a90a1 res
retire claude/design-clearance-c24 e8e94d32b11bf566600b2b118c556a6cbc929937 res
retire claude/design-clearance-c24b 618e8cdb96202fbdc38a4fabd0bf93c90a12867a res
retire claude/design-clearance-c27 b61babd210fe8bdc1cd8c82bbe2916a51c1292cd res
retire claude/design-clearance-c27b 1d35f650b7d84d9680e76e95dbe40dff054526fc res
retire claude/design-clearance-c27c 7582a13beb4993be0e81e1adf1ce5896cbfd94e0 res
retire claude/design-clearance-c31 ef1edfc12256e7c6e1dfcc5811666617c0bed032 res
retire claude/design-clearance-c31b e74b87a9e6d33d9d1e00dfcab6eccea9a695728c res
retire claude/design-clearance-c34 1f217b883aa9a774cda19d4903d416a89480d9ba res
retire claude/design-clearance-c34b abb9019b224e914bea03d2398f6479b085bff075 res
retire claude/design-clearance-c35 aef0b89935f03062881389bd8978adae08a6850b res
retire claude/design-clearance-c35b 51e9ecd81759be5bab3cddb9c94f107c3310e3a8 res
retire claude/design-clearance-c35c b3f0844fb125e8d571d46b998404ce116b073ee5 res
retire claude/design-clearance-c35d de53be5c5fe4a44570ecfb81209737be62ef602c res
retire claude/design-clearance-c5 382dabfd60c7be409655069b0dd4eef5e0b2ab09 res
retire claude/design-clearance-c5b 72a0fde24692cd95502255f719879cd22de22124 res
retire claude/design-clearance-c6 2a263e475aa0ef5b1f8da8363b19aa0c93bd8e59 res
retire claude/design-clearance-c6b b816aa374a4aa8ccce45cc565ccf632b5a90d5dc res
retire claude/design-clearance-c7 ad521908fc113b490a143c3dbb4507c5c7f21b7a res
retire claude/design-clearance-c7b 1d24ba5b0a5084ad0f2c19011b1e01a10089ec0f res
retire claude/design-clearance-c7c 7339f0af1c410454dc41c3931870a2928d7b4583 res
retire claude/design-clearance-c8 5bc00232b99e7f594b33f7f2e53a88e80dfeac36 res
retire claude/design-clearance-c8b fdc68509dfb2791ffa749e29494e279eb3cf9f19 res
retire claude/design-clearance-c8c e127d75a7aa1a352877da1dacc227c36dd84df81 res
retire claude/design-clearance-c9a 5e2f0ddb6b85192358ef7268e3e0a2b307a5a19a res
retire claude/design-clearance-c9ab 39414199a7713c01428f2034b65ef9fb7aa8b289 res
retire claude/design-clearance-c9b 3ef9dcea1aa0a2ff77afbdd9b6f3d82d8f6f1438 res
retire claude/design-clearance-c9bcb 1fbd8f764db3da1061b85917946aabd3b7c93f3a res
retire claude/design-gap-analysis 7ae47006cd60c2f6d657423664449cdab537a6ae res
retire claude/fd3-review 2feac7729303457a468bb78d144b7c76c1568b7a res
retire claude/fidelity-audit-a1-a3 b4b37b11cdf42fe07a4cbd8c6e804ac6a4009e65 res
retire claude/fidelity-audit-a10-a12 acb7caa3d3983b736f857a5e57b811ee5efc45ad res
retire claude/fidelity-audit-a4-a6 6d43bd619d29d212e480da0d6482c5cc2c3dbafb res
retire claude/fidelity-audit-a7-a9 e1289bcad88ae2fac9ec603db732b68ceccc39dc res
retire claude/foundation-guards-lw13 7f995165d812658f2368e3468b1db31fd37d2d49 res
retire claude/hygiene-02-inventory b761c764ea0317039df7a93fdb26ae6ef337c27b res
retire claude/hygiene-02-review ad1a197eb778f46eddc681f33ffb888ef88b698b res
retire claude/hygiene-03-recovery 9b71da44d6c3d466c66a447fa497d36dcf818e92 res
retire claude/hygiene-04-recovery-b 9d4341c5e8b455f2aecdd699f2e6f6f88bb58021 res
retire claude/hygiene-05-register 7749cd4674d3df798032ad36db68801209fb08db res
retire claude/hygiene-05-review baf63ea87c8bf5e19cb67cf24d1f8d3e4fb43716 res
retire claude/lb-master-01b-prep e012d5a51838117da39eacecf662456c53db66aa res
retire claude/lb-master-01c-prep 2a47adc40eb448c669790d83ef8f895ec0e7b97e res
retire claude/lb-master-02-full-prep 84f64a8dfdb72728cff775ce3bfcd5df72ad3d8b res
retire claude/lb-master-02-prep 1815bc96e9eb33af90395aa1008c5e511f7aa3d2 res
retire claude/lb-master-05-prep-a af657954fa553a506a35d398a6833da88c97873a res
retire claude/lb-master-05-prep-b 2ddae896f0f471b03e318a5ddadd277d62a47caf res
retire claude/lb-next-2 1eff4633d867428e8325ea7342b11c1156e4e2ed res
retire claude/lbm-m1-cloud e51b723a5fd0bc38fe52a95d919664a9906c9fe4 res
retire claude/lbm-n6-guards 263498f33e5cf4b9a7630c5ec917fda9a486b47f res
retire claude/m2-authorization-package 8b25bb5db54daf6f177d3f1906ca7289e4b3fb2c res
retire claude/n6-review 81d9fa6b80dfa9802292e29a7cf684250b6e3dd5 res
retire claude/n6-review-10 bfef69379d36542ad41748c3a83263581d6ba5f8 res
retire claude/n6-review-11 431b46a6d0c60ae60d78679cbd548fbff2506f8c res
retire claude/n6-review-12 c2e4cffdf4bb936545c51ab037ee8b7f42a60c37 res
retire claude/n6-review-13 6be1f2f11e97ac6528ff7979a8e7ed031ec91f74 res
retire claude/n6-review-14 61b3a745469be1aae6e19cee19411465eddce828 res
retire claude/n6-review-15 531542df4ae5f94a3db80f5a68b1bb16967aeac7 res
retire claude/n6-review-2 e68925f77125713c0515de39928c2cacd66561c7 res
retire claude/n6-review-3 eafb47e30bcaaa8478ae923bad110e3223ea8328 res
retire claude/n6-review-4 7f5358933149c4f0a274a27cb992119a7b68acf1 res
retire claude/n6-review-5 ae0818d16223afb7aed7e6bbefee8908587724c2 res
retire claude/n6-review-6 4a44492d025be713c66553d9bb611646f9804937 res
retire claude/n6-review-7 753dfd1ea70302e3a04ec1f951a49376a0efbfd2 res
retire claude/n6-review-8 2c529a0f03fa97ff96196ac3c055ef0822d2d85c res
retire claude/n6-review-9 8b15a86e2521f7baaa6dc760922f33d1d75ec08c res
retire claude/ops1-rename-review 4d1ab40ae332eb431524f4c85753ca7d4902f3df res
retire claude/ops1c-review 75ecbdc894d1db0c01fb7ba66c3572655ce03a79 res
retire claude/protected-diffs-c3-c6 b177437b1749198652443d936b96619a2923cee8 res
retire claude/purchasing-s2-lows 233f3e6d645dd27ebf0ca62a31615454c87548c4 res
retire claude/q-c2-review fc3ab064d610fd45ef05a505a62af7c913231fc8 res
retire claude/q-c9-review 47c8700737c52eaadc2140f68cd0ce4cc9176948 res
retire claude/qc17-review e2327cee793433a1d8adece11b0e176b1761f1d5 res
retire claude/qh2-review-a 684ea8b6127fbfd92a1f2a1a4330eec27472fec3 res
retire claude/qh2-review-b ed1e04c4e9128f691b6c4f1c5e56268e955aeb29 res
retire claude/ql10-review 3a68cca74efcfbb2e90021d47a063740cd0ce685 res
retire claude/ql11-review 01c7fda7e76804087d71c8208ec837f938475499 res
retire claude/ql12-review c8ce8b64dc4cb1e28557cb08538cd75d1eb3470a res
retire claude/ql2-review e016fb94cb9e1d898937b27d6ee1db1b2d6189d2 res
retire claude/ql4-review 1421ff0fc9cc8ba58d05b24c0af1de3a91431d1f res
retire claude/ql8-review 73a25a543314de2c4fe42979ad0bb7b821aa5624 res
retire docs/lw-m13-package 9511093fc55cb3d6b60a2c25143389da6beb8f08 res
retire docs/lw-m14-package 4b1ddc478190d4a5f257a1b0972b0471435b4ac9 res
retire docs/protected-diffs-batch3 961b8a216289d8e7a11a06e62b7383312c6f04bf res
retire docs/review-3.15-s6-draft 498235c00b6c4c5fd3af0759a22f02a9fb6fcdc7 res
retire docs/review-3.20c 9d5c6b8e69fb72f2f724ab67983ced931690ea49 res
retire docs/review-4.6-s2-s5 a8c3d329fd9c277faf7f40d4f0f86ecf1693c593 res
retire docs/review-41emac f3fb4b260781249f0ec9c0e56fd78a9c5f708221 res
retire docs/review-batch-e-2 0cf1e212dec6c018037100b330caa684de4e32c4 res
retire docs/review-batch1 ffb0732fba7ce9f2f0061afbede3a074e616d73e res
retire docs/review-broker-single 2919c8a1130348f4dbda4152f440964b9d7965b6 res
retire docs/review-console-flood-2 5bd7bf126fdb9769078dec473d771e4182c8640a res
retire docs/review-ct1 63db3d16007686ae498b117e1e1dffe49cbd4320 res
retire docs/review-ct2 48203a9bbfc29cb37cf87e2e61bb6db4424fc1f5 res
retire docs/review-ct2-2 4201a237b258a9e0d1d296a39690f14678572005 res
retire docs/review-ct4 1baedce02b3064ce53f72f43a0a66a5ad5f5077f res
retire docs/review-esc 9019ee5d4eb4bec7da282d3f614f17d95a156698 res
retire docs/review-lw-m14-package 08601bd1d5e66b40658b650f1935fd67ccae101f res
retire docs/review-lw14 4a9a7f9b0dc4654d36a08cbeabcf7ee9ce0ba425 res
retire docs/review-lwm12-ma-mb 855e6971824acf933407675c71f7080895ef9595 res
retire docs/review-pr603-mc 463af4fc732059a8257d2ec00b4e170dae70e760 res
retire docs/review-pr603-r4 bc8456793b9c4ac9638368281eb4953380b2f02b res
retire docs/review-pr614-r3 e5de2894371227d013ae92c2e00bc85c2e9c21ed res
retire docs/review-pr615-r2 cee50b5802b19f7a9da25eea8083ea9137dfa2bc res
retire docs/review-pr625-r2 e9b4ba873ec1180acebd34828778ebd8c5fe6f98 res
retire docs/review-pr625-security 176d6cfaabe439296959c2710e1f3c0acfca2661 res
retire docs/review-pr633-r4 caf27e0049b1261904f6a97f45b873960916fb2a res
retire docs/review-pr635-r2 200a5ddaf9053ded4d58438de9b288cab923b7fc res
retire docs/review-pr662-r3 0a1cbeebdb9ea0e5329cd7f0d03f82126bbd6006 res
retire docs/review-pr678 27057a70c57c22a42822c8edb8db0aa84284e938 res
retire docs/review-pr689 c7514fa2056812892d244737ca962067b219d926 res
retire docs/review-pr702 3563b3c7bcf896b044d3a5b8714d17a420911f18 res
retire docs/review-pr704 5877fd0c8ef35c13310475469a44e2d1c78944d1 res
retire docs/review-pr709 5e4ecb408d9a7f2b938a5973b3215cbda6f0f94e res
retire docs/review-pr713 e769d0c7d91aa7385b613a8dbd41c434305d6286 res
retire docs/review-pr717 225aa5b72e11d44604a3aa6c883a268fb2555439 res
retire docs/review-pr724 f0952f9d55b906c9aec199552bb8475aac972d86 res
retire docs/review-pr727 d9a41a64b56a0cb7db5225fd9d762c7aa92bebba res
retire docs/review-pr732 2bc27027bbbc1e5bc24e992454c77d868bcb796e res
retire docs/review-pr733 0af6813d39eda69a9b75a511c271e3e8bc141a4c res
retire docs/review-pr736 19f326678e15d0d866b3c4e1e2f9266cabb760e8 res
retire docs/review-s7 4aaeebe7a648dd8b9db5797ba986381d27d5a553 res
retire docs/review-ui001 6500a4b1e291f78c3b62aae8e8fc17fdcab75eb8 res
retire docs/review-win007 eea49f6307304528b5c32180655fce4041b9973d res
retire feature/local-v3-launch-candidate c73d06c20e1d9c54bc91c9dd43c542b78846b0a4 res
retire feature/lw-batch1-refresh-base cf84251c8692dabe77f234c1633bd2f5513c5a24 res
retire validation/cand-n6-local bbadd721ec32a19881a7497e6e04924b79c4feea res
retire validation/r6-run-a 7c17c20d9091870a8c1007efdbdcf0fba094fe86 res
