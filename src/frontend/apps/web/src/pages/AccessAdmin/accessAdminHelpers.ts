import type { AccessAuditEntry, AccessAssignment } from "../../../../../packages/api-client/src/access/accessAdmin";

/**
 * C9a WP-C9a-2 (docs/evidence/design/CLEARANCE-C9a-*.md sections 3 D-2/D-4/D-8/D-10/D-11 and 7): pure helpers of the access administration screen. No JSX, no request, no
 * business or security decision (presentation only: the server re-checks everything). Wired to nothing yet.
 */

// ---- permission sets (D-4) ----------------------------------------------------------------------------------------------------------------------------------
export interface PermissionDiff { readonly added: readonly string[]; readonly removed: readonly string[] }

/** Order-insensitive set difference of two permission code lists: `added` = in `b` only, `removed` = in `a` only (both sorted, distinct). Equal sets give two empty lists. */
export function diffPermissions(a: readonly string[], b: readonly string[]): PermissionDiff {
  const sa = new Set(a), sb = new Set(b);
  return { added: [...sb].filter((x) => !sa.has(x)).sort(), removed: [...sa].filter((x) => !sb.has(x)).sort() };
}

export type SaveDecision = { readonly kind: "send" } | ({ readonly kind: "changed" } & PermissionDiff);

/** D-4 steps 3 and 4: `send` only when the freshly re-read set equals the baseline; otherwise `changed` with what the other change added and removed. Nothing is sent on `changed`. */
export function saveDecision(baseline: readonly string[], current: readonly string[]): SaveDecision {
  const d = diffPermissions(baseline, current);
  return d.added.length === 0 && d.removed.length === 0 ? { kind: "send" } : { kind: "changed", ...d };
}

// ---- catalog grouping and search (D-10, 5.1) -----------------------------------------------------------------------------------------------------------------
export interface CatalogResource { readonly key: string; readonly scope: string; readonly actions: readonly string[] }
export interface CatalogGroup { readonly id: string; readonly resources: readonly CatalogResource[] }
/** Id of the group that collects a resource with no group (catalog drift: a resource that appears in the served catalog without a label). */
export const UNLABELLED_GROUP = "unlabelled";

/** Groups the served resources with an injected `groupOf(resourceKey)` (the module grouping of section 5.1). `groupOrder` fixes the order of known groups; a group not listed comes after them in order of first appearance; a resource with no group goes to the LAST group `unlabelled`. Resource order inside a group is the served order. */
export function groupCatalog(resources: readonly CatalogResource[], groupOf: (resourceKey: string) => string | null | undefined, groupOrder: readonly string[] = []): CatalogGroup[] {
  const byGroup = new Map<string, CatalogResource[]>();
  const loose: CatalogResource[] = [];
  for (const r of resources) {
    const g = groupOf(r.key);
    if (g === null || g === undefined || g === "" || g === UNLABELLED_GROUP) { loose.push(r); continue; }
    const list = byGroup.get(g) ?? [];
    list.push(r);
    byGroup.set(g, list);
  }
  const ordered = [...groupOrder.filter((g) => byGroup.has(g)), ...[...byGroup.keys()].filter((g) => !groupOrder.includes(g))];
  const out: CatalogGroup[] = ordered.map((id) => ({ id, resources: byGroup.get(id)! }));
  if (loose.length > 0) out.push({ id: UNLABELLED_GROUP, resources: loose });
  return out;
}

export interface ResourceLabel { readonly ar: string; readonly en: string }
const fold = (s: string): string => s.normalize("NFKC").trim().toLowerCase();

/** D-10 search: a resource matches when the query is a substring of its AR label, its EN label or its code (resource key; case-insensitive for Latin text). An empty query keeps everything; empty groups are dropped; no other resource is returned. */
export function searchMatrix(groups: readonly CatalogGroup[], query: string, labelOf: (resourceKey: string) => ResourceLabel | undefined): CatalogGroup[] {
  const q = fold(query);
  if (q === "") return [...groups];
  return groups
    .map((g) => ({ id: g.id, resources: g.resources.filter((r) => { const l = labelOf(r.key); return fold(r.key).includes(q) || (l !== undefined && (fold(l.ar).includes(q) || fold(l.en).includes(q))); }) }))
    .filter((g) => g.resources.length > 0);
}

export interface LabelFixture { readonly resources: readonly string[]; readonly actions: readonly string[] }
export interface LabelTables { readonly resources: Readonly<Record<string, ResourceLabel | string>>; readonly actions: Readonly<Record<string, ResourceLabel | string>> }
export interface LabelCompleteness {
  readonly ok: boolean;
  readonly missingResources: readonly string[]; readonly extraResources: readonly string[];
  readonly missingActions: readonly string[]; readonly extraActions: readonly string[];
}
/** D-10 completeness: the key sets of the catalog fixture and the label tables must be identical; a missing OR an extra label fails. An empty label text counts as missing. */
export function checkLabelCompleteness(fixture: LabelFixture, labels: LabelTables): LabelCompleteness {
  const has = (t: LabelTables["resources"], k: string): boolean => {
    const v = t[k];
    return v !== undefined && (typeof v === "string" ? v.trim() !== "" : v.ar.trim() !== "" && v.en.trim() !== "");
  };
  const missingResources = fixture.resources.filter((k) => !has(labels.resources, k)).sort();
  const missingActions = fixture.actions.filter((k) => !has(labels.actions, k)).sort();
  const extraResources = Object.keys(labels.resources).filter((k) => !fixture.resources.includes(k)).sort();
  const extraActions = Object.keys(labels.actions).filter((k) => !fixture.actions.includes(k)).sort();
  return { ok: [missingResources, missingActions, extraResources, extraActions].every((l) => l.length === 0), missingResources, extraResources, missingActions, extraActions };
}

// ---- labels for ids (D-8) ------------------------------------------------------------------------------------------------------------------------------------
export type ResolvedLabel =
  | { readonly kind: "name"; readonly text: string }
  | { readonly kind: "unknown" }   // an id that is not in the map: the screen shows the "unknown" text, NEVER the id
  | { readonly kind: "offline" }   // null actor: offline administration
  | { readonly kind: "none" };     // null target or role

/** Resolves a nullable id. `nullMeans` says what a null id stands for (actor: offline administration; target user or role: none). The id itself is never returned as text. */
export function resolveLabel(id: string | null | undefined, names: ReadonlyMap<string, string>, nullMeans: "offline" | "none"): ResolvedLabel {
  if (id === null || id === undefined) return { kind: nullMeans };
  const name = names.get(id);
  return name !== undefined && name.trim() !== "" ? { kind: "name", text: name } : { kind: "unknown" };
}

export interface LabelMaps { readonly users: ReadonlyMap<string, string>; readonly roles: ReadonlyMap<string, string> }
export interface ResolvedAuditEntry { readonly entry: AccessAuditEntry; readonly actor: ResolvedLabel; readonly target: ResolvedLabel; readonly role: ResolvedLabel }

export function resolveAuditLabels(entries: readonly AccessAuditEntry[], maps: LabelMaps): ResolvedAuditEntry[] {
  return entries.map((entry) => ({
    entry, actor: resolveLabel(entry.actorUserId, maps.users, "offline"), target: resolveLabel(entry.targetUserId, maps.users, "none"), role: resolveLabel(entry.roleId, maps.roles, "none"),
  }));
}

/** `resolveLabels(ids, map)`: one resolved label per distinct non-null id (unknown ids stay unknown, never shown as ids). */
export function resolveLabels(ids: readonly (string | null | undefined)[], names: ReadonlyMap<string, string>): Map<string, ResolvedLabel> {
  const out = new Map<string, ResolvedLabel>();
  for (const id of ids) if (typeof id === "string" && !out.has(id)) out.set(id, resolveLabel(id, names, "none"));
  return out;
}

/** Maps `userId -> displayName` from the served members, and `roleId -> name` from the served roles (current members only: a revoked user stays unknown by design). */
export const userNames = (members: readonly { userId: string; displayName: string }[]): Map<string, string> => new Map(members.map((m) => [m.userId, m.displayName]));
export const roleNames = (roles: readonly { id: string; name: string }[]): Map<string, string> => new Map(roles.map((r) => [r.id, r.name]));

// ---- audit paging (the `before` id cursor) -------------------------------------------------------------------------------------------------------------------
export interface AuditPaging { readonly entries: readonly AccessAuditEntry[]; /** Cursor of the next page (the smallest id so far), null before the first page. */ readonly before: number | null; readonly done: boolean; readonly limit: number }
export const AUDIT_PAGE_MIN = 1;
export const AUDIT_PAGE_MAX = 200;
export const AUDIT_PAGE_DEFAULT = 100;

export function initialAuditPaging(limit: number = AUDIT_PAGE_DEFAULT): AuditPaging {
  const l = Number.isInteger(limit) ? Math.min(AUDIT_PAGE_MAX, Math.max(AUDIT_PAGE_MIN, limit)) : AUDIT_PAGE_DEFAULT;
  return { entries: [], before: null, done: false, limit: l };
}
/** The query of the next page, or null when the last page was short (no further request). */
export function nextAuditQuery(s: AuditPaging): { limit: number; before?: number } | null {
  return s.done ? null : s.before === null ? { limit: s.limit } : { limit: s.limit, before: s.before };
}
/** Appends a served page (ordered by id descending). A page SHORTER than the limit ends the paging (no request for an empty next page); ids already shown are ignored. */
export function applyAuditPage(s: AuditPaging, page: readonly AccessAuditEntry[]): AuditPaging {
  const seen = new Set(s.entries.map((e) => e.id));
  const fresh = page.filter((e) => !seen.has(e.id));
  const all = [...s.entries, ...fresh];
  const before = all.length === 0 ? s.before : Math.min(...all.map((e) => e.id));
  return { ...s, entries: all, before, done: page.length < s.limit || fresh.length === 0 };
}

// ---- visibility (D-2, D-11) ----------------------------------------------------------------------------------------------------------------------------------
export interface GrantLike { readonly roleId: string; readonly scope: string; readonly scopeId: string | null; readonly permissions: readonly string[] }
export type AccessTab = "roles" | "members" | "assignments" | "audit";
export const TAB_VIEW_CODES: Readonly<Record<AccessTab, string>> = {
  roles: "access.roles.view", members: "access.members.view", assignments: "access.assignments.view", audit: "access.audit.view",
};
const TAB_ORDER: readonly AccessTab[] = ["roles", "members", "assignments", "audit"];

/** D-2: exactly the tabs whose view code the caller holds COMPANY-WIDE (scope "company"), in the fixed tab order; no grant, no tab. Presentation only. */
export function tabsForGrants(grants: readonly GrantLike[]): AccessTab[] {
  const held = new Set(grants.filter((g) => g.scope === "company").flatMap((g) => g.permissions));
  return TAB_ORDER.filter((t) => held.has(TAB_VIEW_CODES[t]));
}
/** D-11: does the caller hold this role (any scope)? Matches on `roleId` only. */
export function holdsRole(grants: readonly GrantLike[], roleId: string): boolean {
  return grants.some((g) => g.roleId === roleId);
}

// ---- approval id (copied from MfaPolicy.tsx `APPROVAL_ID_FORMAT`; copied, not imported: that file is HELD) ----------------------------------------------------
const APPROVAL_ID_FORMAT = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i;
/** True for an empty field (optional) or a GUID-shaped id. Shape only: the server decides whether the request exists and is approved. */
export function isApprovalIdShape(text: string): boolean {
  return text === "" || (APPROVAL_ID_FORMAT.test(text) && !/^[0-]+$/.test(text));
}

/** Assignments of one user, for the "View role assignments" filter of the Members tab. Pure filter on the served list. */
export const assignmentsOf = (list: readonly AccessAssignment[], userId: string): AccessAssignment[] => list.filter((a) => a.userId === userId);
