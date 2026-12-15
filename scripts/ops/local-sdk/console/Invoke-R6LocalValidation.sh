#!/usr/bin/env bash
# Owner-operated local validation only. Never starts an AI worker or authorizes/merges a migration.
set -Eeuo pipefail
umask 077
unset ANTHROPIC_API_KEY ANTHROPIC_AUTH_TOKEN
[[ "$(id -un)" == salem && "$(id -u)" != 0 ]] || { echo "Run unprivileged as salem in HASM-Worker"; exit 2; }
bootstrap=/home/salem/hasm-v3-bootstrap
root=/home/salem/hasm-r6-validation
[[ -d "$bootstrap/.git" ]] || { echo "Owner bootstrap missing: $bootstrap"; exit 2; }
case "$(git -C "$bootstrap" remote get-url origin)" in
  https://github.com/salem2020s/hasm.git|https://github.com/salem2020s/hasm|git@github.com:salem2020s/hasm.git) ;;
  *) echo "Unexpected bootstrap origin"; exit 2;;
esac
mkdir -p "$root"
exec 9>"$root/owner-validation.lock"
flock -n 9 || { echo "An owner validation is already running"; exit 2; }
run="$(mktemp -d "$root/run-XXXXXXXX")"
exec > >(tee -a "$run/validation.log") 2>&1
trap 'rc=$?; echo "OWNER_R6_VALIDATION_STOP exit=$rc evidence=$run"; exit "$rc"' EXIT
echo "LOCAL EVIDENCE ONLY; no migration approval, hosted CI or full eight-shard verdict"
echo "Evidence: $run"
date -Iseconds
dotnet --list-sdks
/usr/lib/postgresql/16/bin/postgres --version
node --version
df -h "$root"
free -h
# Only local, detached owner worktrees. Never touch the active worker checkout.
sha_a=b530e3c8866694cc09c9462f27bb76e4ef7bdb5a
sha_b=6441ce214c4a4d5b672ccd01768e932dcffa13c8
for item in a b; do
  if [[ "$item" == a ]]; then sha="$sha_a"; else sha="$sha_b"; fi
  git -C "$bootstrap" fetch --no-tags origin "refs/heads/validation/r6-run-$item"
  [[ "$(git -C "$bootstrap" rev-parse FETCH_HEAD)" == "$sha" ]] || { echo "Remote pin changed for Run $item"; exit 2; }
  git -C "$bootstrap" worktree add --detach "$run/$item" "$sha"
done
sql_dir=src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations
names=(0076_company_supplier_invoice_clearing_register.sql 0077_company_report_designer.sql 0078_company_stock_reservations.sql 0079_company_recurring_template.sql 0080_company_reversal_dimension_guard.sql 0081_company_fx_rate_sources.sql 0082_company_audit_upload_evidence.sql)
hashes=(3e079defbcf2c6344f88de514312792002384f2a354cf34b59080ac29c3ea9c6 2cefaa6aecb24905c5cdfa35befaf3b09e098cea7a902a492de1d9d89284a46f 13e8f2bad50009cd211e182b3292773144c73c8bc49cc7f601f488292d9ebb08 9f07a9ceea91190c16b5f7a917f1176b00356709e5f0a96a6aef7f3baea37c62 cca099fa81dfcdbd287b36999ef6d89668c41ab836914b80c993e927c1c7002f 986b996db440232f1e762b4101d2e09b0819485d030ec4227817e37e469a9258 736b5420ad0b257daa2b8c40a65ec47ffbe70c9e5a9782ba68f49a21930c5d2f)
common=(SupplierInvoiceClearingRegisterTests=10 SupplierInvoiceClearingRegisterCasesTests=101 SupplierInvoiceClearingGateDrillTests=2 EmergencyAccountDatabaseTests=12 ControlConfigurationReaderTests=3 MigrationReferenceDataReaderTests=3 AllocationWriteSeamTests=1 ChequeWriteSeamTests=1 CashPostingD214QaTests=4)
schema=(BranchTests ChartTests CompanyConfigurationTests CompanyProvisioningTests CompanyRuntimeIsolationTests CompanyRuntimeTests ExecutionIntegrityTests FiscalTests PurchaseFoundationTests ReceiptValuationTests WarehouseTests)
chain=(Chain0077ReportDesignerTests=3 Chain0077ReportDesignerRuntimeRoleTests=1 Chain0078ReservationTests=8 Chain0078ReservationRuntimeRoleTests=1 Chain0079RecurringTemplateTests=3 Chain0079RecurringTemplateRuntimeRoleTests=1 ReversalDimensionGuardTests=8 Chain0081FxRateSourceTests=7 Chain0081FxRateSourceRuntimeRoleTests=1 Chain0082AuditEvidenceIndexTests=1 EntityLookupPostgresTests=11 ReservationPostingGuardFacts=17 ReservationPostingGuardCompensationFacts=2 ReservationResolutionStoreFacts=11)
validate() (
  item="$1"; cd "$run/$item"
  if [[ "$item" == a ]]; then sha="$sha_a"; top=1; else sha="$sha_b"; top=7; fi
  [[ "$(git rev-parse HEAD)" == "$sha" && -z "$(git status --porcelain --untracked-files=all)" ]] || exit 2
  echo "BEGIN RUN $item $sha $(date -Iseconds)"
  git rev-parse HEAD^{tree}
  for ((i=0;i<top;i++)); do
    printf '%s  %s\n' "${hashes[i]}" "$sql_dir/${names[i]}" | sha256sum -c -
    sha256sum "$sql_dir/${names[i]}"
    number="${names[i]:0:4}"
    gen=(tools/schema/company-"$number"-*.cjs)
    [[ "${#gen[@]}" == 1 && -f "${gen[0]}" ]] || { echo "Unexpected generator for $number"; exit 2; }
    node "${gen[0]}" --check
  done
  node scripts/ops/verify-owner-auth-hashes.js docs/strategy/mig/final/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r6.md
  dotnet restore src/backend/Hasm.slnx
  dotnet test tests/unit/Hasm.Infrastructure.Tests -c Release --no-restore --nologo --logger "trx;LogFileName=unit-$item.trx" --results-directory "$run/unit-$item"
  bash scripts/test-pg/local-pg-test.sh --list > "$run/classes-$item.json"
  entries=("${common[@]}" "${schema[@]}")
  if [[ "$item" == a ]]; then entries+=(AllocationOpenGateTests=1); else entries+=(AllocationOpenGateTests=2 "${chain[@]}"); fi
  args=()
  for entry in "${entries[@]}"; do
    class="${entry%%=*}"
    # Named schema classes must use registered counts; fixed counts are also checked by the gate.
    if [[ "$entry" != *=* ]]; then
      node -e 'const d=require(process.argv[1]).classes[process.argv[2]]; if(!d||!d.in_source||!Number.isInteger(d.registry)||d.registry<1)process.exit(2); console.log(process.argv[2]+" expected="+d.registry)' "$run/classes-$item.json" "$class"
    else
      args+=(--expect "$entry")
    fi
    args+=(--class "$class")
  done
  bash scripts/test-pg/local-pg-test.sh "${args[@]}" --workers 1 --keep-results "$run/pg-$item"
  [[ "$(git rev-parse HEAD)" == "$sha" && -z "$(git status --porcelain --untracked-files=all)" ]] || { echo "Unexpected source changes"; exit 2; }
  echo "RUN ${item^^} CLASS VALIDATION PASS (LOCAL EVIDENCE ONLY) $sha $(date -Iseconds)"
)
# B is the critical chain; test it first, then A's limited anchor check. Never claim the full suite.
validate b
validate a
echo "R6_LOCAL_CLASS_VALIDATION_COMPLETE (A and B selected classes; not full suite)"
echo "Evidence: $run"
