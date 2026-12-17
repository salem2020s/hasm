# Q-H4 owner request text: the 231 extra rows (preparation only)

Status: UNAUTHORIZED. Nothing here may be run until the owner decides; agents never run these commands. Mode `hyg5` against the extra bundle: the heads are NOT reachable from main or integration, so this bundle (and the full bundle) holds the only copy after deletion.

Evidence: `DRYRUN-EXTRA-231.tsv` (live head equals listed head for all 231, bundle membership, open PR, worktree, branch-NAME and SHA quote check including the `origin/<branch>` form, quiet hours). Backup `hasm-extra-20261217T1327Z.bundle`, sha256 `c8d0f015eaf5023a1c9bf5e05adce8a1dc5239802789b6b713b3794efa89c9bc`. Evidence documents of E10-E12 and F01/F02 are archived under `docs/evidence/archive/<branch>/`.
Rule (same as the held rows): named or quoted in an authority-type document (owner, authorization, migration, decision, status, coordination, licensing, review records): KEEP, for example `claude/mig-0076-0082-final`, which holds the owner-approved migration package commit named in the m2 authorization package; quoted only elsewhere: OWNER-CONFIRM; younger than 48 quiet hours: DEFER-48H (eligibility time per row in the TSV); only the remainder is READY and has a command.

| Group | Rows | READY | KEEP | OWNER-CONFIRM | DEFER-48H |
|---|---|---|---|---|---|
| D1 | 10 | 0 | 10 | 0 | 0 |
| D2 | 3 | 0 | 3 | 0 | 0 |
| D3 | 2 | 0 | 2 | 0 | 0 |
| E01 | 14 | 0 | 12 | 2 | 0 |
| E10 | 39 | 22 | 15 | 1 | 1 |
| E11 | 39 | 30 | 7 | 2 | 0 |
| E12 | 37 | 29 | 7 | 1 | 0 |
| F01 | 44 | 23 | 18 | 1 | 2 |
| F02 | 43 | 28 | 14 | 1 | 0 |
| Total | 231 | 132 | 88 | 8 | 3 |

## What the owner replaces (nothing else may be edited)
* `<backups>`: the folder that holds the bundle file `hasm-extra-20261217T1327Z.bundle`. The file name and the pinned sha256 below are already correct for this package.
* `<shared-clone>`: the path of the shared Local clone that contains the agent worktrees. The script must run there: the worktree guard (`git worktree list`) sees only the worktrees of the clone where it runs, and any other clone would not see them.
* The variable is called `HYG5` inside the shared `retire` function (mode `hyg5`); here it points at the EXTRA bundle.
* Save the preflight and the group block as ONE file and run `bash retire.sh` (never paste into an interactive shell: it uses `exit`). Run `DRY=1` (default) first, then `DRY=0`.
* The pinned sha256 is the integrity guard of the bundle: `git bundle verify` checks the bundle structure and prerequisites but does not check the pack contents against a trusted hash. Never replace the sha256 value.

## Preflight (stops on any failure)
```bash
set -u
BK="<backups>"                                                   # REPLACE: the folder that holds the bundle files
SHARED="<shared-clone>"                                          # REPLACE: path of the shared Local clone (the one with the agent worktrees)
cd "$SHARED" || { echo "shared clone not found"; exit 1; }     # the worktree guard sees only worktrees of THIS clone
HYG5=$BK/hasm-extra-20261217T1327Z.bundle
chk() { [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$2" ] && git bundle verify "$1" >/dev/null 2>&1 && echo "OK $1" || { echo "BUNDLE NOT VERIFIED: $1"; exit 1; }; }
chk "$HYG5" c8d0f015eaf5023a1c9bf5e05adce8a1dc5239802789b6b713b3794efa89c9bc   # the pinned sha256 is the integrity guard; `git bundle verify` alone does not check the pack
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


## Group X1 (50 rows; mode hyg5)
```bash
retire docs/assist-628 3ed48614e51b9d1f95abcd8509af2427294cabf7 hyg5
retire docs/coord-rm7c-3-2026-12-09 021684c765c4789d326ffce5e089163c89153f46 hyg5
retire docs/handover-2026-12-01 4c5f4eabc3aa6b5867d3f0906c263ef9323897a1 hyg5
retire docs/handover-2026-12-11-final 70c4c120104649212dc9286b12dafff10855559f hyg5
retire docs/handover-local-sdk f58243542531e09d20b742b1295de5a394c2f386 hyg5
retire docs/handover-local-sdk-2 e922a4fd7e0f516b3122e69de977b370105371bc hyg5
retire docs/progress-2026-12-12 849611264503017106a7707dc09e61b2604f175b hyg5
retire docs/review-3.20-0074-rev2 4b2d378543b37048e330147f3ec95633f24d05bf hyg5
retire docs/review-3.27-m2 e21dd3cf4970ad019feb6f50619015f24716571b hyg5
retire docs/review-312-rev6 fc07a8c8c187628e83e6d91cd792f96a8e861927 hyg5
retire docs/review-315-owner-dec 834c805237282af27342e481886da69b8041c15a hyg5
retire docs/review-327-d578 0438c2c6544411e1ab299fd4b99bb68ce388f411 hyg5
retire docs/review-327-m1 cc8f37cba02da2be562bac0883fbbf7a39216f4c hyg5
retire docs/review-4.2-hsts2 f50913b5c90ac0d4786597c6c086acb647ae850f hyg5
retire docs/review-42-l2 26658a43d12cc6d7fbdef942397bf3119a156ae1 hyg5
retire docs/review-46-s7 367a92816a3d5331c3a97150b08c024a794fa19e hyg5
retire docs/review-46-s7-lows 7868262f6d05751f8d810364c598c2e7ca15acd6 hyg5
retire docs/review-52-followups 7ca6370d8db40a68925221e51930d474747815c2 hyg5
retire docs/review-754-local-sdk-policy 2607f2515675fef6c1822a0374c3c94361fdb065 hyg5
retire docs/review-approval-read-lows a9719ba1659336a12d9b3cc975b541b739a850c6 hyg5
retire docs/review-batch-8-9-10 694eca7150039df1a810a9c50d4e4c29a1ccb1a1 hyg5
retire docs/review-batch-8-9-integrated df609bf40dead0a4d667401dc6ab73d558f77250 hyg5
retire docs/review-batch10 20274c04050372ca725990318e09b2a28ba79e4c hyg5
retire docs/review-batch2 3d7324a23fe7ea2a4124f10eb0156764122109f4 hyg5
retire docs/review-batch46 81287a8bae367b2a8def371ff28575f214008e4f hyg5
retire docs/review-batch9 add4a9b42bac5ba11607e39a2190c4d45f6959c5 hyg5
retire docs/review-cloud-pg-lows 939fe56de358efa02d10ea1724e43f138298c592 hyg5
retire docs/review-cloud-pg-validate ae9c3998ac3e5ccdb77d27c88187d6520b57a643 hyg5
retire docs/review-cloud-pg-validate-merge 191b2d1d4f0e7ea1874753e480c82e605c8b502b hyg5
retire docs/review-codex-approval-read 875184ceed36dbc0d64adb93b0c7ee40eb488d4a hyg5
retire docs/review-docs-prs fb332327dd9aa7673e00aaa6fea852660db703b5 hyg5
retire docs/review-e3 fb2f7b2d34b6598b84daa0eb3be6a1d2890bbc5a hyg5
retire docs/review-local-sdk-broker 7c4a25dcd297b8066d23abf435b50d5c9300a753 hyg5
retire docs/review-local-sdk-followups 3f1448c62032fc0029abc8a01a671c6499c9a9ed hyg5
retire docs/review-local-sdk-kit 6e227223e3a4bfb7d65ae415d84c0fe0524fe3ad hyg5
retire docs/review-local-sdk-lows2 a3414863d711c4d085f3388fcf69bba3ff5fe6fe hyg5
retire docs/review-local-sdk-verifier 0dd2fd825f61071c8629eafd49d3700375aa648a hyg5
retire docs/review-ls-bundle 7cadf5372ddc5352f76b0499099bd4efee3f8d58 hyg5
retire docs/review-ls-bundle-delta 559c92e917ce5e0c68416e0af03b321a48f69442 hyg5
retire docs/review-lw46 3f2a1cd766e032447d81eed18dce53d906f064c6 hyg5
retire docs/review-lw47 0257b7d6eed0deeda1008478a7114dc2cdf1bdd0 hyg5
retire docs/review-merge-768-772 073215fc264ffb0fdeca970fb6214981fc0b1fc0 hyg5
retire docs/review-merge-773-772 4a5bad67e84508e0161d9918a7e0509dae7fb46b hyg5
retire docs/review-mig-delta 723b7cbccb762cbd99945dc1fd61271ad73f1f4d hyg5
retire docs/review-mig-integration 08861a72b7331c2953f3bedf6a771c8056b76ed9 hyg5
retire docs/review-mig-option-a 7f9ab9bd678e2fbdc2a1613266322c6ce747cd99 hyg5
retire docs/review-nc-d1 0060b9a066eaacb544a9c75801ba8b1c48a80374 hyg5
retire docs/review-nc-s1s3 f10e777d0d192af01fb2be2d2bf958632c62772f hyg5
retire docs/review-noprog-merge b99f3bd8440e2d5daa7d1283236cdaedd8d11b0c hyg5
retire docs/review-pr682 98d15aa3b314a8185dfacaaf66611afb4c1d5d28 hyg5
```

## Group X2 (50 rows; mode hyg5)
```bash
retire docs/review-pr688 115892470bb5fda4c5dcfce75ea696a6a73897f8 hyg5
retire docs/review-pr690 06588e2b48c733f3a704ad868977c7dec3694209 hyg5
retire docs/review-pr751 5dc636ff97f31d6c3089fc8f2631abd8faeed7ec hyg5
retire docs/review-pr751-2 71aad38e974d82a224703fb61f69f6f4d5920ffd hyg5
retire docs/review-pr762-merge-only b044df4049e4196617731267a9a574586721a18b hyg5
retire docs/review-pr763 91c86329062bf6ee118e00c230ed279169bca420 hyg5
retire docs/review-pr768-merge-only 602af3c027f4f5125f7263f89c09b176b971d27a hyg5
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
retire docs/review-tooling-batch-2 931dbde66e50b66bf134967fa743a6375e42b783 hyg5
retire docs/review-ui-mod-wave1 7c1f4983ea142088609fb328d76604ec8b8705de hyg5
retire docs/review-ui-wave2 c266b0c443a15369eeaab481a55dd73ae27da70b hyg5
retire docs/review-ui-wave2-followups df7a529bf18aa08645ae2bc185d7329f799f9f32 hyg5
retire docs/review-v19-v21 89b4e076065c84636a6633a16add0033733ba96c hyg5
retire docs/review-v20-fix3 7666475fe97ab91b3373d61a7d89768c442a914d hyg5
retire docs/review-wave3-2 f7522f8f14c24f392b5902b064ac4109bef95106 hyg5
retire docs/review-wave3-design e0914ba62ed0dde2f804d123ce8bd2c2211a5edd hyg5
retire validation/merge-gate-green 56592af49b7cb589efc6d07baa92f207a17d4b14 hyg5
retire claude/lw-m13-continuation fd72c957fb4297b54f4a88a5c52cd7996bbd2606 hyg5
retire docs/3.13-readiness b93e619e26b53f0c2c34b253093255a69b63c3ac hyg5
retire docs/3.18-readiness 24817689c632b4be89441c21c1b20f8d3a62a0ac hyg5
retire docs/batch-baseline 9a3d5cb8258be964ee24521b489c646a9b8fdc61 hyg5
retire docs/handover-2026-12-13b bc94ec5721e31bd2a5dc6f89b3e8af841d017d7c hyg5
retire docs/p0-1-evidence e2f636754b5c23ef40084703d32f9a096d185f27 hyg5
retire docs/review-0055-r2 f119d89436cc8cb8f392c36b2921dd29139d2939 hyg5
retire docs/review-0055-r3 ddabea437b460782f51ba3e623cdab84b27939db hyg5
retire docs/review-ar002 82e7bb63f3eb74bc2b709b7554f65db016277db5 hyg5
retire docs/review-batch-c5-lows ecf2e0cd96d8493abf9a7f03a2128f1daa53390b hyg5
retire docs/review-batch-int-1 a48fbc6b32b338498bfd891945416d86bc01114e hyg5
retire docs/review-batch-int-1d af9cd52cd974a7a6d6f54e7a3de7c81a10374340 hyg5
retire docs/review-batch-int-2 080b3143ec37e802c3dc0a4d28de72e5dcc0c837 hyg5
retire docs/review-batch-int-2d a5bce856673e595164916fda84aaa6ebbe45957a hyg5
retire docs/review-binary-policy 9ba749106e9c3348a35d678b3756134460901609 hyg5
retire docs/review-broker-b3 ba6137e90791f7c0683604111c29e9715c7647ff hyg5
retire docs/review-broker-b4 cdc74c0399c2e724c70ad3c87f05a901dbcf2fff hyg5
retire docs/review-c1b fa4af58ea8c08bfa5e6c393a908b58edcff12f4f hyg5
retire docs/review-c1b-r2 2448e43eeafcb66e43a49efa239f23339470b935 hyg5
```

## Group X3 (32 rows; mode hyg5)
```bash
retire docs/review-c1b-r3 4bb7bec5cba100dbbd55226c4d4cd1f5e85b998b hyg5
retire docs/review-c5 ad1c97b341590fea209ff8587fba03588e4f7a33 hyg5
retire docs/review-codex-file-import-fixture 56bec7a4d7b65ff025b3e1ad925996f47cfeeb75 hyg5
retire docs/review-console-reliability edf3f9dac6ab566640dbf33774b8fab8c43b52e6 hyg5
retire docs/review-ct2-lows a46696b4bdcf624f135b087c6cdec0fe148105e8 hyg5
retire docs/review-ct2-lows-merge 88951bc42a6912592e34de6a98b38e4a3622d151 hyg5
retire docs/review-handover-final c661de558344d2c88cf709076714b8427e436bdd hyg5
retire docs/review-idn 7ba6a2026a5b04cf26b00aec83bc676bc946afa0 hyg5
retire docs/review-local-direct-push a26882fe16d6177e836262fa019982e76f6f00a1 hyg5
retire docs/review-lows4647 5dbb329d03eb1a18a78db8103c636feed8aa066e hyg5
retire docs/review-lows4647-delta 7d7689bb25006cbfc730eef3da4b0b58cd3999a9 hyg5
retire docs/review-lwm1 85e5cbb34ad0e783d493222c81b85a8adf57dc7a hyg5
retire docs/review-lwm1-integration2 a2476d3521dea8a76307ef4da5433377ff5683db hyg5
retire docs/review-lwm2 9df2c5d0d418e86dafd66fb4f3f2c4e6139afd29 hyg5
retire docs/review-migrations-0072-0075 1ab36e7d5193954ad698b5827e47396f2dad6c0f hyg5
retire docs/review-multi-agent2 077bc5723669ab50f756763f4a21c0c09fe9d55c hyg5
retire docs/review-multi-agent3 aedd283da5cb41148f795cd039b235c019890678 hyg5
retire docs/review-multi-agent4 9928a89ecb2b09daa487d174f81c8712d5520b07 hyg5
retire docs/review-pg-gate-recursive 9e9e6d231c771a0ada8d040d2af8d53ef5291dfa hyg5
retire docs/review-pg-runner3 719f29b8ebc222687ca1ab7b855ca760d220a83f hyg5
retire docs/review-pr775-0f3eb656 2d27f1db9fda303dfa43a4ca1f0586ed28c2596a hyg5
retire docs/review-pr788 71b4779fffba3e442bce8132a5a3292ead97516c hyg5
retire docs/review-pr790-efcee52 0b4bcd3460ed11daa8a3e3d7033b63ae058b6e9a hyg5
retire docs/review-pr792-0d4093a5 8d2070bb7ef3b90cd55e26463948889cdc1b6898 hyg5
retire docs/review-pr795-fcc3cbb0 b9461d41be636358d8cf6be141c0cb6bea1b68b2 hyg5
retire docs/review-pr799 6a7f6d1d440a497a4d21294738df47316d903283 hyg5
retire docs/review-sec005 f8cb8a0f5b507f63956a11c01df0a94b25aefb2e hyg5
retire docs/review-sec005-r2 455b4c59366b45c59fcc95e5e75051eb6bb299d3 hyg5
retire docs/review-shutdown-handover ac88ae3d807cb734a6eb068aae4ca8fa4c1b9e53 hyg5
retire docs/review-sp13 f4e76cc98ea33008141846766a53e8923ff13609 hyg5
retire docs/review-ui-f1-f6 5608953337eab2898d09629578ffb217099ea2cf hyg5
retire docs/review-ui-f1-f6-2 f5ee40ad9d8b38f0665133cdd4ba85f85677a440 hyg5
```

