#### top
name: Backend
on:
  push:
    branches: [main]
  pull_request:
    branches: [main]
    paths: ["src/backend/**", "tests/**", ".github/workflows/backend.yml", ".github/workflows/backend-selfhosted.yml"]
permissions:
  contents: read
concurrency:
  group: backend-${{ github.event_name == 'pull_request' && github.ref || github.run_id }}
  cancel-in-progress: ${{ github.event_name == 'pull_request' }}
#### pg-shard
  pg-shard:
    if: ${{ vars.HASM_RUNNER_MODE != 'self-hosted' }}
    # Real PostgreSQL integration tests against an ephemeral service container (destroyed with the job).
    # Nothing here touches production or customer data; see docs/DEVELOPMENT.md.
    runs-on: ubuntu-24.04
    permissions:
      contents: read
      actions: read
    # Shard job of the PostgreSQL integration suite (docs/CI-OPTIMIZATION-PROPOSAL.md section 4, D-315): four shards, each with its OWN disposable service container; the required check postgres-integration is the aggregator job below.
    timeout-minutes: 45
    strategy:
      fail-fast: false
      matrix:
        shard: [1, 2, 3, 4]
    services:
      postgres:
        image: postgres:16
        env:
          # Throwaway bootstrap superuser of an ephemeral, job-local container; used only to create the
          # restricted test role below. Not a real secret and unreachable outside this runner.
          POSTGRES_USER: ci_bootstrap
          POSTGRES_PASSWORD: ci-bootstrap-throwaway
          # Without this the image creates a database named after POSTGRES_USER (ci_bootstrap), which the cluster-identity gate
          # correctly refuses as a non-test database. The bootstrap database carries the disposable test prefix instead.
          POSTGRES_DB: hasm_test_bootstrap
        ports:
          - 5432:5432
        options: >-
          --health-cmd "pg_isready -U ci_bootstrap"
          --health-interval 5s
          --health-timeout 5s
          --health-retries 10
    env:
      HASM_REQUIRE_PG_TESTS: "1"                                      # a closed gate FAILS, never skips
      HASM_REQUIRE_PG_ROLE_TESTS: "1"                                 # same for the tests that need real distinct PostgreSQL login roles
      HASM_TEST_PG_DISPOSABLE: yes-this-server-is-disposable           # explicit disposable-server acknowledgement
    steps:
      - uses: actions/checkout@v4
      - id: reuse
        run: node tools/verify/record-reuse.js check --job postgres-integration
        env:
          GITHUB_TOKEN: ${{ github.token }}
      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 10.0.x

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: Create restricted test-only database roles
        run: |
          set -euo pipefail
          psql --version
          TEST_PW="$(openssl rand -hex 24)"
          ROLE_PW="$(openssl rand -hex 24)"
          echo "::add-mask::${TEST_PW}"
          echo "::add-mask::${ROLE_PW}"
          # hasm_test_admin: the ordinary test account. Minimum privileges to create/drop its own temporary databases: no superuser, role, or replication rights.
          # hasm_test_roleadmin: used ONLY by the per-company runtime-role tests (Phase 3.1A-1) to create and drop the login roles those tests need.
          # It holds CREATEROLE but is not a superuser and cannot create databases; it exists only in this job-local, disposable service.
          PGPASSWORD=ci-bootstrap-throwaway psql -h localhost -U ci_bootstrap -d postgres -v ON_ERROR_STOP=1 -v pw="${TEST_PW}" -v rpw="${ROLE_PW}" <<'SQL'
          CREATE ROLE hasm_test_admin LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION PASSWORD :'pw';
          CREATE ROLE hasm_test_roleadmin LOGIN CREATEROLE NOSUPERUSER NOCREATEDB NOREPLICATION PASSWORD :'rpw';
          SQL
          # Cluster identity marker: the integration-test gate requires the server to prove it is this disposable service
          # (marker database + per-run secret fingerprint), in addition to the loopback/acknowledgement checks.
          FINGERPRINT="$(openssl rand -hex 32)"
          echo "::add-mask::${FINGERPRINT}"
          PGPASSWORD=ci-bootstrap-throwaway psql -h localhost -U ci_bootstrap -d postgres -v ON_ERROR_STOP=1 -c "CREATE DATABASE hasm_test_cluster_identity"
          PGPASSWORD=ci-bootstrap-throwaway psql -h localhost -U ci_bootstrap -d hasm_test_cluster_identity -v ON_ERROR_STOP=1 -v fp="${FINGERPRINT}" <<'SQL'
          CREATE TABLE cluster_identity(fingerprint text NOT NULL, purpose text NOT NULL);
          INSERT INTO cluster_identity VALUES (:'fp', 'hasm-disposable-test-cluster');
          REVOKE ALL ON cluster_identity FROM PUBLIC;
          GRANT SELECT ON cluster_identity TO hasm_test_admin, hasm_test_roleadmin;
          SQL
          echo "HASM_TEST_PG_CLUSTER_FINGERPRINT=${FINGERPRINT}" >> "$GITHUB_ENV"
          # Fail-fast inventory assertion: exactly the built-in databases, the bootstrap database and the identity marker may exist.
          INVENTORY="$(PGPASSWORD=ci-bootstrap-throwaway psql -h localhost -U ci_bootstrap -d postgres -At -c "SELECT datname FROM pg_database ORDER BY 1" | tr '\n' ' ')"
          echo "Database inventory before tests: ${INVENTORY}"
          [ "${INVENTORY}" = "hasm_test_bootstrap hasm_test_cluster_identity postgres template0 template1 " ] || { echo "::error::Unexpected database inventory in the disposable CI service"; exit 1; }
          # The container has no TLS; non-TLS is confined to this disposable loopback service (see DEVELOPMENT.md).
          echo "HASM_TEST_PG_ADMIN_CONNECTION=Host=localhost;Port=5432;Username=hasm_test_admin;Password=${TEST_PW};Database=postgres;SSL Mode=Disable" >> "$GITHUB_ENV"
          echo "HASM_TEST_PG_ROLE_ADMIN_CONNECTION=Host=localhost;Port=5432;Username=hasm_test_roleadmin;Password=${ROLE_PW};Database=postgres;SSL Mode=Disable" >> "$GITHUB_ENV"

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: PostgreSQL client tools match the server major version (restore drill)
        run: |
          set -euo pipefail
          SERVER_MAJOR="$(PGPASSWORD=ci-bootstrap-throwaway psql -h localhost -U ci_bootstrap -d postgres -At -c "SHOW server_version_num" | cut -c1-2)"
          for tool in pg_dump pg_restore; do
            CLIENT_MAJOR="$("${tool}" --version | grep -oE '[0-9]+' | head -1)"
            echo "${tool} major ${CLIENT_MAJOR}, server major ${SERVER_MAJOR}"
            [ "${CLIENT_MAJOR}" = "${SERVER_MAJOR}" ] || { echo "::error::${tool} major version does not match the server (the restore drill needs matching tools)"; exit 1; }
          done

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        run: dotnet restore src/backend/Hasm.slnx
      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        run: dotnet build src/backend/Hasm.slnx --no-restore --configuration Release

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: Run this shard's PostgreSQL integration tests
        run: >
          dotnet test tests/integration/Hasm.Database.IntegrationTests
          --no-build --configuration Release
          --filter "$(node tools/verify/pg-shard.js filter --shard ${{ matrix.shard }} --of 4)"
          --logger "trx;LogFileName=pg-integration.trx"
          --results-directory "$RUNNER_TEMP/trx"

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: Verify this shard executed exactly its registered classes and counts, all passed
        run: node tools/verify/pg-shard.js check-shard --shard ${{ matrix.shard }} --of 4 --trx "$RUNNER_TEMP/trx/pg-integration.trx" --out "$RUNNER_TEMP/shardout/summary.json" --run-id ${{ github.run_id }} --attempt ${{ github.run_attempt }} --sha ${{ github.sha }}

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: Stage this shard's result files
        run: |
          set -euo pipefail
          mkdir -p "$RUNNER_TEMP/stage"
          cp "$RUNNER_TEMP/shardout/summary.json" "$RUNNER_TEMP/stage/shard-${{ matrix.shard }}.json"
          cp "$RUNNER_TEMP/trx/pg-integration.trx" "$RUNNER_TEMP/stage/shard-${{ matrix.shard }}.trx"

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: Upload this shard's result files
        uses: actions/upload-artifact@v4
        with:
          name: shardres-${{ matrix.shard }}-attempt-${{ github.run_attempt }}
          path: ${{ runner.temp }}/stage
          if-no-files-found: error
          retention-days: 7

  # Required check name postgres-integration (unchanged, see .github/required-checks.json): the aggregator of the four shards. It fails unless every shard
  # succeeded, recomputes class names, counts and outcomes from the raw TRX files of the CURRENT run (never trusting the shard summaries alone) and runs a
  # whole-assembly discovery so that a test class missing from the registry or outside the shard filters cannot pass silently.
#### postgres-integration
  postgres-integration:
    needs: pg-shard
    if: ${{ always() && vars.HASM_RUNNER_MODE != 'self-hosted' }}
    runs-on: ubuntu-24.04
    permissions:
      contents: read
      actions: read
    timeout-minutes: 20
    steps:
      - run: test "${{ needs.pg-shard.result }}" = "success"

      - uses: actions/checkout@v4
      - id: reuse
        run: node tools/verify/record-reuse.js check --job postgres-integration
        env:
          GITHUB_TOKEN: ${{ github.token }}
      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 10.0.x

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: Download the result files of all shards of this attempt
        uses: actions/download-artifact@v4
        with:
          pattern: shardres-*-attempt-${{ github.run_attempt }}
          path: ${{ runner.temp }}/shards
          merge-multiple: true

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: Verify all shards (every registered class exactly once, exact counts, all passed)
        run: node tools/verify/pg-shard.js verify --dir "$RUNNER_TEMP/shards" --of 4 --run-id ${{ github.run_id }} --attempt ${{ github.run_attempt }} --sha ${{ github.sha }}

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        run: dotnet restore tests/integration/Hasm.Database.IntegrationTests
      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        run: dotnet build tests/integration/Hasm.Database.IntegrationTests --no-restore --configuration Release
      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: List every test of the integration assembly
        run: dotnet test tests/integration/Hasm.Database.IntegrationTests --no-build --configuration Release --list-tests > "$RUNNER_TEMP/tests.list"

      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: Whole-assembly discovery equals the registry
        run: node tools/verify/pg-shard.js discover --list "$RUNNER_TEMP/tests.list"


      - if: ${{ steps.reuse.outputs.reuse != 'true' }}
        name: Registry of the expected PostgreSQL test counts ({{COUNT}} tests, checked per class by the gates above)
        # Exact expected count per PostgreSQL test class (theory cases counted individually). A new PostgreSQL test class MUST be added here, so a skipped, missing or unregistered test fails the job.
        # This is the single registry of both runner modes: the self-hosted twin of this job (backend-selfhosted.yml) reads it from this file. ci-guard allows it to be raised, never lowered.
        env:
          EXPECTED_REGISTRY: |
            EXPECTED = {
{{REGISTRY}}
            }
        run: echo "registry carrier (the gates above read the EXPECTED block of this file)"
