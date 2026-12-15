#!/usr/bin/env bash
# Owner-operated local validation only. Never starts an AI worker or authorizes/merges a migration.
set -Eeuo pipefail
umask 077
unset ANTHROPIC_API_KEY ANTHROPIC_AUTH_TOKEN
[[ "$(id -un)" == salem && "$(id -u)" != 0 ]] || { echo "Run unprivileged as salem in HASM-Worker"; exit 2; }
bootstrap=/home/salem/hasm-v3-bootstrap
root=/home/salem/hasm-r7-validation
[[ -d "$bootstrap/.git" ]] || { echo "Owner bootstrap missing: $bootstrap"; exit 2; }
case "$(git -C "$bootstrap" remote get-url origin)" in
  https://github.com/salem2020s/hasm.git|https://github.com/salem2020s/hasm|git@github.com:salem2020s/hasm.git) ;;
  *) echo "Unexpected bootstrap origin"; exit 2;;
esac
mkdir -p "$root"
exec 9>"$root/owner-validation.lock"
flock -n 9 || { echo "An owner validation is already running"; exit 2; }
resume=no
if [[ $# == 0 ]]; then
  run="$(mktemp -d "$root/run-XXXXXXXX")"
elif [[ $# == 2 && "$1" == --resume && "$2" =~ ^run-[A-Za-z0-9]{8}$ ]]; then
  run="$root/$2"
  [[ -d "$run" && ! -L "$run" ]] || { echo "Invalid existing run"; exit 2; }
  resume=yes
else
  echo "Usage: $0 [--resume run-XXXXXXXX]"; exit 2
fi
exec > >(tee -a "$run/validation.log") 2>&1
trap 'rc=$?; echo "OWNER_R7_VALIDATION_STOP exit=$rc evidence=$run"; exit "$rc"' EXIT
echo "LOCAL EVIDENCE ONLY; no migration approval, hosted CI or full eight-shard verdict"
echo "Evidence: $run"
date -Iseconds
dotnet --list-sdks
/usr/lib/postgresql/16/bin/postgres --version
node --version
df -h "$root"
free -h
# Only local, detached owner worktrees. Never touch the active worker checkout.
sha_a=233e1af60af32f5db256922f734e85f1d9bb67fa
sha_b=bbbd8be684cca4ce68b9d96ccd41d94e882aa0eb
for item in a b; do
  if [[ "$item" == a ]]; then sha="$sha_a"; else sha="$sha_b"; fi
  if [[ "$resume" == no ]]; then
    git -C "$bootstrap" fetch --no-tags origin "refs/heads/validation/r7-run-$item"
    [[ "$(git -C "$bootstrap" rev-parse FETCH_HEAD)" == "$sha" ]] || { echo "Remote pin changed for Run $item"; exit 2; }
    git -C "$bootstrap" worktree add --detach "$run/$item" "$sha"
  else
    [[ -d "$run/$item" && ! -L "$run/$item" && "$(git -C "$run/$item" rev-parse HEAD)" == "$sha" && -z "$(git -C "$run/$item" status --porcelain --untracked-files=all)" ]] || { echo "Resume refused: worktree missing, dirty or wrong pin for $item"; exit 2; }
  fi
done
sql_dir=src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations
names=(0076_company_supplier_invoice_clearing_register.sql 0077_company_report_designer.sql 0078_company_stock_reservations.sql 0079_company_recurring_template.sql 0080_company_reversal_dimension_guard.sql 0081_company_fx_rate_sources.sql 0082_company_audit_upload_evidence.sql)
hashes=(3e079defbcf2c6344f88de514312792002384f2a354cf34b59080ac29c3ea9c6 2cefaa6aecb24905c5cdfa35befaf3b09e098cea7a902a492de1d9d89284a46f af45f5e17b5ec35a0a8fd6f855669aeb2a844e063eb3b7c71fb0eb72c2a36007 9f07a9ceea91190c16b5f7a917f1176b00356709e5f0a96a6aef7f3baea37c62 cca099fa81dfcdbd287b36999ef6d89668c41ab836914b80c993e927c1c7002f 986b996db440232f1e762b4101d2e09b0819485d030ec4227817e37e469a9258 736b5420ad0b257daa2b8c40a65ec47ffbe70c9e5a9782ba68f49a21930c5d2f)
common=(SupplierInvoiceClearingRegisterTests=10 SupplierInvoiceClearingRegisterCasesTests=101 SupplierInvoiceClearingGateDrillTests=2 EmergencyAccountDatabaseTests=13 ControlConfigurationReaderTests=3 MigrationReferenceDataReaderTests=3 AllocationWriteSeamTests=1 ChequeWriteSeamTests=1 CashPostingD214QaTests=4)
schema=(BranchMigrationTests BranchConstraintTests BranchServiceTests BranchRuntimeRoleTests ChartMigrationTests ChartConstraintTests ChartServiceTests CompanyConfigurationMigrationTests CompanyProfileTests CompanySettingsTests CompanyCurrencyTests CompanyNameProjectionTests CompanyHistoryTests CompanyProvisioningTests CompanyRuntimeIsolationTests CompanyAdminToolTests CompanyAdminToolRoleTests CompanyRuntimeResolutionTests CompanyMigrationTests CompanyRuntimeGrantGuardTests ExecutionIntegritySchemaTests ExecutionIntegrityConcurrencyTests ExecutionIntegrityRuntimeRoleTests ExecutionIntegrityExistingDataTests FiscalMigrationTests FiscalConstraintTests FiscalServiceTests FiscalPostingGateTests FiscalApprovalConstraintTests PurchaseFoundationLifecycleTests PurchaseFoundationGuardTests PurchaseFoundationConcurrencyTests PurchaseFoundationFootprintTests PurchaseFoundationRuntimeRoleTests PurchaseFoundationExistingDataTests ReceiptValuationTests WarehouseMigrationTests WarehouseConstraintTests WarehouseServiceTests)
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
  node scripts/ops/verify-owner-auth-hashes.js docs/strategy/mig/final/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r7.md
  node scripts/ops/sql-quote-scan.js docs/strategy src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations src/backend/Hasm.Infrastructure/SystemDatabase/Migrations
  # Resolve names and expected counts before expensive tests; never silently drop a class.
  bash scripts/test-pg/local-pg-test.sh --list > "$run/classes-$item.json"
  entries=("${common[@]}" "${schema[@]}")
  if [[ "$item" == a ]]; then entries+=(AllocationOpenGateTests=1); else entries+=(AllocationOpenGateTests=2 "${chain[@]}"); fi
  args=()
  for entry in "${entries[@]}"; do
    class="${entry%%=*}"
    # Named schema classes must use registered counts; fixed counts are also checked by the gate.
    if [[ "$entry" != *=* ]]; then
      node -e 'const d=require(process.argv[1]).classes[process.argv[2]]; if(!d||!d.in_source||!Number.isInteger(d.registry)||d.registry<1){console.error("Missing source or registry entry: "+process.argv[2]);process.exit(2);} console.log(process.argv[2]+" expected="+d.registry)' "$run/classes-$item.json" "$class"
    else
      args+=(--expect "$entry")
    fi
    args+=(--class "$class")
  done
  node scripts/test-pg/local-pg-gate.js plan "${args[@]}" > "$run/plan-$item.json"
  cat "$run/plan-$item.json"
  unit_trx="$run/unit-$item/unit-$item.trx"
  if [[ "$resume" == yes && -f "$unit_trx" ]]; then
    python3 - "$unit_trx" "$item" <<'PY'
import sys, xml.etree.ElementTree as ET
root=ET.parse(sys.argv[1]).getroot()
c=root.find(".//{*}Counters")
summary=root.find(".//{*}ResultSummary")
if c is None or summary is None:
    raise SystemExit("Previous unit TRX missing counters/summary")
n=int(c.attrib["total"])
if not n or int(c.attrib["passed"])!=n or int(c.attrib["executed"])!=n or int(c.attrib["failed"])!=0 or summary.attrib.get("outcome") not in ("Completed","Passed"):
    raise SystemExit("Previous unit TRX does not prove all tests passed")
print(f"Reusing successful unit TRX on same verified SHA: {n}/{n} passed")
PY
  else
    dotnet restore src/backend/Hasm.slnx
    dotnet test tests/unit/Hasm.Infrastructure.Tests -c Release --no-restore --nologo --logger "trx;LogFileName=unit-$item.trx" --results-directory "$run/unit-$item"
  fi
  pgdir="$run/pg-$item"
  if [[ -e "$pgdir" ]]; then pgdir="$run/pg-$item-$(date +%s)"; fi
  bash scripts/test-pg/local-pg-test.sh "${args[@]}" --workers 1 --keep-results "$pgdir"
  [[ "$(git rev-parse HEAD)" == "$sha" && -z "$(git status --porcelain --untracked-files=all)" ]] || { echo "Unexpected source changes"; exit 2; }
  echo "RUN ${item^^} CLASS VALIDATION PASS (LOCAL EVIDENCE ONLY) $sha $(date -Iseconds)"
)
# B is the critical chain; test it first, then A's limited anchor check. Never claim the full suite.
validate b
validate a
echo "R7_LOCAL_CLASS_VALIDATION_COMPLETE (A and B selected classes; not full suite)"
echo "Evidence: $run"
