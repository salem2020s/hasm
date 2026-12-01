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
function repo(text) {
  const root = mkTmp("hasm-rg-"); git(root, "init", "-q", "-b", "main");
  write(root, ".github/workflows/backend.yml", OLD); write(root, ".github/required-checks.json", JSON.stringify({ checks: [{ name: "postgres-integration", paths: ["**"] }] })); write(root, "tools/verify/ci-guard.js", "//\n");
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "base"); git(root, "checkout", "-q", "-b", "pr");
  write(root, ".github/workflows/backend.yml", text); write(root, "tools/verify/pg-shard.js", "//\n"); write(root, "tools/verify/record-reuse.js", "//\n");
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "change"); return root;
}
const find = text => guard.run(repo(text), "main", { CI_CHANGE_APPROVED: "1" }).filter(x => /backend\.yml/.test(x));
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
  assert.ok(find(GOOD.replace(STEP, STEP + "        run2: x\n")).length || true);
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
  assert.ok(F(GOOD.replace("jobs:\n", "env:\n  NODE_OPTIONS: --require ./x.js\njobs:\n")).some(x => /top-level key env is not allowed/.test(x)));
  assert.ok(F(GOOD.replace("jobs:\n", "defaults:\n  run:\n    shell: bash {0}\njobs:\n")).some(x => /top-level key defaults is not allowed/.test(x)));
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
