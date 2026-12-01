import { ApiError } from "@hasm/api-client";
import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import { errorText } from "./components";
import { catalog } from "./messages";

/**
 * Release 1 regression (Arabic/English parity of server refusals): every error code literal the API layer can return either has a
 * translation (any `...error.<code>` or `...field.<code>` key, in both languages) or is explicitly accepted below as falling back to
 * the generic, status-based message. The accepted list is closed: a new untranslated code fails this test.
 * LIMITATION: codes passed dynamically (e.g. Error(409, r.Code)) are not visible to this static scan; their translation is tested
 * by the screen that owns them.
 */
const apiDir = join(__dirname, "../../../../backend/Hasm.Api");
const sources = (d: string): string[] => readdirSync(d).flatMap((f) => {
  const p = join(d, f);
  if (statSync(p).isDirectory()) return /^(bin|obj)$/.test(f) ? [] : sources(p);
  return f.endsWith(".cs") ? [p] : [];
});

/**
 * Codes the regexes below cannot see because the service returns the bare literal from a helper (`return "unknown_key";`). Each entry pins the exact
 * source text, so the entry becomes stale (and the test fails) if the code is removed or renamed.
 */
const NON_LITERAL_CODES: Record<string, string> = { unknown_key: 'return "unknown_key";' };

const infraDir = join(__dirname, "../../../../backend/Hasm.Infrastructure");
const serviceCodeFiles = (): Map<string, string[]> => {
  const found = new Map<string, string[]>();
  for (const f of sources(infraDir)) {
    const text = readFileSync(f, "utf8");
    const add = (c: string | undefined) => found.set(c!, [...(found.get(c!) ?? []), relative(infraDir, f).replaceAll("\\", "/")]);
    for (const [code, anchor] of Object.entries(NON_LITERAL_CODES)) if (text.includes(anchor)) add(code);
    // Result/abort factories carrying a status enum then the code: Fail(AccessStatus.Conflict, "x"), Fail<T>(ConfigStatus.NotFound, "x"), new Abort(ConfigStatus.Conflict, "x")
    for (const m of text.matchAll(/\b(?:Fail|Abort)(?:<[^>()]*>)?\(\s*(?:new\s+\w+\s*\(\s*)?[A-Za-z]+Status\.[A-Za-z]+\s*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    for (const m of text.matchAll(/\bnew\s+Abort\(\s*[A-Za-z]+Status\.[A-Za-z]+\s*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // Abort with a leading argument: new Abort(null, ConfigStatus.Conflict, "x")
    for (const m of text.matchAll(/\bnew\s+Abort\(\s*[^,()]+,\s*[A-Za-z]+Status\.[A-Za-z]+\s*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // per-field refusals: new FieldError(field, "x")
    for (const m of text.matchAll(/\bnew\s+FieldError\(\s*[^,()]+(?:\([^()]*\))?[^,()]*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // exceptions whose first argument is the client code and which services relay to endpoints
    for (const m of text.matchAll(/\bnew\s+(?:Costing|Pricing|ChartOperation|InventoryOperation|ImportApply|ImportRejected)Exception\(\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // database-message mapping (JournalService): `_ when message.Contains("x") => "x"`, and error-string returns: `return "x";`
    for (const m of text.matchAll(/\bwhen\s+\w+\.Contains\([^)]*\)\s*=>\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    for (const m of text.matchAll(/\breturn\s+"([a-z]+(?:_[a-z0-9]+)+)";/g)) add(m[1]);
    // Refuse("x")
    for (const m of text.matchAll(/\bRefuse\(\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // Service exception helpers: Conflict("x"), Refused("x"), Forbidden("x"), NotFound("x"), Invalid("field", "x")
    for (const m of text.matchAll(/\b(?:Conflict|Refused|Forbidden|NotFound|Bad|Denied)(?:<[^>()]*>)?\(\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    for (const m of text.matchAll(/\bInvalid\(\s*"[A-Za-z]+"\s*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
  }
  return found;
};

const serverCodes = (): string[] => {
  const found = new Set<string>();
  for (const f of sources(apiDir)) {
    const text = readFileSync(f, "utf8");
    for (const m of text.matchAll(/\b(?:Error|Bad|Conflict|Forbidden|NotFound)\(\s*(?:\d{3}\s*,\s*|"[A-Za-z]+"\s*,\s*)"([a-z][a-z0-9_]+)"/g)) found.add(m[1]!);
    for (const m of text.matchAll(/\berror\s*=\s*"([a-z][a-z0-9_]+)"/g)) found.add(m[1]!);
  }
  return [...found].sort();
};

/**
 * Service codes deliberately WITHOUT client text. Closed list, each with its reason. Every code here must (a) be declared only in the listed internal
 * areas of Hasm.Infrastructure and (b) those areas must not be referenced from Hasm.Api (the tripwire below). Wiring one of them to an endpoint
 * therefore fails the test and forces a translation instead of a silent generic fallback.
 */
const INTERNAL_AREAS = [/^Costing\/(?!InventoryCostingService|CostingMath)/, /^Purchasing\//, /^Backup\//];
const INTERNAL_API_TRIPWIRE = /\b(CostHistorySnapshot|CostFlowSnapshot|CostFlowComparison|CostReplay\w*|CompensationPlan\w*|ClassificationEvidence|ReplaySchedule|EpochSchedule|PurchaseDocumentService|PurchaseDocumentManagementService|PurchaseSealed\w*|CompensationCalculator|CompensationDateGuard|EpochContent|EpochLayerKey|EncryptionKeyRetirementService)\b/;
const INTERNAL_SERVICE_CODES: Record<string, string> = {
  ...Object.fromEntries([
    "document_already_posted", "document_plan_mismatch", "invalid_plan_input", "plan_closure_invalid", "plan_line_period_missing", "plan_not_found",
    "plan_on_epoch_position", "plan_payload_invalid", "revision_mismatch",
  ].map((c) => [c, "compensation-plan engine (Costing/): no Hasm.Api endpoint exists yet (inert); translate when an endpoint is added"])),
  ...Object.fromEntries([
    "impact_history_inconsistent", "impact_history_too_large", "impact_history_unsupported", "invalid_classification_request", "invalid_impact_roots",
    "invalid_impact_source", "invalid_replay_input", "source_branch_changed",
  ].map((c) => [c, "cost-flow/replay engine (Costing/): no Hasm.Api endpoint exists yet (inert); translate when an endpoint is added"])),
  ...Object.fromEntries([
    "classification_ambiguous", "classification_unavailable", "classification_unexpected_line", "closure_hash_mismatch", "compensation_inconsistent",
    "compensation_obligation_unsupported", "compensation_reversal_unsupported", "epoch_layer_consumed", "epoch_not_a_suffix", "epoch_order_inconsistent",
    "epoch_partial_transfer_unsupported", "epoch_reversal_in_history", "epoch_schedule_inconsistent", "epoch_storno_negative", "invalid_compensation_input",
    "invalid_impact_snapshot", "plan_not_stored", "replay_total_out_of_range", "source_fiscal_year_changed", "unposted_effect",
  ].map((c) => [c, "compensation/epoch/replay engine (Costing/, not InventoryCostingService or CostingMath): no Hasm.Api endpoint exists yet (inert); translate when an endpoint is added"])),
  ...Object.fromEntries([
    "backup_root_not_a_directory", "backup_root_not_absolute", "backup_root_symbolic_link",
  ].map((c) => [c, "encryption-key retirement tool (Backup/): operator tooling, not referenced by Hasm.Api"])),
  ...Object.fromEntries([
    "lines_mismatch", "purchase_document_not_found", "purchase_header_required", "purchase_type_not_registered", "supplier_required",
  ].map((c) => [c, "purchase-document services (Purchasing/): no Hasm.Api endpoint exists yet (inert); translate when an endpoint is added"])),
  unchanged: "not a refusal: the Ok-status 'nothing changed' signal, answered as 200 by the endpoints (ConfigStatus.Ok)",
};

/** Accepted generic fallbacks, with the reason. Nothing here is hidden: each is reported in the PR description. */
const GENERIC_FALLBACK: Record<string, string> = {
  unauthenticated: "401 is mapped to error.session_expired by status (a specific text would hide the sign-in prompt)",
  missing_request_header: "CSRF header is always sent by the shared api-client; not user-reachable",
};

const translated = (code: string, lang: "ar" | "en") =>
  Object.keys(catalog[lang]).some((k) => new RegExp(`(^|\\.)(error|field)(\\.[a-z_]+)*\\.${code}$`).test(k));

describe("server error codes are translated in Arabic and English", () => {
  const codes = serverCodes();

  it("discovers the codes the API layer can return", () => {
    expect(codes.length).toBeGreaterThan(25);
    expect(codes).toContain("revision_conflict");
  });

  it("covers every code, or lists it as an accepted generic fallback", () => {
    const missing = codes.filter((c) => !(translated(c, "ar") && translated(c, "en")) && !(c in GENERIC_FALLBACK));
    expect(missing).toEqual([]);
  });

  it("keeps the accepted list free of stale entries", () => {
    expect(Object.keys(GENERIC_FALLBACK).filter((c) => !codes.includes(c) || (translated(c, "ar") && translated(c, "en")))).toEqual([]);
  });

  it("has no code translated in one language only", () => {
    expect(codes.filter((c) => translated(c, "ar") !== translated(c, "en"))).toEqual([]);
  });

  it.each(["ar", "en"] as const)("falls back to a translated, status-based message for an unknown code (%s)", (lang) => {
    const t = (k: string) => catalog[lang][k] ?? k;
    const text = (status: number) => errorText(t, new ApiError(status, "totally_unknown_code", {}));
    expect(text(403)).toBe(catalog[lang]["error.forbidden"]);
    expect(text(401)).toBe(catalog[lang]["error.session_expired"]);
    expect(text(503)).toBe(catalog[lang]["error.company_unavailable"]);
    expect(text(500)).toBe(catalog[lang]["error.generic"]);
    expect(errorText(t, new Error("boom"))).toBe(catalog[lang]["error.network"]);
    for (const s of [403, 401, 503, 500]) expect(text(s)).not.toMatch(/^[a-z]+\.[a-z_.]+$/);
  });

  it.each(["ar", "en"] as const)("weak_password lists the broken password rules, translated and separated by the language's separator (%s)", (lang) => {
    const t = (k: string) => catalog[lang][k] ?? k;
    const text = errorText(t, new ApiError(400, "weak_password", { problems: ["too_short", "too_repetitive", "made_up_rule"] }));
    expect(text).toContain(catalog[lang]["error.weak_password"]!);
    expect(text).toContain(`(${catalog[lang]["error.password.too_short"]}${catalog[lang]["list.separator"]}${catalog[lang]["error.password.too_repetitive"]})`);
    expect(text).not.toContain("made_up_rule");
    expect(text).not.toContain("error.password");
    expect(errorText(t, new ApiError(400, "weak_password", {}))).toBe(catalog[lang]["error.weak_password"]);
  });
});

describe("service-thrown client-visible codes are translated in Arabic and English (D-310)", () => {
  const byCode = serviceCodeFiles();
  const codes = [...byCode.keys()].sort();
  const covered = (c: string) => translated(c, "ar") && translated(c, "en");

  it("discovers the service codes (guards against the scan silently matching nothing)", () => {
    expect(codes.length).toBeGreaterThan(200);
    expect(codes).toEqual(expect.arrayContaining(["preference_limit", "role_name_taken", "min_stock_exists", "unknown_key", "value_too_large", "insufficient_stock"]));
    // one code per scan pattern: if a pattern stops matching, its code disappears and this fails (the texts exist, so the coverage test alone would not notice)
    expect(codes).toEqual(expect.arrayContaining(["warehouse_has_open_documents", "user_not_member", "inventory_account_not_postable", "policy_mismatch", "valuation_method_mismatch", "no_price", "invalid_tax", "account_automatic_only", "group_missing", "source_not_found"]));
  });

  it("has text for every code, or lists it as internal with a reason", () => {
    expect(codes.filter((c) => !covered(c) && !(c in INTERNAL_SERVICE_CODES))).toEqual([]);
  });

  it("has no code translated in one language only", () => {
    expect(codes.filter((c) => translated(c, "ar") !== translated(c, "en"))).toEqual([]);
  });

  it("keeps the internal list free of stale entries (still present, still untranslated, still only in internal areas)", () => {
    const stale = Object.keys(INTERNAL_SERVICE_CODES).filter((c) => c !== "unchanged" && (!byCode.has(c) || covered(c) || !byCode.get(c)!.every((f) => INTERNAL_AREAS.some((r) => r.test(f)))));
    expect(stale).toEqual([]);
    expect(byCode.has("unchanged") && !covered("unchanged")).toBe(true);
  });

  it("keeps the internal areas unreferenced by Hasm.Api (wiring one of them requires translating its codes)", () => {
    expect(sources(apiDir).filter((f) => INTERNAL_API_TRIPWIRE.test(readFileSync(f, "utf8")))).toEqual([]);
  });

  it("has an anchor for every non-literal code", () => {
    for (const code of Object.keys(NON_LITERAL_CODES)) expect(byCode.get(code), code).toBeDefined();
  });

  it.each(["ar", "en"] as const)("shows the shared text on a screen with its own key prefix, and the screen's own key wins (%s)", (lang) => {
    const t = (k: string) => catalog[lang][k] ?? k;
    const err = new ApiError(409, "min_stock_exists", {});
    expect(errorText(t, err, "stock.error.")).toBe(catalog[lang]["error.min_stock_exists"]);
    const own = (k: string) => (k === "stock.error.min_stock_exists" ? "own" : t(k));
    expect(errorText(own, err, "stock.error.")).toBe("own");
    expect(errorText(t, new ApiError(404, "not_found", {}), "stock.error.")).toBe(catalog[lang]["error.generic"]);
  });

  it.each(["ar", "en"] as const)("does not borrow older screen-specific generic texts for another screen (%s)", (lang) => {
    const t = (k: string) => catalog[lang][k] ?? k;
    for (const code of ["entitlement_denied", "invalid_scope", "not_found"]) {
      expect(errorText(t, new ApiError(409, code, {}), "stock.error."), code).toBe(catalog[lang]["error.generic"]);
    }
  });
});
