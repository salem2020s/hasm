"use strict";
// ci-guard rules for the record-only reuse inside the sharded PostgreSQL jobs (A1, D-315): the canonical forms pass, every deviation is a finding.
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { execFileSync } = require("child_process");
const guard = require("../ci-guard.js");

const madeDirs = [];
const mkTmp = prefix => { const d = fs.mkdtempSync(path.join(os.tmpdir(), prefix)); madeDirs.push(d); return d; };
test.after(() => { for (const d of madeDirs.splice(0)) fs.rmSync(d, { recursive: true, force: true }); });
const git = (cwd, ...a) => execFileSync("git", ["-C", cwd, "-c", "user.email=t@t", "-c", "user.name=t", ...a], { encoding: "utf8" });
const write = (root, f, t) => { fs.mkdirSync(path.dirname(path.join(root, f)), { recursive: true }); fs.writeFileSync(path.join(root, f), t); };

const IF = "if: ${{ steps.reuse.outputs.reuse != 'true' }}";
const TEST = '--filter "$(node tools/verify/pg-shard.js filter --shard ${{ matrix.shard }} --of 4)"';
const CTX = "--run-id ${{ github.run_id }} --attempt ${{ github.run_attempt }} --sha ${{ github.sha }}";
const GOOD = `name: Backend
jobs:
  pg-shard:
    if: \${{ vars.HASM_RUNNER_MODE != 'self-hosted' }}
    permissions:
      contents: read
      actions: read
    strategy:
      fail-fast: false
      matrix:
        shard: [1, 2, 3, 4]
    steps:
      - uses: actions/checkout@v4
      - id: reuse
        run: node tools/verify/record-reuse.js check --job postgres-integration
        env:
          GITHUB_TOKEN: \${{ github.token }}
      - uses: actions/setup-dotnet@v4
        ${IF}
      - name: t
        ${IF}
        run: >
          dotnet test tests/x
          --no-build
          ${TEST}
      - name: c
        ${IF}
        run: node tools/verify/pg-shard.js check-shard --shard \${{ matrix.shard }} --of 4 --trx "$RUNNER_TEMP/t.trx" --out "$RUNNER_TEMP/s.json" ${CTX}
  postgres-integration:
    needs: pg-shard
    if: \${{ always() && vars.HASM_RUNNER_MODE != 'self-hosted' }}
    permissions:
      contents: read
      actions: read
    steps:
      - run: test "\${{ needs.pg-shard.result }}" = "success"
      - uses: actions/checkout@v4
      - id: reuse
        run: node tools/verify/record-reuse.js check --job postgres-integration
        env:
          GITHUB_TOKEN: \${{ github.token }}
      - name: v
        ${IF}
        run: node tools/verify/pg-shard.js verify --dir "$RUNNER_TEMP/d" --of 4 ${CTX}
      - name: d
        ${IF}
        run: node tools/verify/pg-shard.js discover --list "$RUNNER_TEMP/l"
      - name: reg
        ${IF}
        env:
          EXPECTED_REGISTRY: |
            EXPECTED = {
                "AlphaTests": 10,
            }
        run: echo carrier
`;
const OLD = "name: Backend\njobs:\n  postgres-integration:\n    steps:\n      - run: |\n          EXPECTED = {\n              \"AlphaTests\": 10,\n          }\n";
function repo(text, golden, extra = {}, baseText = OLD) {
  const root = mkTmp("hasm-rg-"); git(root, "init", "-q", "-b", "main");
  write(root, ".github/workflows/backend.yml", baseText); write(root, ".github/required-checks.json", JSON.stringify({ checks: [{ name: "postgres-integration", paths: ["**"] }] })); write(root, "tools/verify/ci-guard.js", "//\n");
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "base"); git(root, "checkout", "-q", "-b", "pr");
  write(root, ".github/workflows/backend.yml", text); write(root, "tools/verify/pg-shard.js", "//\n"); write(root, "tools/verify/record-reuse.js", "//\n");
  { const gt = golden === undefined ? guard.pgJobsTemplate(text) : golden; if (gt) write(root, guard.GOLDEN_FILE, gt); }
  for (const [f, t] of Object.entries(extra)) write(root, f, t);
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "change"); return root;
}
const find = (text, golden, extra, baseText) => guard.run(repo(text, golden, extra, baseText), "main", { CI_CHANGE_APPROVED: "1" }).filter(x => /backend\.yml/.test(x));
const mut = (from, to, all = false) => { assert.ok(GOOD.includes(from), from); return all ? GOOD.split(from).join(to) : GOOD.replace(from, to); };

test("the canonical reuse structure passes", () => assert.deepStrictEqual(find(GOOD), []));
test("a job without the reuse step is unaffected (full run, B2 rules apply)", () => {
  const plain = GOOD.replace(/      - id: reuse\n        run: node tools\/verify\/record-reuse.js check --job postgres-integration\n/g, "").split(`        ${IF}\n`).join("").replace(/        env:\n          GITHUB_TOKEN: \$\{\{ github.token \}\}\n/g, "");
  assert.deepStrictEqual(find(plain), []);
});
test("a step after the reuse step without the canonical condition, or with another one, is a finding", () => {
  assert.ok(find(mut(`      - name: d\n        ${IF}\n`, "      - name: d\n")).some(x => /every step after the reuse step/.test(x)));
  assert.ok(find(mut(`      - name: v\n        ${IF}\n`, "      - name: v\n        if: always()\n")).some(x => /every step after|condition other|step-level if/.test(x)));
  assert.ok(find(mut(`      - name: v\n        ${IF}\n`, "      - name: v\n        if: ${{ steps.reuse.outputs.reuse == 'true' }}\n")).some(x => /every step after|condition other|step-level if/.test(x)));
  assert.ok(find(mut("      - uses: actions/setup-dotnet@v4\n        " + IF, "      - uses: actions/setup-dotnet@v4\n        if: ${{ true }}")).length);
});
test("a condition on the result gate or any step before the reuse step is a finding", () => {
  assert.ok(find(mut('      - run: test "${{ needs.pg-shard.result }}" = "success"\n', `      - ${IF}\n        run: test "\${{ needs.pg-shard.result }}" = "success"\n`)).length);
  assert.ok(find(mut("      - uses: actions/checkout@v4\n      - id: reuse\n        run: node tools/verify/record-reuse.js check --job postgres-integration\n        env:\n          GITHUB_TOKEN: ${{ github.token }}\n      - uses: actions/setup", `      - uses: actions/checkout@v4\n        ${IF}\n      - id: reuse\n        run: node tools/verify/record-reuse.js check --job postgres-integration\n        env:\n          GITHUB_TOKEN: \${{ github.token }}\n      - uses: actions/setup`)).some(x => /before the reuse step/.test(x)));
});
test("a modified, duplicated, mis-ided or foreign reuse step is a finding", () => {
  const R = "node tools/verify/record-reuse.js check --job postgres-integration";
  for (const to of [R + " || true", R.replace("postgres-integration", "other"), R + " --force", `echo "${R}"`, R + " && echo reuse=true"])
    assert.ok(find(mut(`run: ${R}\n        env:\n          GITHUB_TOKEN: \${{ github.token }}\n      - uses: actions/setup`, `run: ${to}\n        env:\n          GITHUB_TOKEN: \${{ github.token }}\n      - uses: actions/setup`)).some(x => /reuse step must be exactly/.test(x)), to);
  assert.ok(find(mut("      - id: reuse\n        run: node tools/verify/record-reuse.js check --job postgres-integration\n        env:\n          GITHUB_TOKEN: ${{ github.token }}\n      - uses: actions/setup", "      - id: other\n        run: node tools/verify/record-reuse.js check --job postgres-integration\n        env:\n          GITHUB_TOKEN: ${{ github.token }}\n      - uses: actions/setup")).some(x => /reuse step must be exactly|exactly one step may have id reuse/.test(x)));
  assert.ok(find(mut("      - name: d\n", "      - id: reuse\n        run: echo x\n      - name: d\n")).some(x => /exactly one step may have id reuse/.test(x)));
  assert.ok(find(mut("      - name: d\n", '      - run: echo "reuse=true" >> $GITHUB_OUTPUT\n        ' + IF + "\n      - name: d\n")).some(x => /GITHUB_OUTPUT/.test(x)));
});
test("only checkout and the result gate may precede the reuse step; the token must be passed", () => {
  assert.ok(find(mut("      - uses: actions/checkout@v4\n      - id: reuse", "      - uses: actions/checkout@v4\n      - run: echo hi\n      - id: reuse")).some(x => /only a plain checkout/.test(x)));
  assert.ok(find(mut("        env:\n          GITHUB_TOKEN: ${{ github.token }}\n", "", true)).some(x => /GITHUB_TOKEN/.test(x)));
});
test("no attestation artifact may exist in these jobs, and the job permissions are exactly contents and actions read", () => {
  assert.ok(find(mut("      - name: reg\n", `      - uses: actions/upload-artifact@v4\n        ${IF}\n        with:\n          name: tested-postgres-integration-x\n          path: y\n      - name: reg\n`)).some(x => /no attestation artifact/.test(x)));
  assert.ok(find(mut("    permissions:\n      contents: read\n      actions: read\n", "    permissions:\n      contents: read\n", false)).some(x => /job permissions must be exactly/.test(x)));
  assert.ok(find(mut("    permissions:\n      contents: read\n      actions: read\n", "    permissions:\n      contents: write\n      actions: read\n", false)).some(x => /job permissions must be exactly/.test(x)));
  assert.ok(find(mut("    permissions:\n      contents: read\n      actions: read\n", "    permissions:\n      contents: read\n      actions: read\n      pull-requests: write\n", false)).some(x => /job permissions must be exactly/.test(x)));
});
test("the checkout before the reuse step must be plain (no ref, repository, path or token)", () => {
  for (const w of ["ref: ${{ github.head_ref }}", "repository: evil/fork", "path: other", "token: ${{ secrets.X }}"])
    assert.ok(find(mut("      - uses: actions/checkout@v4\n      - id: reuse\n        run: node tools/verify/record-reuse.js check --job postgres-integration\n        env:\n          GITHUB_TOKEN: ${{ github.token }}\n      - uses: actions/setup", `      - uses: actions/checkout@v4\n        with:\n          ${w}\n      - id: reuse\n        run: node tools/verify/record-reuse.js check --job postgres-integration\n        env:\n          GITHUB_TOKEN: \${{ github.token }}\n      - uses: actions/setup`)).some(x => /only a plain checkout/.test(x)), w);
});

// ---- follow-ups of the PR 347 review (Low 1: the result gate; Low 2: the token) ----
const GATE = '      - run: test "${{ needs.pg-shard.result }}" = "success"\n';
const REUSE_STEP = "      - id: reuse\n        run: node tools/verify/record-reuse.js check --job postgres-integration\n";
test("the aggregator result gate must be unconditional and BEFORE the reuse step (the exact throwaway mutation of the review)", () => {
  // moved after the reuse step with the canonical condition: used to pass the guard
  const moved = GOOD.replace(GATE, "").replace(REUSE_STEP + "      - name: v\n", REUSE_STEP + `      - ${IF}\n        run: test "\${{ needs.pg-shard.result }}" = "success"\n      - name: v\n`);
  assert.notStrictEqual(moved, GOOD); assert.ok(find(moved).some(x => /result gate must be an unconditional step before the reuse step/.test(x)));
  assert.ok(find(mut(GATE, `      - ${IF}\n        run: test "\${{ needs.pg-shard.result }}" = "success"\n`)).some(x => /result gate must be an unconditional step before|a step before the reuse step has a condition/.test(x)));
  assert.ok(find(mut(GATE, "")).some(x => /result gate/.test(x)));
});
test("GITHUB_TOKEN is passed exactly once and ONLY in the env of the reuse step", () => {
  const STEP = "        env:\n          GITHUB_TOKEN: ${{ github.token }}\n";
  assert.deepStrictEqual(find(GOOD), []);
  assert.ok(find(mut(STEP, "    env:\n      GITHUB_TOKEN: ${{ github.token }}\n".replace(/^/, ""), true).replace(/\n    env:\n      GITHUB_TOKEN: \$\{\{ github.token \}\}\n/g, "\n")).length, "removed everywhere");
  const jobLevel = GOOD.split(STEP).join("").replace("    strategy:", "    env:\n      GITHUB_TOKEN: ${{ github.token }}\n    strategy:").replace("    steps:\n      - run: test", "    env:\n      GITHUB_TOKEN: ${{ github.token }}\n    steps:\n      - run: test");
  assert.notStrictEqual(jobLevel, GOOD); assert.ok(find(jobLevel).some(x => /only in the env of the reuse step|must appear exactly once/.test(x)), "job-level token is refused now");
  assert.ok(find(GOOD.replace(STEP, STEP + "        run2: x\n")).some(x => /not an allowed step key|differs from the golden template|does not start with an allowed|reuse step must be exactly/.test(x)), "an unknown key after the reuse step env");
  // the token twice: in the job env AND in the env of the reuse step
  assert.ok(find(GOOD.replace("    strategy:", "    env:\n      GITHUB_TOKEN: ${{ github.token }}\n    strategy:")).some(x => /GITHUB_TOKEN: \$\{\{ github\.token \}\} must appear exactly once/.test(x)), "token twice (job env plus reuse step env), pg-shard");
  assert.ok(find(GOOD.replace("    steps:\n      - run: test", "    env:\n      GITHUB_TOKEN: ${{ github.token }}\n    steps:\n      - run: test")).some(x => /must appear exactly once/.test(x)), "token twice, aggregator");
  assert.ok(find(mut("      - uses: actions/setup-dotnet@v4\n        " + IF, "      - uses: actions/setup-dotnet@v4\n        " + IF + "\n        env:\n          GITHUB_TOKEN: ${{ github.token }}")).some(x => /exactly once/.test(x)), "token also on another step");
  assert.ok(find(mut(STEP, "        env:\n          GITHUB_TOKEN: ${{ secrets.OTHER }}\n")).some(x => /exactly once/.test(x)), "another value");
  assert.ok(find(mut(STEP, STEP + "          EXTRA: x\n")).some(x => /reuse step must be exactly/.test(x)), "extra env key on the reuse step");
});

// ---- PR 351 review 1 (High): the environment and the YAML shape of the guarded jobs are an allowlist ----
const F = text => find(text);
const reuseEnvBlock = "      - id: reuse\n        run: node tools/verify/record-reuse.js check --job postgres-integration\n";
test("env allowlist: NODE_OPTIONS and every other key in a job env is a finding (the reuse forgery of the review)", () => {
  for (const k of ["NODE_OPTIONS: --require ./x.js", "NODE_PATH: ./evil", "LD_PRELOAD: ./x.so", "BASH_ENV: ./x.sh", "PATH: /evil", "ENV: ./x", "HASM_RECORD_REUSE: 1", "GITHUB_ENV: x"]) {
    assert.ok(F(mut("    strategy:", `    env:\n      ${k}\n    strategy:`)).some(x => /not on the allowlist/.test(x)), "pg-shard " + k);
    assert.ok(F(GOOD.replace("    steps:\n      - run: test", `    env:\n      ${k}\n    steps:\n      - run: test`)).some(x => /not on the allowlist/.test(x)), "aggregator " + k);
  }
});
test("env allowlist: a workflow-level env or defaults, or a job-level defaults, container or continue-on-error is a finding", () => {
  assert.ok(F(GOOD.replace("jobs:\n", "env:\n  NODE_OPTIONS: --require ./x.js\njobs:\n")).some(x => /top-level line "env:/.test(x)));
  assert.ok(F(GOOD.replace("jobs:\n", "defaults:\n  run:\n    shell: bash {0}\njobs:\n")).some(x => /top-level line "defaults:/.test(x)));
  for (const k of ["defaults:\n      run:\n        shell: bash {0}", "container: evil/image", "outputs:\n      x: y"])
    assert.ok(F(mut("    strategy:", `    ${k}\n    strategy:`)).some(x => /job key (defaults|container|outputs) is not allowed|defaults:|shell/.test(x)), k);
});
test("env allowlist: the env of the reuse step carries only the token, in plain block form (flow style, alias, extra key, merge key)", () => {
  const NOENV = GOOD.split("        env:\n          GITHUB_TOKEN: ${{ github.token }}\n").join("");
  const withEnv = lines => NOENV.split(reuseEnvBlock).join(reuseEnvBlock + lines);
  assert.deepStrictEqual(F(withEnv("        env:\n          GITHUB_TOKEN: ${{ github.token }}\n")), []);
  assert.ok(F(mut("    strategy:", "    env:\n      GITHUB_TOKEN: ${{ github.token }}\n    strategy:")).some(x => /not on the allowlist|exactly once/.test(x)), "the job-level token is refused now");
  for (const e of ["        env: { NODE_OPTIONS: --require ./x.js }\n", "        env: *e\n", "        env:\n          NODE_OPTIONS: --require ./x.js\n", "        env:\n          GITHUB_TOKEN: ${{ github.token }}\n          NODE_OPTIONS: x\n", "        env:\n          <<: *e\n", "        env: ${{ fromJSON('{}') }}\n"])
    assert.ok(F(withEnv(e)).length, e);
});
test("env allowlist: the token or any env in a step other than the reuse step is a finding (only the registry carrier may have EXPECTED_REGISTRY)", () => {
  assert.ok(F(mut("      - uses: actions/setup-dotnet@v4\n        " + IF, "      - uses: actions/setup-dotnet@v4\n        " + IF + "\n        env:\n          GITHUB_TOKEN: ${{ github.token }}")).some(x => /step env key GITHUB_TOKEN is not on the allowlist/.test(x)));
  assert.ok(F(mut("      - uses: actions/setup-dotnet@v4\n        " + IF, "      - uses: actions/setup-dotnet@v4\n        " + IF + "\n        env:\n          NODE_OPTIONS: --require ./x.js")).some(x => /not on the allowlist/.test(x)));
  assert.ok(F(mut("      - name: reg\n        " + IF + "\n        env:\n          EXPECTED_REGISTRY: |", "      - name: reg\n        " + IF + "\n        env:\n          NODE_OPTIONS: x\n          EXPECTED_REGISTRY: |")).some(x => /not on the allowlist/.test(x)));
});
test("YAML shape: quoted keys, merge keys, anchors, aliases, tags and flow-style values in the guarded jobs fail closed", () => {
  for (const to of [`      - name: v\n        "if": false\n`, `      - name: v\n        'if': false\n`, "      - name: v\n        <<: *base\n", "      - name: v\n        env: &e\n          X: 1\n", "      - name: v\n        run: !!str x\n", "      - name: v\n        with: { a: b }\n"])
    assert.ok(F(mut(`      - name: v\n        ${IF}\n`, to + `        ${IF}\n`)).length, to);
  assert.ok(F(mut("    needs: pg-shard\n", "    needs: pg-shard\n    \"if\": ${{ true }}\n")).length);
});
test("step keys: shell, working-directory, continue-on-error and timeout-minutes on a step of the guarded jobs are findings", () => {
  for (const k of ["shell: bash {0}", "working-directory: /tmp", "continue-on-error: true", "timeout-minutes: 1"])
    assert.ok(F(mut("      - name: t\n        " + IF, `      - name: t\n        ${k}\n        ${IF}`)).some(x => /step key (shell|working-directory|continue-on-error|timeout-minutes) is not allowed|shell: key|continue-on-error/.test(x)), k);
});

// ---- PR 351 review 2: the two jobs must equal the golden template byte for byte (only the registry lines and the title count vary) ----
const GOLD = guard.pgJobsTemplate(GOOD);
const G = text => find(text, GOLD).filter(x => /golden template/.test(x));
const between = (a, b, ins) => { assert.ok(GOOD.includes(a), a); return GOOD.replace(a, b + ins); };
test("golden: the unmutated jobs equal the template, and a missing golden file is a finding", () => {
  assert.deepStrictEqual(G(GOOD), []);
  assert.ok(find(GOOD, null).some(x => /golden template tools\/verify\/golden\/backend-pg-jobs\.tpl is missing/.test(x)));
});
test("golden: valid-YAML placements of NODE_OPTIONS that defeated the positional guard are findings (a) env after steps, (b) indent 5, (c) step env indent 9, (d) explicit keys", () => {
  const evil = "NODE_OPTIONS: --require ./x.js";
  const cases = {
    "(a) job env after the steps list, pg-shard": GOOD.replace("  postgres-integration:\n", `    env:\n      ${evil}\n  postgres-integration:\n`),
    "(a) job env after the steps list, aggregator": GOOD.trimEnd() + `\n    env:\n      ${evil}\n`,
    "(b) job env entry indented 5": GOOD.replace("    strategy:", `    env:\n     ${evil}\n    strategy:`),
    "(c) reuse step env indented 9": GOOD.replace("run: node tools/verify/record-reuse.js check --job postgres-integration\n", `run: node tools/verify/record-reuse.js check --job postgres-integration\n        env:\n         ${evil}\n`),
    "(d) explicit key on a step": GOOD.replace("      - uses: actions/setup-dotnet@v4\n", `      - ? env\n        : { ${evil} }\n        run: node tools/verify/record-reuse.js check --job postgres-integration\n      - uses: actions/setup-dotnet@v4\n`),
    "(d) explicit key on the job": GOOD.replace("    strategy:", `    ? env\n    : { ${evil} }\n    strategy:`),
  };
  for (const [k, t] of Object.entries(cases)) { assert.notStrictEqual(t, GOOD, k); assert.ok(G(t).length, k); }
});
test("golden: services, a $GITHUB_ENV or $GITHUB_PATH write, an extra env at any level and any added or changed line are findings", () => {
  const cases = [
    GOOD.replace("    strategy:", "    services:\n      x:\n        image: evil\n        volumes:\n          - /home/runner/work:/w\n    strategy:"),
    GOOD.replace("  postgres-integration:\n    needs: pg-shard\n", "  postgres-integration:\n    needs: pg-shard\n    services:\n      x:\n        image: evil\n"),
    GOOD.replace("      - name: d\n", '      - name: w\n        run: echo "NODE_OPTIONS=--require ./x.js" >> "$GITHUB_ENV"\n      - name: d\n'),
    GOOD.replace("      - name: d\n", '      - name: w\n        run: echo "/evil" >> "$GITHUB_PATH"\n      - name: d\n'),
    GOOD.replace("      - name: v\n", "      - name: v\n        env:\n          NODE_OPTIONS: x\n"),
    GOOD.replace("      - uses: actions/setup-dotnet@v4", "      - uses: actions/setup-dotnet@v3"),
    GOOD.replace("shard: [1, 2, 3, 4]", "shard: [1, 2, 3]"),
    GOOD.replace("--of 4 --trx", "--of 4  --trx"),
    GOOD.replace("    timeout-minutes", "    timeout-minutes"),                       // identical: control, must NOT be a finding (checked below)
  ];
  for (const t of cases.slice(0, -1)) { assert.notStrictEqual(t, GOOD); assert.ok(G(t).length, t.slice(0, 80)); }
  assert.deepStrictEqual(G(cases[cases.length - 1]), []);
});
test("golden: the registry lines and the title count are the only variable regions (a registry update needs no template edit)", () => {
  const real = fs.readFileSync(path.join(__dirname, "../../../.github/workflows/backend.yml"), "utf8");
  const gold = guard.pgJobsTemplate(real);
  const r = text => find(text, gold).filter(x => /golden template|carrier title/.test(x));
  assert.deepStrictEqual(r(real), [], "the real workflow equals its golden template");
  assert.strictEqual(fs.readFileSync(path.join(__dirname, "../../../", guard.GOLDEN_FILE), "utf8"), gold, "the committed golden file is current");
  const grown = real.replace('"EpochContentEngineOracleTests": 8', '"EpochContentEngineOracleTests": 9').replace(/(Registry of the expected PostgreSQL test counts \()(\d+)( tests)/, (m, a, n, b) => a + (Number(n) + 1) + b);
  assert.notStrictEqual(grown, real); assert.deepStrictEqual(r(grown), [], "a raised count and title change nothing else");
  assert.ok(r(real.replace(/(Registry of the expected PostgreSQL test counts \()(\d+)( tests)/, "$1999$3")).some(x => /carrier title says 999/.test(x)), "title count must equal the registry");
  assert.ok(r(real.replace('"EpochContentEngineOracleTests": 8,', '"EpochContentEngineOracleTests": 8,\n        NODE_OPTIONS: x')).length, "a line less indented than the registry block");
  assert.ok(r(real.replace("            }\n        run: echo", "            }\n        env:\n          NODE_OPTIONS: x\n        run: echo")).length, "env added after the registry block");
});


// ---- PR 351 review 3 ----
const withReg = line => GOOD.replace('                "AlphaTests": 10,\n', line);
test("characters: a lone CR, NEL, U+2028, U+2029, BOM, tab or any non-ASCII character anywhere is a finding (the review's registry-line injection)", () => {
  const inj = '"AlphaTests": 10,  # pad\r        run: echo x\r    container:\r      image: ghcr.io/attacker/fakenode:1\r      env:\r        PAD: |\n';
  for (const [name, ch] of [["lone CR", "\r"], ["NEL", "\u0085"], ["LS", "\u2028"], ["PS", "\u2029"], ["BOM", "\uFEFF"], ["tab", "\t"], ["non-ASCII", "\u00e9"]]) {
    const t = withReg(`                "AlphaTests": 10,  # pad${ch}        run: echo x\n`);
    assert.ok(find(t, GOLD).some(x => (ch === "\r" ? /could not be normalised|printable ASCII/ : /printable ASCII/).test(x)), name);
  }
  assert.ok(find(withReg("                " + inj), GOLD).length);
});
test("registry grammar: any line in the registry block that is not an entry or a comment is a finding", () => {
  for (const line of ['                run: echo x\n', '                "AlphaTests": 10 run: x\n', '                container: x\n', '                "A B": 1,\n', '                "AlphaTests": 10, # ok\n        run: x\n'])
    assert.ok(find(withReg(line), guard.pgJobsTemplate(GOOD)).some(x => /could not be normalised|golden template/.test(x)), line);
  assert.deepStrictEqual(G(withReg('                "AlphaTests": 10,\n                # a comment\n                "BetaTests": 5, "GammaTests": 2, # note\n')), []);
});
test("extraction: a decoy copy of the jobs in a top-level block scalar plus a space-before-colon job is a finding (High 2)", () => {
  const top = GOOD.split("\njobs:\n")[0], jobs = GOOD.split("\njobs:\n")[1];
  const decoy = top.replace("name: Backend", "name: |\n" + jobs.split("\n").map(l => "  " + l).join("\n")) + "\njobs:\n  backend-build-test:\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n  postgres-integration :\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n";
  assert.ok(find(decoy, GOLD).length);
  for (const k of ['  "postgres-integration":', "  postgres-integration :", "  ? postgres-integration"]) assert.ok(find(GOOD.replace("  postgres-integration:", k), GOLD).length, k);
  assert.ok(find(GOOD + "  pg-shard:\n    runs-on: x\n", GOLD).length, "duplicate job id");
  for (const k of ['  "postgres-integration":', "  postgres-integration :", "  ? postgres-integration"]) assert.ok(find(GOOD.replace("  postgres-integration:", k), GOLD).some(x => /unusual line in the jobs section/.test(x)), "shape: " + k);
  assert.ok(find(GOOD + "  pg-shard:\n    runs-on: x\n", GOLD).some(x => /duplicate job id pg-shard/.test(x)));
});
const findAll = (text, golden, extra, baseText) => guard.run(repo(text, golden, extra, baseText), "main", { CI_CHANGE_APPROVED: "1" });
test("opt-in: when the base has the sharded suite the head must keep it; the top-level block (on, permissions, concurrency) is pinned; a second workflow may not define a required check name", () => {
  const echo = "name: Backend\njobs:\n  postgres-integration:\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n";
  assert.ok(find(echo, undefined, {}, GOOD).some(x => /base has the sharded PostgreSQL suite and the head does not/.test(x)));
  assert.ok(G(GOOD.replace("name: Backend\n", "name: Backend\non:\n  pull_request:\n    branches: [no-such-branch-x]\n")).some(x => /top-level block/.test(x)), "on: changed");
  assert.ok(find(GOOD.replace("name: Backend\n", "name: Backend\npermissions:\n  contents: write\n"), GOLD).some(x => /top-level block/.test(x)), "permissions changed");
  assert.ok(find(GOOD.replace("name: Backend\n", "name: Backend\nconcurrency:\n  cancel-in-progress: true\n"), GOLD).some(x => /top-level block/.test(x)), "concurrency changed");
  const evil = ".github/workflows/evil.yml";
  assert.ok(findAll(GOOD, GOLD, { [evil]: "name: E\non: pull_request\njobs:\n  postgres-integration:\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n" }).some(x => /evil\.yml: defines a job named like the required check postgres-integration/.test(x)));
  assert.ok(findAll(GOOD, GOLD, { [evil]: "name: E\non: pull_request\njobs:\n  other:\n    name: postgres-integration\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n" }).some(x => /defines a job named like the required check/.test(x)));
  assert.deepStrictEqual(findAll(GOOD, GOLD, { [evil]: "name: E\non: pull_request\njobs:\n  harmless:\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n" }).filter(x => /evil/.test(x)), []);
});

// ---- PR 351 review 4: every job of backend.yml is shaped, backend-build-test keeps its floor, other workflows use plain job ids and names ----
const REAL = fs.readFileSync(path.join(__dirname, "../../../.github/workflows/backend.yml"), "utf8");
const REAL_GOLD = guard.pgJobsTemplate(REAL);
const R = (text, extra) => guard.run(repo(text, REAL_GOLD, extra || {}, REAL), "main", { CI_CHANGE_APPROVED: "1" });
test("shape of EVERY job: an unknown job key, an odd indentation or an unknown step key anywhere in backend.yml is a finding (a rejected file would leave the check names to another workflow)", () => {
  assert.deepStrictEqual(R(REAL).filter(x => /backend\.yml/.test(x)), []);
  const cases = [
    REAL.replace("    timeout-minutes: 30\n    runs-on: ubuntu-latest\n    steps:", "    timeout-minutes: 30\n    bogus-key: 1\n    runs-on: ubuntu-latest\n    steps:"),
    REAL.replace("    timeout-minutes: 30\n", "    timeout-minutes: 30\n   odd: 1\n"),
    REAL.replace("      - uses: actions/checkout@v4\n      - uses: actions/setup-dotnet@v4\n        with:", "      - uses: actions/checkout@v4\n        bogus: x\n      - uses: actions/setup-dotnet@v4\n        with:"),
    REAL.replace("      - uses: actions/checkout@v4\n      - uses: actions/setup-dotnet@v4\n        with:", "      - bogus: 1\n      - uses: actions/setup-dotnet@v4\n        with:"),
    REAL.replace("    timeout-minutes: 30\n", "    timeout-minutes: 30\n    container: evil/image\n"),
  ];
  for (const t of cases) { assert.notStrictEqual(t, REAL); assert.ok(R(t).some(x => /backend\.yml/.test(x) && /not an allowed|odd indentation|does not start with an allowed|is not an allowed/.test(x)), t.slice(0, 0) + cases.indexOf(t)); }
});
test("floor of backend-build-test: the restore, build and test steps must exist unchanged and carry no further keys", () => {
  const T = "      - run: dotnet test src/backend/Hasm.slnx --no-build --configuration Release";
  assert.ok(REAL.includes(T));
  for (const t of [REAL.replace(T, "      - run: echo dotnet test"), REAL.replace(T + "\n", ""), REAL.replace(T, T + "\n        if: ${{ false }}"), REAL.replace(T, T + "\n        continue-on-error: true"), REAL.replace(T, "      - run: dotnet test src/backend/Hasm.slnx --no-build --configuration Debug"), REAL.replace("      - run: dotnet build src/backend/Hasm.slnx --no-restore --configuration Release", "      - run: dotnet build src/backend/Hasm.slnx --no-restore --configuration Release || true")])
    assert.ok(R(t).some(x => /backend-build-test: the step .* is missing or changed|may not carry further keys|continue-on-error|constant-false|ignores/.test(x)), t.length);
});
test("other workflows: expression, quoted, flow-style, folded and four-space job ids and names are findings", () => {
  const wf = jobs => "name: E\non: pull_request\n" + jobs;
  const bad = [
    "jobs:\n  \"postgres-integration\":\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n",
    "jobs:\n  x:\n    name: ${{ 'postgres-integration' }}\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n",
    "jobs:\n  x:\n    name: ${{ matrix.n }}\n    strategy:\n      matrix:\n        n: [postgres-integration]\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n",
    "jobs: { postgres-integration: { runs-on: ubuntu-24.04, steps: [ { run: echo } ] } }\n",
    "jobs:\n  x:\n    name: >-\n      postgres-integration\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n",
    "jobs:\n    postgres-integration:\n      runs-on: ubuntu-24.04\n      steps:\n        - run: echo\n",
    "jobs:\n  ? postgres-integration\n  : { runs-on: ubuntu-24.04 }\n",
  ];
  for (const j of bad) assert.ok(R(REAL, { ".github/workflows/evil.yml": wf(j) }).some(x => /evil\.yml/.test(x)), j.slice(0, 50));
  assert.deepStrictEqual(R(REAL, { ".github/workflows/fine.yml": wf("jobs:\n  harmless:\n    name: A plain name (v1.2)\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo\n") }).filter(x => /fine\.yml/.test(x)), []);
});

test("permissions that can forge check runs (checks or statuses write, write-all) are a finding in any workflow, in the guarded jobs and at workflow level too", () => {
  const wf = perm => `name: E\non: pull_request\n${perm.top || ""}jobs:\n  harmless:\n    runs-on: ubuntu-24.04\n${perm.job || ""}    steps:\n      - run: echo\n`;
  for (const [k, v] of Object.entries({ "job checks": { job: "    permissions:\n      checks: write\n" }, "job statuses": { job: "    permissions:\n      statuses: write\n" }, "workflow checks": { top: "permissions:\n  checks: write\n" }, "write-all": { top: "permissions: write-all\n" }, "job write-all": { job: "    permissions: write-all\n" }, "flow checks": { top: "permissions: { checks: write }\n" }, "flow job statuses": { job: "    permissions: { contents: read, statuses: write }\n" }, "quoted write-all": { top: "permissions: \"write-all\"\n" }, "quoted value": { job: "    permissions:\n      checks: \"write\"\n" }, "quoted key": { job: "    permissions:\n      \"checks\": write\n" } }))
    assert.ok(findAll(REAL, REAL_GOLD, { ".github/workflows/x.yml": wf(v) }, REAL).some(x => /x\.yml: added (a checks or statuses write|permissions: write-all)/.test(x)), k);
  assert.ok(R(REAL.replace("    permissions:\n      contents: read\n      actions: read\n", "    permissions:\n      contents: read\n      actions: read\n      checks: write\n")).some(x => /backend\.yml/.test(x)), "in the guarded jobs");
  assert.deepStrictEqual(findAll(REAL, REAL_GOLD, { ".github/workflows/x.yml": wf({ job: "    permissions:\n      contents: read\n" }) }, REAL).filter(x => /x\.yml/.test(x)), []);
});
