import type { Page, Route } from "@playwright/test";

/**
 * A stateful in-memory stand-in for the HASM API, installed with page.route() on the address the production bundle was built for (VITE_API_BASE_URL in playwright.config.ts).
 * It exists to run the REAL built bundle through complete flows without a backend or a database, for BOTH client transports:
 *  - "web": the HttpOnly session cookie. The mock sets it on login (Set-Cookie) and accepts it on every later call.
 *  - "desktop": an opaque bearer token returned by login and sent in the Authorization header; no cookie is ever sent.
 * The mock refuses a call that carries the other transport's credential, so a client that mixed them up fails the flow. Every request is recorded so the tests can compare what each client actually sent.
 * It is test infrastructure only: it implements no business rule (the real rules live in the backend and are covered by its own tests).
 */
export type Mode = "web" | "desktop";
export interface Recorded { method: string; path: string; cookie: boolean; bearer: boolean; csrfHeader: boolean; credentialsPath: "cookie" | "bearer" | "none" }

const ORIGIN = "http://127.0.0.1:4173";
export const API = "http://127.0.0.1:9";
const USER = { id: "u1", login: "amal", displayName: "Amal", isIdentityAdministrator: false };
export const PASSWORD = "correct-horse";

const baseAccount = { nature: "debit", statement: "balance_sheet", isGroup: false, isActive: true, postable: true, hasChildren: false, currencyPolicy: "any", currencyCode: null, template: null, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", parentId: null };
const ACCOUNTS = [
  { ...baseAccount, id: "a1", code: "1101", nameAr: "الصندوق", nameEn: "Cash", type: "asset" },
  { ...baseAccount, id: "a2", code: "4101", nameAr: "المبيعات", nameEn: "Sales", type: "revenue", nature: "credit", statement: "profit_and_loss" },
];
const FULL = ["company.profile.view", "company.settings.view", "company.currencies.view", "company.config.view", "company.accounts.view", "company.accounts.create", "company.journal.view", "company.journal.create", "company.branches.view", "access.mfapolicy.view", "access.mfapolicy.update", "company.cashaccounts.view", "company.cashaccounts.create", "company.cashaccounts.update", "company.cashaccounts.activate", "company.cashaccountssensitive.view", "company.flowmode.view", "company.flowmode.configure", "company.flowmode.approve"];
const COMPANIES = [
  { id: "c1", nameAr: "شركة الأمل", nameEn: "Amal Co", permissions: FULL },
  { id: "c2", nameAr: "شركة محدودة", nameEn: "Limited Co", permissions: ["company.profile.view"] },     // no accounts or journal permission: the forbidden screens
];

export class MockApi {
  readonly requests: Recorded[] = [];
  readonly unhandled: string[] = [];
  /** Answer of /health/ready (W2-S1 status bar): false means 503 database_unavailable. */
  ready = true;
  readonly created: { accounts: unknown[]; journal: unknown[] } = { accounts: [], journal: [] };
  private token: string | null = null;
  private pending = 0;
  private companyId: string | null = null;
  private accounts: Record<string, unknown>[] = [...ACCOUNTS];
  /** The company MFA policy (stand-in for GET/PUT /access/mfa-policy: revision 0 = nothing stored). Only the optimistic-concurrency contract is mimicked: 428 without If-Match, 400 for a malformed one, 412 with the current revision. */
  private policy = { policy: "off", roleIds: [] as string[], revision: 0, updatedAtUtc: null as string | null };
  readonly policyWrites: { body: Record<string, unknown>; ifMatch: string | undefined }[] = [];
  /** Cash and bank accounts (stand-in for /company/cash-accounts, Phase 3.14 S1). The full number lives only here and is returned only by the reveal route; every list and record carries the masked form. */
  private cash: { id: string; kind: string; code: string; nameAr: string | null; nameEn: string | null; branchId: string; accountId: string; bankName: string | null; bankBranchName: string | null; number: string | null; isActive: boolean; revision: number }[] = [];
  readonly cashCreated: Record<string, unknown>[] = [];
  /** Phase 3.14 S5: a seeded cash or bank account and the lines of its movement report (stand-in for GET /company/reports/cash-movement; the server computes the figures, the mock only returns what a test gave it). */
  seedCashAccount(a: { id: string; kind: "cashbox" | "bank"; code: string; nameAr: string; nameEn: string; accountId: string; bankName?: string; bankBranchName?: string; number?: string }) {
    this.cash.push({ id: a.id, kind: a.kind, code: a.code, nameAr: a.nameAr, nameEn: a.nameEn, branchId: "b1", accountId: a.accountId, bankName: a.bankName ?? null, bankBranchName: a.bankBranchName ?? null, number: a.number ?? null, isActive: true, revision: 1 });
  }
  cashMovementLines: { entryId: string; number: string; entryDate: string; description: string; debit: string; credit: string; running: string }[] = [];
  cashMovementTotals = { opening: "0.0000", debit: "0.0000", credit: "0.0000", closing: "0.0000" };
  readonly cashReveals: string[] = [];
  private entries: { entry: Record<string, unknown>; lines: unknown[] }[] = [];

  /**
   * Visual QA seams (synthetic demonstration data only; no business rule): extra permissions for THIS instance, a replaceable account list and journal list, and a canned trial balance.
   * They exist so the screenshot run (e2e-qa/) can show empty, many-rows and long-text states; the parity tests never call them.
   */
  extraPermissions: string[] = [];
  trialBalanceRows: Record<string, unknown>[] | null = null;
  /** Optional GET fixtures by exact path (synthetic, valid but empty bodies for report screens that load on open); empty by default, so no existing test changes. */
  fixtures: Record<string, unknown> = {};
  replaceAccounts(list: Record<string, unknown>[]): void { this.accounts = list; }
  /** Synthetic accounts "7000".."7000+n-1" with long bilingual names on every 5th row. */
  seedManyAccounts(n: number): void {
    for (let i = 0; i < n; i++) {
      const long = i % 5 === 0;
      this.accounts.push({ ...baseAccount, id: `m${i}`, code: String(7000 + i), type: "expense", nature: "debit", statement: "profit_and_loss",
        nameAr: long ? "مصروفات تشغيلية متنوعة ومتفرقة تخص الفروع والمستودعات والمكاتب الإدارية خلال الفترة" : `حساب تجريبي ${i + 1}`,
        nameEn: long ? "Miscellaneous operating expenses of branches, warehouses and administrative offices during the period" : `Demonstration account ${i + 1}` });
    }
  }
  seedManyJournalEntries(n: number, description: (i: number) => string): void {
    for (let i = 0; i < n; i++) {
      const id = `j${this.entries.length + 1}`;
      const entry = { id, number: null, status: "draft", type: "normal", source: "manual", sourceKey: null, entryDate: `2026-03-${String(1 + (i % 28)).padStart(2, "0")}`, description: description(i), branchId: "b1", baseCurrency: "JOD", baseTotal: `${100 + i}.5000`, revision: 1, createdBy: "u1", createdAtUtc: "2026-03-10T00:00:00Z", updatedAtUtc: "2026-03-10T00:00:00Z", submittedBy: null, submittedAtUtc: null, postedBy: null, postedAtUtc: null, periodId: null, postedInSoftClosedPeriod: false, reversesId: null, adjustsId: null };
      this.entries.push({ entry, lines: [] });
    }
  }

  /** Test seam (W1-S3): puts one listed journal entry (description "Rent March") into the stateful list so list screens have a row. */
  seedJournalEntry(): void {
    const id = `j${this.entries.length + 1}`;
    const entry = { id, number: null, status: "draft", type: "normal", source: "manual", sourceKey: null, entryDate: "2026-03-10", description: "Rent March", branchId: "b1", baseCurrency: "JOD", baseTotal: "125.5000", revision: 1, createdBy: "u1", createdAtUtc: "2026-03-10T00:00:00Z", updatedAtUtc: "2026-03-10T00:00:00Z", submittedBy: null, submittedAtUtc: null, postedBy: null, postedAtUtc: null, periodId: null, postedInSoftClosedPeriod: false, reversesId: null, adjustsId: null };
    this.entries.push({ entry, lines: [] });
  }

  /**
   * Per-user preferences (stand-in for /api/v1/me/preferences, D-297; W1-S6). Only the contract the client relies on is mimicked: rows keyed by (key, screen) for the ONE mock user, If-Match
   * ("0" creates; 428 without it; 412 with currentRevision), the closed key list. `prefsRefused` answers 403 mfa_enrolment_required (second factor not enrolled) to every preference call.
   * Rows live in the MockApi instance, so several pages (another "device") installed from the same instance share them.
   */
  readonly prefs = new Map<string, { value: unknown; revision: number }>();
  readonly prefWrites: { method: string; key: string; screen: string | null; value: unknown; ifMatch: string | undefined }[] = [];
  prefsRefused = false;
  /** Personal notes (stand-in for /api/v1/me/notes, W2-S8): the ONE mock user's notes with the revision rules (If-Match; 428 without; 412 with currentRevision). */
  readonly notes = new Map<string, { id: string; title: string; body: string; companyId: string | null; revision: number; createdAtUtc: string; updatedAtUtc: string }>();
  private noteSeq = 0;
  /**
   * Company mode policy per flow (stand-in for /api/v1/company/flow-mode, G7, D-321): the drafts with If-Match (428 without, 412 with currentRevision), the approver rule (never the creator, last editor or submitter: ONE mock user, so
   * the approval is refused 409 approver_not_independent until `flowAsOtherCreator` hands a draft to somebody else) and the refusal of "both modes" at submit (409 both_modes_requires_reconciliation_evidence).
   */
  readonly flowDrafts = new Map<string, Record<string, unknown> & { id: string; revision: number; status: string; createdBy: string; lastEditedBy: string; submittedBy: string | null; allowDirect: boolean; allowSeparate: boolean; flow: string; reason: string }>();
  readonly flowPolicies: Record<string, unknown>[] = [];
  private flowSeq = 0;
  /** Test seam: a draft as created, edited and submitted by somebody else (so the single mock user may approve it). */
  flowAsOtherCreator(input: { flow: string; allowDirect: boolean; allowSeparate: boolean; reason: string; status?: string }): string {
    const id = `00000000-0000-0000-0000-${String(++this.flowSeq).padStart(12, "5")}`;
    const now = new Date().toISOString();
    this.flowDrafts.set(id, { id, flow: input.flow, allowDirect: input.allowDirect, allowSeparate: input.allowSeparate, reason: input.reason, acknowledgementText: null, status: input.status ?? "submitted", revision: 3, createdBy: "someone-else", createdAtUtc: now, lastEditedBy: "someone-else", updatedAtUtc: now, submittedBy: "someone-else", submittedAtUtc: now, decidedBy: null, decidedAtUtc: null, decisionReason: null });
    return id;
  }

  /** When set, a correct password is followed by the second factor: login answers mfa_required and POST /auth/mfa/verify accepts exactly this code (stand-in only; the real MFA rules are the backend's). */
  mfaCode: string | null = null;
  readonly mfaAttempts: string[] = [];

  constructor(readonly mode: Mode) {}

  /** Requests received and not yet answered. Zero means every request so far has completed: a deterministic "nothing is in flight" signal (no timer). */
  get inflight(): number { return this.pending; }

  /** Someone else changes the policy (to "roles"; the revision moves): the next save made against the old revision meets 412. */
  changePolicyElsewhere(): void { this.policy = { policy: "roles", roleIds: ["00000000-0000-0000-0000-0000000000a1"], revision: this.policy.revision + 1, updatedAtUtc: "2026-11-21T09:00:00Z" }; }

  /** True while a session exists. The next authenticated call after expire() is answered 401, exactly like an expired or revoked session. */
  get signedIn(): boolean { return this.token !== null; }
  /** Permissions the current session holds in the selected company (Visual QA manifest); empty before a company is chosen. */
  get grantedPermissions(): string[] { const c = COMPANIES.find((x) => x.id === this.companyId); return c ? [...c.permissions, ...this.extraPermissions] : []; }
  expire(): void { this.token = null; this.companyId = null; }

  private startSession(route: Route) {
    this.token = `tok-${Math.random().toString(36).slice(2)}`;
    return this.mode === "web"
      ? this.json(route, 200, { user: USER }, { "set-cookie": `hasm_session=${this.token}; Path=/; HttpOnly; SameSite=Lax` })
      : this.json(route, 200, { user: USER, token: this.token });
  }

  async install(page: Page): Promise<void> {
    // The desktop client asks the native layer for its stored backend origin (`get_backend_origin`, BackendAddressGate). The fake native layer answers with the mock API's origin, exactly as a configured desktop installation
    // does; every other command stays unanswered. Without this answer the gate (correctly) shows the first-run address dialog and every desktop-transport flow stops there. The gate itself is untouched.
    if (this.mode === "desktop") await page.addInitScript((origin) => { (window as unknown as Record<string, unknown>)["__TAURI_INTERNALS__"] = { metadata: { currentWindow: { label: "main" }, currentWebview: { label: "main", windowLabel: "main" } }, invoke: async (cmd: string) => (cmd === "get_backend_origin" ? origin : undefined), transformCallback: () => 0 }; }, API);
    await page.route(`${API}/**`, async (route) => { this.pending++; try { await this.handle(route); } finally { this.pending--; } });
  }

  private cors(extra: Record<string, string> = {}): Record<string, string> {
    return { "access-control-allow-origin": ORIGIN, "access-control-allow-credentials": "true", "access-control-allow-headers": "content-type,x-hasm-request,authorization,if-match,accept", "access-control-allow-methods": "GET,POST,PUT,DELETE,OPTIONS", vary: "Origin", ...extra };
  }
  private json(route: Route, status: number, body: unknown, headers: Record<string, string> = {}) {
    return route.fulfill({ status, contentType: "application/json", headers: this.cors(headers), body: JSON.stringify(body) });
  }

  private preferences(route: Route, path: string, method: string, headers: Record<string, string>, query: URLSearchParams, post: string | null) {
    if (this.prefsRefused) return this.json(route, 403, { error: "mfa_enrolment_required" });
    const view = (k: string, r: { value: unknown; revision: number }) => { const [key, screen] = k.split("|"); return { key, companyId: null, screen: screen || null, value: r.value, revision: r.revision, updatedAtUtc: "2026-11-30T00:00:00Z" }; };
    const noStore = { "cache-control": "no-store" };
    if (path === "/api/v1/me/preferences") return this.json(route, 200, { preferences: [...this.prefs].map(([k, r]) => view(k, r)) }, noStore);
    const key = decodeURIComponent(path.slice("/api/v1/me/preferences/".length));
    if (!["language", "focusMode", "statusBar", "columns", "filters", "favorites", "widgets", "tours", "pageSize", "learningMode", "learningGuided", "learningFieldHelp", "learningFirstVisit"].includes(key)) return this.json(route, 400, { error: "unknown_key" });
    const screen = query.get("screen") ?? "";
    const id = `${key}|${screen}`;
    const cur = this.prefs.get(id);
    if (method === "GET") return cur ? this.json(route, 200, view(id, cur), { ...noStore, etag: `"${cur.revision}"` }) : this.json(route, 404, { error: "not_found" });
    const ifMatch = headers["if-match"];
    this.prefWrites.push({ method, key, screen: screen || null, value: method === "PUT" ? (JSON.parse(post ?? "{}") as { value?: unknown }).value : undefined, ifMatch });
    if (ifMatch === undefined) return this.json(route, 428, { error: "precondition_required" });
    const m = /^"(\d+)"$/.exec(ifMatch);
    if (!m) return this.json(route, 400, { error: "invalid_if_match" });
    if (method === "DELETE") {
      if (!cur) return this.json(route, 404, { error: "not_found" });
      if (Number(m[1]) !== cur.revision) return this.json(route, 412, { error: "revision_conflict", currentRevision: cur.revision });
      this.prefs.delete(id); return route.fulfill({ status: 204, headers: this.cors() });
    }
    if (Number(m[1]) !== (cur?.revision ?? 0)) return this.json(route, 412, { error: "revision_conflict", currentRevision: cur?.revision ?? 0 });
    const next = { value: (JSON.parse(post ?? "{}") as { value: unknown }).value, revision: (cur?.revision ?? 0) + 1 };
    this.prefs.set(id, next);
    return this.json(route, 200, view(id, next), { ...noStore, etag: `"${next.revision}"` });
  }

  private notesApi(route: Route, path: string, method: string, headers: Record<string, string>, post: string | null) {
    const noStore = { "cache-control": "no-store" };
    const id = path.slice("/api/v1/me/notes".length + 1);
    const view = (n: { id: string; title: string; body: string; companyId: string | null; revision: number; createdAtUtc: string; updatedAtUtc: string }) => ({ ...n });
    if (id === "" && method === "GET") return this.json(route, 200, { notes: [...this.notes.values()].map(({ body, ...n }) => ({ ...n, bodyLength: body.length })) }, noStore);
    if (id === "" && method === "POST") {
      const b = JSON.parse(post ?? "{}") as { title?: string; body?: string; companyId?: string | null };
      if (!b.title?.trim()) return this.json(route, 400, { error: "title_required" });
      const now = new Date().toISOString();
      const n = { id: `00000000-0000-0000-0000-${String(++this.noteSeq).padStart(12, "0")}`, title: b.title.trim(), body: b.body ?? "", companyId: b.companyId ?? null, revision: 1, createdAtUtc: now, updatedAtUtc: now };
      this.notes.set(n.id, n);
      return this.json(route, 201, view(n), { ...noStore, etag: '"1"' });
    }
    const cur = this.notes.get(id);
    if (!cur) return this.json(route, 404, { error: "note_not_found" });
    if (method === "GET") return this.json(route, 200, view(cur), { ...noStore, etag: `"${cur.revision}"` });
    const ifMatch = headers["if-match"];
    if (ifMatch === undefined) return this.json(route, 428, { error: "precondition_required" });
    if (ifMatch !== `"${cur.revision}"`) return this.json(route, 412, { error: "revision_conflict", currentRevision: cur.revision });
    if (method === "DELETE") { this.notes.delete(id); return route.fulfill({ status: 204, headers: this.cors() }); }
    const b = JSON.parse(post ?? "{}") as { title?: string; body?: string };
    const next = { ...cur, title: (b.title ?? "").trim(), body: b.body ?? "", revision: cur.revision + 1, updatedAtUtc: new Date().toISOString() };
    this.notes.set(id, next);
    return this.json(route, 200, view(next), { ...noStore, etag: `"${next.revision}"` });
  }

  private flowModeApi(route: Route, path: string, method: string, headers: Record<string, string>, query: URLSearchParams, post: string | null) {
    const rest = path.slice("/api/v1/company/flow-mode".length);
    const ME = "00000000-0000-0000-0000-00000000aaaa";
    const etag = (d: { revision: number }) => ({ "cache-control": "no-store", etag: `"${d.revision}"` });
    if (rest === "/policies" && method === "GET") return this.json(route, 200, { policies: this.flowPolicies.filter((p) => !query.get("flow") || p.flow === query.get("flow")) });
    if (rest === "/drafts" && method === "GET") return this.json(route, 200, { drafts: [...this.flowDrafts.values()] });
    if (rest === "/drafts" && method === "POST") {
      const b = JSON.parse(post ?? "{}") as { flow: string; allowDirect: boolean; allowSeparate: boolean; reason: string };
      const now = new Date().toISOString();
      const d = { id: `00000000-0000-0000-0000-${String(++this.flowSeq).padStart(12, "5")}`, flow: b.flow, allowDirect: b.allowDirect, allowSeparate: b.allowSeparate, reason: b.reason, acknowledgementText: null, status: "draft", revision: 1, createdBy: ME, createdAtUtc: now, lastEditedBy: ME, updatedAtUtc: now, submittedBy: null, submittedAtUtc: null, decidedBy: null, decidedAtUtc: null, decisionReason: null };
      this.flowDrafts.set(d.id, d);
      return this.json(route, 201, d, etag(d));
    }
    const m = /^\/drafts\/([^/]+)(?:\/(submit|approve|reject|cancel))?$/.exec(rest);
    const cur = m ? this.flowDrafts.get(m[1]!) : undefined;
    if (!m || !cur) return this.json(route, 404, { error: "flow_mode_draft_not_found" });
    if (method === "GET") return this.json(route, 200, cur, etag(cur));
    const ifMatch = headers["if-match"];
    if (ifMatch === undefined) return this.json(route, 428, { error: "precondition_required" });
    if (ifMatch !== `"${cur.revision}"`) return this.json(route, 412, { error: "revision_conflict", currentRevision: cur.revision });
    const action = m[2];
    const body = JSON.parse(post ?? "{}") as Record<string, unknown>;
    const save = (over: Record<string, unknown>) => { const n = { ...cur, ...over, revision: cur.revision + 1, updatedAtUtc: new Date().toISOString() }; this.flowDrafts.set(cur.id, n); return n; };
    if (!action) {
      if (cur.status !== "draft") return this.json(route, 409, { error: "flow_mode_draft_not_editable" });
      { const n = save({ allowDirect: body.allowDirect, allowSeparate: body.allowSeparate, reason: body.reason, lastEditedBy: ME }); return this.json(route, 200, n, etag(n)); }
    }
    if (action === "submit") {
      if (cur.status !== "draft") return this.json(route, 409, { error: "flow_mode_draft_not_editable" });
      if (cur.allowDirect && cur.allowSeparate) return this.json(route, 409, { error: "both_modes_requires_reconciliation_evidence" });
      return this.json(route, 200, save({ status: "submitted", submittedBy: ME, submittedAtUtc: new Date().toISOString() }));
    }
    if (action === "cancel") return cur.status === "draft" || cur.status === "submitted" ? this.json(route, 200, save({ status: "cancelled" })) : this.json(route, 409, { error: "flow_mode_draft_not_editable" });
    if (cur.status !== "submitted") return this.json(route, 409, { error: "flow_mode_draft_not_submitted" });
    if (action === "reject" && !body.reason) return this.json(route, 422, { error: "validation_failed", fields: [{ field: "reason", code: "reason_required" }] });
    if (action === "approve" && [cur.createdBy, cur.lastEditedBy, cur.submittedBy].includes(ME)) return this.json(route, 409, { error: "approver_not_independent" });   // the server applies the independence rule at APPROVAL only
    if (action === "reject") return this.json(route, 200, save({ status: "rejected", decidedBy: ME, decidedAtUtc: new Date().toISOString(), decisionReason: String(body.reason ?? "") }));
    save({ status: "approved", decidedBy: ME, decidedAtUtc: new Date().toISOString() });
    const policy = { id: `p${this.flowPolicies.length + 1}`, flow: cur.flow, version: this.flowPolicies.filter((p) => p.flow === cur.flow).length + 1, allowDirect: cur.allowDirect, allowSeparate: cur.allowSeparate, reason: cur.reason, acknowledgementText: null, createdBy: cur.createdBy, lastEditedBy: cur.lastEditedBy, submittedBy: cur.submittedBy, submittedAtUtc: cur.submittedAtUtc, approvedBy: ME, approvedAtUtc: new Date().toISOString(), draftId: cur.id, contentHash: "0" };
    this.flowPolicies.push(policy);
    return this.json(route, 200, policy);
  }

  private async handle(route: Route): Promise<void> {
    const request = route.request();
    if (request.method() === "OPTIONS") return route.fulfill({ status: 204, headers: this.cors() });
    const headers = await request.allHeaders();
    const url = new URL(request.url());
    const path = url.pathname;
    const method = request.method();
    const cookieValue = (headers["cookie"] ?? "").split(";").map((c) => c.trim()).find((c) => c.startsWith("hasm_session="))?.slice("hasm_session=".length) ?? null;
    const bearerValue = headers["authorization"]?.startsWith("Bearer ") ? headers["authorization"].slice(7) : null;
    this.requests.push({ method, path, cookie: cookieValue !== null, bearer: bearerValue !== null, csrfHeader: headers["x-hasm-request"] === "1", credentialsPath: cookieValue !== null ? "cookie" : bearerValue !== null ? "bearer" : "none" });

    // ---- anonymous endpoints
    if (path === "/api/v1/health/ready") return this.ready ? this.json(route, 200, { status: "ready", service: "hasm-api" }) : this.json(route, 503, { status: "database_unavailable", service: "hasm-api" });
    if (path === "/api/v1/health") return this.json(route, 200, { status: "healthy", service: "hasm-api", version: "e2e" });
    if (path === "/api/v1/auth/login" && method === "POST") {
      if (headers["x-hasm-request"] !== "1") return this.json(route, 403, { error: "csrf" });                    // the anti-CSRF header is required on login too
      const body = JSON.parse(request.postData() ?? "{}") as { login?: string; password?: string; client?: string };
      if (body.client !== this.mode) return this.json(route, 400, { error: "invalid_request" });                 // the client announces its transport
      if (body.login !== USER.login || body.password !== PASSWORD) return this.json(route, 401, { error: "invalid_credentials" });
      if (this.mfaCode !== null) return this.json(route, 200, { status: "mfa_required", challenge: "challenge-1" });
      return this.startSession(route);
    }
    if (path === "/api/v1/auth/mfa/verify" && method === "POST") {
      if (headers["x-hasm-request"] !== "1") return this.json(route, 403, { error: "csrf" });
      const body = JSON.parse(request.postData() ?? "{}") as { challenge?: string; code?: string; client?: string };
      this.mfaAttempts.push(body.code ?? "");
      if (this.mfaCode === null || body.challenge !== "challenge-1" || body.client !== this.mode || body.code !== this.mfaCode) return this.json(route, 401, { error: "invalid_code" });
      return this.startSession(route);
    }
    const presented = this.mode === "web" ? cookieValue : bearerValue;
    const foreign = this.mode === "web" ? bearerValue : cookieValue;
    const authenticated = this.token !== null && presented === this.token && foreign === null;
    if (path === "/api/v1/auth/status") return this.json(route, 200, authenticated ? { authenticated: true, user: USER } : { authenticated: false });
    if (path === "/api/v1/auth/logout" && method === "POST") {
      if (headers["x-hasm-request"] !== "1") return this.json(route, 403, { error: "csrf" });
      this.expire(); return route.fulfill({ status: 204, headers: this.cors(this.mode === "web" ? { "set-cookie": "hasm_session=; Path=/; Max-Age=0" } : {}) });
    }

    // ---- everything else needs the session (and the anti-CSRF header on state changes)
    if (!authenticated) return this.json(route, 401, { error: "unauthenticated" });
    if (method !== "GET" && headers["x-hasm-request"] !== "1") return this.json(route, 403, { error: "csrf" });

    if (path.startsWith("/api/v1/company/flow-mode/") && this.companyId === "c1") return this.flowModeApi(route, path, method, headers, url.searchParams, request.postData());
    if (path === "/api/v1/me/notes" || path.startsWith("/api/v1/me/notes/")) return this.notesApi(route, path, method, headers, request.postData());
    if (path === "/api/v1/me/preferences" || path.startsWith("/api/v1/me/preferences/")) return this.preferences(route, path, method, headers, url.searchParams, request.postData());
    if (path === "/api/v1/companies") return this.json(route, 200, { companies: COMPANIES.map(({ id, nameAr, nameEn }) => ({ id, nameAr, nameEn })) });
    if (path === "/api/v1/session/company" && method === "POST") {
      const { companyId } = JSON.parse(request.postData() ?? "{}") as { companyId?: string };
      if (!COMPANIES.some((c) => c.id === companyId)) return this.json(route, 404, { error: "company_not_found" });
      this.companyId = companyId!;
      return this.json(route, 200, { companyId });
    }
    if (path === "/api/v1/session/company" && method === "DELETE") { this.companyId = null; return route.fulfill({ status: 204, headers: this.cors() }); }
    const company = COMPANIES.find((c) => c.id === this.companyId);
    if (path === "/api/v1/access/me") return company ? this.json(route, 200, { companyId: company.id, grants: [{ roleId: "r", scope: "company", scopeId: null, permissions: [...company.permissions, ...this.extraPermissions] }] }) : this.json(route, 409, { error: "company_not_selected" });
    if (!company) return this.json(route, 409, { error: "company_not_selected" });
    if (method === "GET" && Object.hasOwn(this.fixtures, path)) return this.json(route, 200, this.fixtures[path]);

    if (path === "/api/v1/company/inbox/summary" && method === "GET") {
      const empty = { total: 0, unread: 0 };
      return this.json(route, 200, { companyId: company.id, approvals: empty, myRequests: empty, alerts: empty,
        unread: 0, alertsDigest: "0".repeat(32), seenAtUtc: null, muted: [], unavailable: [], truncated: [] });
    }
    const can = (p: string) => company.permissions.includes(p) || this.extraPermissions.includes(p);
    if (path === "/api/v1/access/roles" && method === "GET") return this.json(route, 200, { roles: [{ id: "00000000-0000-0000-0000-0000000000a1", name: "Accountant", preset: false, presetKey: null, active: true, permissions: [] }] });
    if (path === "/api/v1/access/mfa-policy" && method === "GET") {
      if (!can("access.mfapolicy.view")) return this.json(route, 403, { error: "forbidden" });
      return this.json(route, 200, this.policy, { etag: `"${this.policy.revision}"` });
    }
    if (path === "/api/v1/access/mfa-policy" && method === "PUT") {
      if (!can("access.mfapolicy.update")) return this.json(route, 403, { error: "forbidden" });
      const ifMatch = headers["if-match"];
      const input = JSON.parse(request.postData() ?? "{}") as { policy: string; roleIds?: string[] };
      this.policyWrites.push({ body: input, ifMatch });
      if (ifMatch === undefined) return this.json(route, 428, { error: "precondition_required" });
      const expected = /^"(\d+)"$/.exec(ifMatch);
      if (!expected) return this.json(route, 400, { error: "invalid_if_match" });
      if (Number(expected[1]) !== this.policy.revision) return this.json(route, 412, { error: "revision_conflict", currentRevision: this.policy.revision });
      this.policy = { policy: input.policy, roleIds: input.roleIds ?? [], revision: this.policy.revision + 1, updatedAtUtc: "2026-11-21T10:00:00Z" };
      return this.json(route, 200, this.policy, { etag: `"${this.policy.revision}"` });
    }
    const cashBody = (c: (typeof this.cash)[number]) => {
      const gl = this.accounts.find((a) => a["id"] === c.accountId) as Record<string, unknown> | undefined;
      return { id: c.id, kind: c.kind, code: c.code, nameAr: c.nameAr, nameEn: c.nameEn, branchId: c.branchId, accountId: c.accountId, account: { id: c.accountId, code: gl?.["code"], nameAr: gl?.["nameAr"], nameEn: gl?.["nameEn"] }, currency: "JOD",
        bankName: c.bankName, bankBranchName: c.bankBranchName, accountNumberMasked: c.number ? `****${c.number.slice(-4)}` : null, hasAccountNumber: !!c.number, isActive: c.isActive, revision: c.revision, createdAtUtc: "2026-11-21T10:00:00Z", updatedAtUtc: "2026-11-21T10:00:00Z" };
    };
    if (path === "/api/v1/company/cash-accounts" && method === "GET") {
      if (!can("company.cashaccounts.view")) return this.json(route, 403, { error: "forbidden" });
      return this.json(route, 200, { accounts: this.cash.map(cashBody), branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true }], can: { create: ["b1"], update: ["b1"], activate: ["b1"], revealNumber: can("company.cashaccountssensitive.view") ? ["b1"] : [] } });
    }
    if (path === "/api/v1/company/cash-accounts/gl-candidates" && method === "GET") {
      if (!can("company.cashaccounts.create")) return this.json(route, 403, { error: "forbidden" });
      const free = (this.accounts as Record<string, unknown>[]).filter((a) => a["type"] === "asset" && !this.cash.some((c) => c.accountId === a["id"]));
      return this.json(route, 200, { accounts: free.map((a) => ({ id: a["id"], code: a["code"], nameAr: a["nameAr"], nameEn: a["nameEn"] })), total: free.length });
    }
    if (path === "/api/v1/company/cash-accounts" && method === "POST") {
      if (!can("company.cashaccounts.create")) return this.json(route, 403, { error: "forbidden" });
      const input = JSON.parse(request.postData() ?? "{}") as Record<string, string | null>;
      this.cashCreated.push(input);
      const number = typeof input["accountNumber"] === "string" ? input["accountNumber"].replace(/[\s-]/g, "").toUpperCase() : null;
      const created = { id: `ca${this.cash.length + 1}`, kind: String(input["kind"]), code: String(input["code"]), nameAr: input["nameAr"] ?? null, nameEn: input["nameEn"] ?? null, branchId: String(input["branchId"]), accountId: String(input["accountId"]), bankName: input["bankName"] ?? null, bankBranchName: input["bankBranchName"] ?? null, number, isActive: true, revision: 1 };
      this.cash.push(created);
      return this.json(route, 201, cashBody(created), { etag: '"1"' });
    }
    const reveal = /^\/api\/v1\/company\/cash-accounts\/([^/]+)\/account-number$/.exec(path);
    if (reveal && method === "GET") {
      if (!can("company.cashaccountssensitive.view")) return this.json(route, 403, { error: "forbidden" });
      const c = this.cash.find((x) => x.id === reveal[1]);
      if (!c?.number) return this.json(route, 404, { error: "cash_account_number_not_set" });
      this.cashReveals.push(c.id);
      return this.json(route, 200, { accountNumber: c.number }, { "cache-control": "no-store" });
    }
    if (path === "/api/v1/company/accounts" && method === "GET") {
      if (!can("company.accounts.view")) return this.json(route, 403, { error: "forbidden" });
      return this.json(route, 200, { accounts: this.accounts, settings: { segmentWidth: 2, autoCodes: true, revision: 0, configured: false }, templates: [], usageChecksImplemented: false, can: { create: can("company.accounts.create"), update: false, activate: false, recode: false, restructure: false, configure: false } });
    }
    if (path === "/api/v1/company/accounts" && method === "POST") {
      if (!can("company.accounts.create")) return this.json(route, 403, { error: "forbidden" });
      const input = JSON.parse(request.postData() ?? "{}") as Record<string, unknown>;
      const account = { ...baseAccount, id: `a${this.accounts.length + 1}`, code: input["code"] ?? String(this.accounts.length + 100), nameAr: input["nameAr"] ?? null, nameEn: input["nameEn"] ?? null, type: input["type"], nature: input["nature"] ?? "debit", statement: input["statement"] ?? "balance_sheet", isGroup: !!input["isGroup"], postable: !input["isGroup"], currencyPolicy: input["currencyPolicy"] ?? "base" };
      this.accounts.push(account); this.created.accounts.push(input);
      return this.json(route, 201, account);
    }
    if (path === "/api/v1/company/settings") return this.json(route, 200, { settings: { defaultLanguage: "ar", dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: null }, revision: 0, exists: false, setupComplete: false, updatedAtUtc: null, options: { languages: ["ar", "en"], dateFormats: ["yyyy-MM-dd"], numeralSystems: ["latin", "arabic-indic"] } });
    if (path === "/api/v1/company/profile") return this.json(route, 200, { profile: null, revision: 0, updatedAtUtc: null, projection: "none" });
    if (path === "/api/v1/company/entitlements") return this.json(route, 200, { edition: "trial", restrictions: [] });
    if (path === "/api/v1/company/history") return this.json(route, 200, { entries: [] });
    if (path === "/api/v1/company/currencies") return this.json(route, 200, { currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] } });
    if (path === "/api/v1/company/branches") return this.json(route, 200, { branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } });
    if (path === "/api/v1/company/journal/cost-centers") return this.json(route, 200, { costCenters: [] });
    if (path === "/api/v1/company/journal" && method === "GET") {
      if (!can("company.journal.view")) return this.json(route, 403, { error: "forbidden" });
      return this.json(route, 200, { entries: this.entries.map((e) => e.entry), total: this.entries.length, offset: 0, limit: 100, can: { create: can("company.journal.create"), approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false } });
    }
    const byId = /^\/api\/v1\/company\/journal\/(j\d+)$/.exec(path);
    if (byId && method === "GET") {
      const found = this.entries.find((e) => e.entry["id"] === byId[1]);
      if (!found) return this.json(route, 404, { error: "not_found" });
      return this.json(route, 200, { entry: found.entry, balanced: true, baseDebitTotal: "125.5000", baseCreditTotal: "125.5000", requiredApprovals: 1, lines: found.lines, approvals: [], events: [{ id: 1, kind: "Created", actor: "u1", atUtc: "2026-03-10T00:00:00Z", revision: 1, detail: null }] });
    }
    if (path === "/api/v1/company/journal" && method === "POST") {
      if (!can("company.journal.create")) return this.json(route, 403, { error: "forbidden" });
      const input = JSON.parse(request.postData() ?? "{}") as { lines?: Record<string, unknown>[]; entryDate?: string; description?: string | null; branchId?: string };
      const id = `j${this.entries.length + 1}`;
      const entry = { id, number: null, status: "draft", type: "normal", source: "manual", sourceKey: null, entryDate: input.entryDate ?? "2026-03-10", description: input.description ?? null, branchId: input.branchId ?? "b1", baseCurrency: "JOD", baseTotal: "125.5000", revision: 1, createdBy: "u1", createdAtUtc: "2026-03-10T00:00:00Z", updatedAtUtc: "2026-03-10T00:00:00Z", submittedBy: null, submittedAtUtc: null, postedBy: null, postedAtUtc: null, periodId: null, postedInSoftClosedPeriod: false, reversesId: null, adjustsId: null };
      const lines = (input.lines ?? []).map((l, i) => ({ id: `${id}l${i + 1}`, lineNo: i + 1, accountId: l["accountId"], description: null, currency: "JOD", debit: l["debit"] ?? "0.0000", credit: l["credit"] ?? "0.0000", rate: "1.0000000000", rateId: null, rateOverrideReason: null, baseDebit: l["debit"] ?? "0.0000", baseCredit: l["credit"] ?? "0.0000", branchId: "b1", isRounding: false, reversesLineId: null, allocations: [] }));
      this.entries.push({ entry, lines }); this.created.journal.push(input);
      return this.json(route, 201, { entry, balanced: true, baseDebitTotal: "125.5000", baseCreditTotal: "125.5000", requiredApprovals: 1, lines, approvals: [], events: [{ id: 1, kind: "Created", actor: "u1", atUtc: "2026-03-10T00:00:00Z", revision: 1, detail: null }] });
    }
    if (path === "/api/v1/company/reports/definitions") return this.json(route, 200, { reports: [{ id: "trial-balance", titleAr: "ميزان المراجعة", titleEn: "Trial balance", canExport: false, formats: ["csv"], supportsComparison: false, supportsGrouping: false, parameters: [], columns: [] }, { id: "general-ledger", titleAr: "كشف حساب", titleEn: "Account statement", canExport: false, formats: ["csv"], supportsComparison: false, supportsGrouping: false, parameters: [], columns: [] }] });
    if (path === "/api/v1/company/reports/cash-movement" && method === "GET") {
      if (!can("company.cashaccounts.view") || !can("company.ledgerreports.view")) return this.json(route, 403, { error: "forbidden" });
      const c = this.cash.find((x) => x.id === url.searchParams.get("cashAccountId"));
      if (!c) return this.json(route, 404, { error: "cash_account_not_found" });
      return this.json(route, 200, { from: url.searchParams.get("from") ?? "2026-01-01", to: url.searchParams.get("to") ?? "2026-03-31", baseCurrency: "JOD",
        cashAccount: { id: c.id, kind: c.kind, code: c.code, nameAr: c.nameAr, nameEn: c.nameEn, branchId: c.branchId, accountId: c.accountId, bankName: c.bankName, bankBranchName: c.bankBranchName, accountNumberMasked: c.number ? `****${c.number.slice(-4)}` : null, isActive: c.isActive },
        opening: this.cashMovementTotals.opening, totalDebit: this.cashMovementTotals.debit, totalCredit: this.cashMovementTotals.credit, closing: this.cashMovementTotals.closing, totalLines: this.cashMovementLines.length, offset: 0,
        lines: this.cashMovementLines.map((l) => ({ entryId: l.entryId, number: l.number, entryDate: l.entryDate, entryType: "normal", entryDescription: l.description, lineDescription: null, source: "non_voucher", currency: "JOD", debit: l.debit, credit: l.credit, rate: "1.0000000000", baseDebit: l.debit, baseCredit: l.credit, branchId: "b1", isRounding: false, runningBalance: l.running })) });
    }
    if (path === "/api/v1/company/reports/trial-balance" && method === "GET") {
      if (!can("company.ledgerreports.view")) return this.json(route, 403, { error: "forbidden" });
      const rows = this.trialBalanceRows ?? [];
      return this.json(route, 200, { from: url.searchParams.get("from") ?? "2026-01-01", to: url.searchParams.get("to") ?? "2026-03-31", baseCurrency: "JOD", balanced: true, totals: { opening: "0.000", debit: "1500.000", credit: "1500.000", closing: "0.000" }, rows });
    }
    // Anything the flows do not need (dashboard widgets and the like) is answered 404 and listed in `unhandled`, so a test can show that no flow depends on an endpoint the mock does not implement.
    this.unhandled.push(`${method} ${path}`);
    return this.json(route, 404, { error: "not_found" });
  }
}
