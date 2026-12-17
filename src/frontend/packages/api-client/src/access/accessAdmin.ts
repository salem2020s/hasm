import type { AccessMe, AccessRole } from "../index";
import { OpsBuildError, guid } from "../lw/ops/transport";
import { sendAccess, type AccessQuery, type AccessTransport } from "./transport";

/**
 * C9a WP-C9a-1 (docs/evidence/design/CLEARANCE-C9a-*.md sections 1 and 7): typed adapters of the 16 access routes minus the MFA policy (13 functions). Request builders only:
 * no authorization, no approval logic, no code mapping, no business rule. Each function issues exactly one request through the injected `AccessTransport`. Server refusals are
 * `ApiError` and reach the caller unchanged. No `If-Match` exists on these routes and none is sent. `approvalRequestId` (a GUID; the id of an APPROVED request filed offline)
 * travels in the body for create, replace, grant and assign and as a QUERY parameter for the two DELETEs. A malformed id is `OpsBuildError` before anything is sent.
 * Production wiring (an `access` source on `createApiClient`) is a separate HELD request.
 */
export type AccessScope = "company" | "branch" | "warehouse" | "costcenter";
export const ACCESS_SCOPES: readonly AccessScope[] = ["company", "branch", "warehouse", "costcenter"];

export interface AccessMember { userId: string; login: string; displayName: string; /** The enum NAME as served (`Active`, `Disabled`, `Locked`). */ state: string; grantedAtUtc: string }
export interface AccessAssignment { id: string; userId: string; roleId: string; scope: AccessScope; scopeId: string | null; grantedAtUtc: string }
export interface AccessAuditEntry {
  id: number; occurredAtUtc: string;
  actorUserId: string | null; targetUserId: string | null; roleId: string | null;
  /** The enum NAME of the access event as served; unknown names are the screen's business. */
  event: string;
  /** Server-authored English text, shown verbatim; never parsed here. */
  detail: string | null;
}
export interface PermissionCatalogView { resources: { key: string; scope: string; actions: string[] }[] }

export interface CallOptions { signal?: AbortSignal }
export interface ApprovalOption { /** The id of an APPROVED independent-approval request; omitted when not given. */ approvalRequestId?: string }

export interface AccessAdminAdapter {
  getAccessMe(o?: CallOptions): Promise<AccessMe>;
  listRoles(o?: CallOptions): Promise<{ roles: AccessRole[] }>;
  listPermissionCatalog(o?: CallOptions): Promise<PermissionCatalogView>;
  createRole(input: { name: string; permissions: readonly string[] } & ApprovalOption, o?: CallOptions): Promise<AccessRole>;
  setRolePermissions(roleId: string, input: { permissions: readonly string[] } & ApprovalOption, o?: CallOptions): Promise<AccessRole>;
  deactivateRole(roleId: string, o?: CallOptions): Promise<void>;
  listMembers(o?: CallOptions): Promise<{ members: AccessMember[] }>;
  grantMembership(input: { login: string } & ApprovalOption, o?: CallOptions): Promise<{ userId: string; login: string; displayName: string }>;
  revokeMembership(userId: string, approval?: ApprovalOption, o?: CallOptions): Promise<void>;
  listAssignments(userId?: string, o?: CallOptions): Promise<{ assignments: AccessAssignment[] }>;
  assignRole(input: { userId: string; roleId: string; scope: AccessScope; scopeId?: string | null } & ApprovalOption, o?: CallOptions): Promise<Omit<AccessAssignment, "grantedAtUtc">>;
  revokeAssignment(assignmentId: string, approval?: ApprovalOption, o?: CallOptions): Promise<void>;
  listAccessAudit(q?: { limit?: number; before?: number }, o?: CallOptions): Promise<{ entries: AccessAuditEntry[] }>;
}

const BASE = "/api/v1/access";

const optionalGuid = (value: string | undefined, field: string): string | undefined => (value === undefined ? undefined : guid(value, field));
const nonNegInt = (value: number | undefined, field: string): number | undefined => {
  if (value === undefined) return undefined;
  if (!Number.isSafeInteger(value) || value < 0) throw new OpsBuildError("invalid_field", field);
  return value;
};

export function createAccessAdminAdapter(transport: AccessTransport): AccessAdminAdapter {
  const approvalBody = (a: ApprovalOption | undefined): { approvalRequestId?: string } => {
    const id = optionalGuid(a?.approvalRequestId, "approvalRequestId");
    return id === undefined ? {} : { approvalRequestId: id };
  };
  const approvalQuery = (a: ApprovalOption | undefined): AccessQuery => ({ approvalRequestId: optionalGuid(a?.approvalRequestId, "approvalRequestId") });
  const names = (list: readonly string[], field: string): string[] => {
    if (!Array.isArray(list) || list.some((x) => typeof x !== "string")) throw new OpsBuildError("invalid_field", field);
    return [...list];
  };
  return {
    getAccessMe: (o) => sendAccess(transport, { method: "GET", path: `${BASE}/me`, signal: o?.signal }),
    listRoles: (o) => sendAccess(transport, { method: "GET", path: `${BASE}/roles`, signal: o?.signal }),
    listPermissionCatalog: (o) => sendAccess(transport, { method: "GET", path: `${BASE}/permissions`, signal: o?.signal }),
    async createRole(input, o) {
      if (typeof input.name !== "string") throw new OpsBuildError("invalid_field", "name");
      return sendAccess(transport, { method: "POST", path: `${BASE}/roles`, body: { name: input.name, permissions: names(input.permissions, "permissions"), ...approvalBody(input) }, signal: o?.signal });
    },
    async setRolePermissions(roleId, input, o) {
      return sendAccess(transport, { method: "PUT", path: `${BASE}/roles/${guid(roleId, "roleId")}/permissions`, body: { permissions: names(input.permissions, "permissions"), ...approvalBody(input) }, signal: o?.signal });
    },
    deactivateRole: async (roleId, o) => sendAccess(transport, { method: "POST", path: `${BASE}/roles/${guid(roleId, "roleId")}/deactivate`, signal: o?.signal }),
    listMembers: (o) => sendAccess(transport, { method: "GET", path: `${BASE}/members`, signal: o?.signal }),
    async grantMembership(input, o) {
      if (typeof input.login !== "string") throw new OpsBuildError("invalid_field", "login");
      return sendAccess(transport, { method: "POST", path: `${BASE}/members`, body: { login: input.login, ...approvalBody(input) }, signal: o?.signal });
    },
    revokeMembership: async (userId, approval, o) => sendAccess(transport, { method: "DELETE", path: `${BASE}/members/${guid(userId, "userId")}`, query: approvalQuery(approval), signal: o?.signal }),
    listAssignments: async (userId, o) => sendAccess(transport, { method: "GET", path: `${BASE}/assignments`, query: { userId: optionalGuid(userId, "userId") }, signal: o?.signal }),
    async assignRole(input, o) {
      if (!ACCESS_SCOPES.includes(input.scope)) throw new OpsBuildError("invalid_field", "scope");
      const scopeId = input.scopeId === undefined || input.scopeId === null ? null : guid(input.scopeId, "scopeId");
      return sendAccess(transport, {
        method: "POST", path: `${BASE}/assignments`,
        body: { userId: guid(input.userId, "userId"), roleId: guid(input.roleId, "roleId"), scope: input.scope, scopeId, ...approvalBody(input) }, signal: o?.signal,
      });
    },
    revokeAssignment: async (assignmentId, approval, o) => sendAccess(transport, { method: "DELETE", path: `${BASE}/assignments/${guid(assignmentId, "assignmentId")}`, query: approvalQuery(approval), signal: o?.signal }),
    listAccessAudit: async (q, o) => sendAccess(transport, { method: "GET", path: `${BASE}/audit`, query: { limit: nonNegInt(q?.limit, "limit"), before: nonNegInt(q?.before, "before") }, signal: o?.signal }),
  };
}
