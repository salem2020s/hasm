// @vitest-environment jsdom
// Storage/localStorage are not Node globals on Node 24 (CI), only on newer Node (local); jsdom provides
// them so the "no browser persistence" assertions run identically everywhere.
import { describe, expect, it, vi } from "vitest";
import { ApiError, createApiClient, createSessionGate, gateClient } from "./index";

const json = (body: unknown, init: ResponseInit = {}) => new Response(JSON.stringify(body), { headers: { "Content-Type": "application/json" }, ...init });
const call = (fetchMock: ReturnType<typeof vi.fn>, n = 0) => ({ url: fetchMock.mock.calls[n][0] as string, init: fetchMock.mock.calls[n][1] as RequestInit });

describe("api client", () => {
  it("getReadiness maps the anonymous probe to ready / database_unavailable / answered / unreachable and never ends a session", async () => {
    const onUnauthenticated = vi.fn();
    const answers = [json({ status: "ready" }), json({ status: "database_unavailable" }, { status: 503 }), json({ error: "unauthorized" }, { status: 401 })];
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(answers.shift()));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { onUnauthenticated });
    expect(await client.getReadiness()).toBe("ready");
    expect(await client.getReadiness()).toBe("database_unavailable");
    expect(await client.getReadiness()).toBe("answered");
    fetchMock.mockRejectedValueOnce(new TypeError("Failed to fetch"));
    expect(await client.getReadiness()).toBe("unreachable");
    expect(await client.getReadiness()).toBe("unreachable");
    expect(call(fetchMock).url).toBe("https://x/api/v1/health/ready");
    expect(onUnauthenticated).not.toHaveBeenCalled();
  });

  it("entity lookup builds the bounded query, encodes the kind and makes no request for an empty label list", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ items: [], nextCursor: null, scope: "c:1" })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.lookupEntities("party");
    await client.lookupEntities("bank Account", { text: "a&b c", limit: 25, cursor: "cur+/=", scope: "c:1/b:2", lang: "ar" });
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/lookup/party");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/lookup/bank%20Account?q=a%26b+c&limit=25&cursor=cur%2B%2F%3D&scope=c%3A1%2Fb%3A2&lang=ar");
    expect(await client.lookupEntityLabels("branch", [])).toEqual({ labels: [] });
    expect(fetchMock).toHaveBeenCalledTimes(2);
    await client.lookupEntityLabels("branch", ["i1", "i 2"], { lang: "en" });
    expect(call(fetchMock, 2).url).toBe("https://x/api/v1/company/lookup/branch/labels?ids=i1&ids=i+2&lang=en");
  });

  it("lists party roles unchanged without a query and builds the optional search and paging parameters", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ items: [], can: { configure: false } })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.listPartyRoles();
    await client.listPartyRoles(1);
    await client.listPartyRoles(undefined, { search: "a&b c", limit: 25, offset: 0 });
    await client.listPartyRoles(2, { search: "" });
    const B = "https://x/api/v1/company/party-roles";
    expect([0, 1, 2, 3].map((n) => call(fetchMock, n).url)).toEqual([B, B + "?kind=1", B + "?search=a%26b+c&limit=25&offset=0", B + "?kind=2"]);
  });

  it("looks party roles up by party ids with repeated ids parameters", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ items: [], can: { configure: false }, total: 0 })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.listPartyRoles(1, { ids: ["p1", "p 2"] });
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/party-roles?kind=1&ids=p1&ids=p+2");
  });

  it("answers an empty party-id lookup with an empty page and NO request, so it can never fall back to the unfiltered list", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ items: [{ id: "everything" }], can: { configure: true } })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    const empty = await client.listPartyRoles(1, { ids: [] });
    expect(empty).toEqual({ items: [], total: 0 });
    expect(empty.can).toBeUndefined();                                               // no request, so no permission is known and none is invented
    expect(fetchMock).not.toHaveBeenCalled();
    await client.listPartyRoles(1, { search: "a" });                                   // other forms still call the server
    await client.listPartyRoles(undefined, {});                                        // ids absent is the unfiltered list
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect([0, 1].map((n) => call(fetchMock, n).url)).toEqual(["https://x/api/v1/company/party-roles?kind=1&search=a", "https://x/api/v1/company/party-roles"]);
  });

  it("lists units, item groups and customer groups unchanged without a query and with the optional search and paging", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({})));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.listInventoryUnits();
    await client.listInventoryUnits({ search: "pc s", limit: 20, offset: 40 });
    await client.listInventoryGroups();
    await client.listInventoryGroups({ search: "a&b" });
    await client.listCustomerGroups();
    await client.listCustomerGroups({ limit: 5, offset: 0 });
    await client.listCustomerGroups({ active: true });
    await client.listCustomerGroups({ search: "v", active: false, limit: 10 });
    const I = "https://x/api/v1/company/inventory", P = "https://x/api/v1/company/pricing";
    expect([0, 1, 2, 3, 4, 5, 6, 7].map((n) => call(fetchMock, n).url)).toEqual([
      I + "/units", I + "/units?search=pc+s&limit=20&offset=40", I + "/groups", I + "/groups?search=a%26b", P + "/customer-groups", P + "/customer-groups?limit=5&offset=0",
      P + "/customer-groups?active=true", P + "/customer-groups?search=v&limit=10&active=false",
    ]);
  });

  it("requests the health endpoint under the base url", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ status: "healthy", service: "hasm-api", version: "1.0.0" }));
    const client = createApiClient("https://localhost:7241/", fetchMock as unknown as typeof fetch);
    const health = await client.getHealth();
    expect(call(fetchMock).url).toBe("https://localhost:7241/api/v1/health");
    expect(health.status).toBe("healthy");
  });

  it("throws ApiError on non-success responses, carrying only the server's short code", async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response("", { status: 503 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await expect(client.getHealth()).rejects.toBeInstanceOf(ApiError);
    fetchMock.mockResolvedValue(json({ error: "company_unavailable" }, { status: 503 }));
    await expect(client.getHealth()).rejects.toMatchObject({ status: 503, code: "company_unavailable" });
  });

  it("sends the HttpOnly session cookie (credentials) and no-store on every web call", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ companies: [] }));
    await createApiClient("https://x", fetchMock as unknown as typeof fetch).listCompanies();
    expect(call(fetchMock).init.credentials).toBe("include");
    expect(call(fetchMock).init.cache).toBe("no-store");
  });

  it("adds the anti-CSRF header to state-changing calls only", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({})));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.getProfile();
    await client.selectCompany("c1");
    await client.clearCompany().catch(() => undefined);
    expect((call(fetchMock, 0).init.headers as Record<string, string>)["X-Hasm-Request"]).toBeUndefined();
    expect((call(fetchMock, 1).init.headers as Record<string, string>)["X-Hasm-Request"]).toBe("1");
    expect((call(fetchMock, 2).init.headers as Record<string, string>)["X-Hasm-Request"]).toBe("1");
  });

  it("sends If-Match with the revision on updates and surfaces 412 with the current revision", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "revision_conflict", currentRevision: 7 }, { status: 412 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await expect(client.putSettings({ defaultLanguage: "ar", dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: null }, 3))
      .rejects.toMatchObject({ status: 412, code: "revision_conflict", details: { currentRevision: 7 } });
    expect((call(fetchMock).init.headers as Record<string, string>)["If-Match"]).toBe('"3"');
    expect(call(fetchMock).init.method).toBe("PUT");
  });

  it("maps validation field errors", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "validation_failed", fields: [{ field: "email", code: "invalid_format" }] }, { status: 400 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await expect(client.getProfile()).rejects.toMatchObject({ details: { fields: [{ field: "email", code: "invalid_format" }] } });
  });

  it("notifies when an authenticated call is answered 401, but not for the login or status calls", async () => {
    const onUnauthenticated = vi.fn();
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "unauthenticated" }, { status: 401 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { onUnauthenticated });
    await expect(client.getProfile()).rejects.toBeInstanceOf(ApiError);
    expect(onUnauthenticated).toHaveBeenCalledTimes(1);
    await expect(client.login("a", "b")).rejects.toBeInstanceOf(ApiError);
    await expect(client.status()).rejects.toBeInstanceOf(ApiError);
    expect(onUnauthenticated).toHaveBeenCalledTimes(1);
  });

  it("tells the app once per call when an authenticated call is answered 403 mfa_enrolment_required, never as a session end, and still rejects with the ApiError", async () => {
    const onEnrolmentRequired = vi.fn();
    const onUnauthenticated = vi.fn();
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "mfa_enrolment_required" }, { status: 403 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { onEnrolmentRequired, onUnauthenticated });
    await expect(client.getMfaPolicy()).rejects.toMatchObject({ status: 403, code: "mfa_enrolment_required" });
    expect(onEnrolmentRequired).toHaveBeenCalledTimes(1);
    expect(onUnauthenticated).not.toHaveBeenCalled();
    expect(fetchMock).toHaveBeenCalledTimes(1);                        // not retried
    const other = vi.fn().mockResolvedValue(json({ error: "forbidden" }, { status: 403 }));
    const c2 = createApiClient("https://x", other as unknown as typeof fetch, { onEnrolmentRequired });
    await expect(c2.getMfaPolicy()).rejects.toMatchObject({ code: "forbidden" });
    expect(onEnrolmentRequired).toHaveBeenCalledTimes(1);              // an ordinary 403 is not an enrolment prompt
  });

  it("hands the enrolment hook and the ApiError the request scope read when the refused call STARTED, not the one current when it was answered", async () => {
    let scope = 1;
    const onEnrolmentRequired = vi.fn();
    let answer!: (r: Response) => void;
    const fetchMock = vi.fn().mockImplementation(() => new Promise<Response>((resolve) => { answer = resolve; }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { onEnrolmentRequired, requestScope: () => scope });
    const pending = client.getMfaPolicy();
    scope = 2;                                                         // the selection changed while the call was in flight
    answer(json({ error: "mfa_enrolment_required" }, { status: 403 }));
    await expect(pending).rejects.toMatchObject({ status: 403, code: "mfa_enrolment_required", details: { scope: 1 } });
    expect(onEnrolmentRequired).toHaveBeenCalledTimes(1);
    expect(onEnrolmentRequired).toHaveBeenCalledWith(1);
  });

  it("reads and changes the company MFA policy and lists the roles", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ policy: "roles", roleIds: ["r1"], updatedAtUtc: null, revision: 4 })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    const read = await client.getMfaPolicy();
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/access/mfa-policy");
    expect(read.revision).toBe(4);
    expect((call(fetchMock, 0).init.headers as Record<string, string>)["If-Match"]).toBeUndefined();
    await client.putMfaPolicy({ policy: "roles", roleIds: ["r1"] }, read.revision);
    expect(call(fetchMock, 1).init.method).toBe("PUT");
    expect(JSON.parse(call(fetchMock, 1).init.body as string)).toEqual({ policy: "roles", roleIds: ["r1"] });
    expect((call(fetchMock, 1).init.headers as Record<string, string>)["If-Match"]).toBe('"4"');      // the loaded revision, as a strong ETag
    await client.listAccessRoles();
    expect(call(fetchMock, 2).url).toBe("https://x/api/v1/access/roles");
  });

  it("the policy save: 412 carries the current revision, 428 is reported as it is, and the step-up retry repeats the SAME If-Match", async () => {
    const conflict = vi.fn().mockResolvedValue(json({ error: "revision_conflict", currentRevision: 7 }, { status: 412 }));
    await expect(createApiClient("https://x", conflict as unknown as typeof fetch).putMfaPolicy({ policy: "all" }, 4)).rejects.toMatchObject({ status: 412, code: "revision_conflict", details: { currentRevision: 7 } });
    const missing = vi.fn().mockResolvedValue(json({ error: "precondition_required" }, { status: 428 }));
    await expect(createApiClient("https://x", missing as unknown as typeof fetch).putMfaPolicy({ policy: "all" }, 4)).rejects.toMatchObject({ status: 428, code: "precondition_required" });
    const stepped = vi.fn()
      .mockResolvedValueOnce(json({ error: "mfa_step_up_required" }, { status: 401 }))
      .mockResolvedValueOnce(json({ policy: "all", roleIds: [], updatedAtUtc: null, revision: 5 }));
    const stepUp = vi.fn().mockResolvedValue(true);
    const approvalRequestId = "215b2fa9-9379-44f6-8a09-7262aa457b28";
    const saved = await createApiClient("https://x", stepped as unknown as typeof fetch, { stepUp })
      .putMfaPolicy({ policy: "all", approvalRequestId }, 4);
    expect(JSON.parse(call(stepped, 0).init.body as string)).toEqual({ policy: "all", approvalRequestId });
    expect(saved.revision).toBe(5);
    expect(stepUp).toHaveBeenCalledTimes(1);
    expect(stepped).toHaveBeenCalledTimes(2);
    expect([0, 1].map((n) => (call(stepped, n).init.headers as Record<string, string>)["If-Match"])).toEqual(['"4"', '"4"']);
    expect(call(stepped, 1).init.body).toBe(call(stepped, 0).init.body);
  });

  it("carries the password-policy problems of a weak_password refusal (strings only)", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "weak_password", problems: ["too_short", 5, "too_repetitive"] }, { status: 400 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await expect(client.login("a", "b")).rejects.toMatchObject({ status: 400, code: "weak_password", details: { problems: ["too_short", "too_repetitive"] } });
  });

  it("reports Retry-After for throttled logins", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "too_many_attempts" }, { status: 429, headers: { "Retry-After": "42" } }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await expect(client.login("a", "b")).rejects.toMatchObject({ status: 429, details: { retryAfterSeconds: 42 } });
  });

  it("desktop mode keeps the bearer token in memory only and never sends cookies", async () => {
    const setItem = vi.spyOn(Storage.prototype, "setItem");
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(json({ user: { id: "u", login: "l", displayName: "d", isIdentityAdministrator: false }, token: "opaque-token" }))
      .mockImplementation(() => Promise.resolve(json({ companies: [] })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: "desktop" });
    await client.login("l", "p");
    expect(JSON.parse(call(fetchMock).init.body as string)).toMatchObject({ client: "desktop" });
    await client.listCompanies();
    const second = call(fetchMock, 1).init;
    expect((second.headers as Record<string, string>)["Authorization"]).toBe("Bearer opaque-token");
    expect(second.credentials).toBe("omit");
    expect(setItem).not.toHaveBeenCalled();
    expect(localStorage.length).toBe(0);
    expect(sessionStorage.length).toBe(0);
    expect(document.cookie).toBe("");
    await client.logout().catch(() => undefined);
    await client.listCompanies();
    expect((call(fetchMock, 3).init.headers as Record<string, string>)["Authorization"]).toBeUndefined();
  });

  it("web mode asks for a cookie session and never reads a token", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ user: { id: "u", login: "l", displayName: "d", isIdentityAdministrator: false }, token: null }));
    await createApiClient("https://x", fetchMock as unknown as typeof fetch).login("l", "p");
    expect(JSON.parse(call(fetchMock).init.body as string)).toMatchObject({ client: "web" });
  });
});

describe("api client: branches (same endpoints for Web and Desktop)", () => {
  const branch = { id: "b1", code: "MAIN", revision: 1 };
  const headersOf = (fetchMock: ReturnType<typeof vi.fn>, n = 0) => call(fetchMock, n).init.headers as Record<string, string>;

  it("lists, reads and creates branches with the anti-CSRF header on the state change only", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json(branch)));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.listBranches();
    await client.getBranch("a b");
    await client.createBranch({ code: "N1", nameAr: null, nameEn: "North", addressLine1: null, addressLine2: null, city: null, region: null, postalCode: null, phone: null, email: null, website: null });
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/branches");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/branches/a%20b");
    expect(call(fetchMock, 2)).toMatchObject({ url: "https://x/api/v1/company/branches", init: { method: "POST" } });
    expect(JSON.parse(call(fetchMock, 2).init.body as string)).toMatchObject({ code: "N1", nameEn: "North" });
    expect(headersOf(fetchMock, 0)["X-Hasm-Request"]).toBeUndefined();
    expect(headersOf(fetchMock, 2)["X-Hasm-Request"]).toBe("1");
  });

  it("sends the branch revision as If-Match on update, activation, deactivation and main designation", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json(branch)));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.updateBranch("b1", { nameAr: "ا", nameEn: null, addressLine1: null, addressLine2: null, city: null, region: null, postalCode: null, phone: null, email: null, website: null }, 4);
    await client.deactivateBranch("b1", 5, "b2");
    await client.deactivateBranch("b1", 6);
    await client.activateBranch("b1", 7);
    await client.makeMainBranch("b1", 8);
    const urls = [0, 1, 2, 3, 4].map((n) => call(fetchMock, n).url.replace("https://x/api/v1/company/branches/", ""));
    expect(urls).toEqual(["b1", "b1/deactivate", "b1/deactivate", "b1/activate", "b1/make-main"]);
    expect([0, 1, 2, 3, 4].map((n) => headersOf(fetchMock, n)["If-Match"])).toEqual(['"4"', '"5"', '"6"', '"7"', '"8"']);
    expect(JSON.parse(call(fetchMock, 1).init.body as string)).toEqual({ newMainId: "b2" });
    expect(JSON.parse(call(fetchMock, 2).init.body as string)).toEqual({});
    expect(call(fetchMock, 0).init.method).toBe("PUT");
  });

  it("uses the bearer token and no cookies on Desktop for the same branch endpoints", async () => {
    const fetchMock = vi.fn().mockImplementation((url: string) => Promise.resolve(json(url.endsWith("/auth/login") ? { user: { id: "u" }, token: "tok" } : { branches: [] })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: "desktop" });
    await client.login("a", "b");
    await client.listBranches();
    const init = call(fetchMock, 1).init;
    expect((init.headers as Record<string, string>)["Authorization"]).toBe("Bearer tok");
    expect(init.credentials).toBe("omit");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/branches");
  });

  it("surfaces the server's short code and current revision for branch conflicts", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "branch_code_taken" }, { status: 409 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await expect(client.createBranch({ code: "X", nameAr: null, nameEn: "x", addressLine1: null, addressLine2: null, city: null, region: null, postalCode: null, phone: null, email: null, website: null }))
      .rejects.toMatchObject({ status: 409, code: "branch_code_taken" });
  });
});

describe("api client: warehouses (same endpoints for Web and Desktop)", () => {
  const warehouse = { id: "w1", code: "WH1", revision: 1 };
  const headersOf = (fetchMock: ReturnType<typeof vi.fn>, n = 0) => call(fetchMock, n).init.headers as Record<string, string>;
  const input = { nameAr: null, nameEn: "North", addressLine1: null, addressLine2: null, city: null, region: null, postalCode: null, phone: null, email: null, website: null };

  it("lists, reads and creates warehouses with the anti-CSRF header on the state change only", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json(warehouse)));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.listWarehouses();
    await client.getWarehouse("a b");
    await client.createWarehouse({ ...input, code: "N1", branchId: "b1" });
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/warehouses");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/warehouses/a%20b");
    expect(call(fetchMock, 2)).toMatchObject({ url: "https://x/api/v1/company/warehouses", init: { method: "POST" } });
    expect(JSON.parse(call(fetchMock, 2).init.body as string)).toMatchObject({ code: "N1", branchId: "b1", nameEn: "North" });
    expect(headersOf(fetchMock, 0)["X-Hasm-Request"]).toBeUndefined();
    expect(headersOf(fetchMock, 2)["X-Hasm-Request"]).toBe("1");
  });

  it("sends the warehouse revision as If-Match on update, activation and deactivation", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json(warehouse)));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.updateWarehouse("w1", input, 4);
    await client.deactivateWarehouse("w1", 5);
    await client.activateWarehouse("w1", 6);
    const urls = [0, 1, 2].map((n) => call(fetchMock, n).url.replace("https://x/api/v1/company/warehouses/", ""));
    expect(urls).toEqual(["w1", "w1/deactivate", "w1/activate"]);
    expect([0, 1, 2].map((n) => headersOf(fetchMock, n)["If-Match"])).toEqual(['"4"', '"5"', '"6"']);
    expect(call(fetchMock, 0).init.method).toBe("PUT");
  });

  it("calls the inventory master-data endpoints with the revision as If-Match, encoded ids and query filters (Web)", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({})));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    const B = "https://x/api/v1/company/inventory";
    await client.getInventoryCapabilities();
    await client.putInventorySettings(2, 0);
    await client.updateInventoryUnit("u 1", { nameAr: null, nameEn: "Piece", decimals: 0 }, 3);
    await client.deactivateInventoryGroup("g1", 4);
    await client.listInventoryItems({ search: "a&b", groupId: "g1", active: true, type: 2, offset: 25, limit: 25 });
    await client.updateInventoryItem("i1", { code: null, nameAr: "x", nameEn: null, itemType: 1, groupId: "g", baseUnitId: "u", purchaseUnitId: null, salesUnitId: null, isLot: false, isSerial: false, hasExpiry: false, notes: null, alternateUnits: [] }, 7);
    await client.addItemBarcode("i1", { barcode: "123" });
    await client.deactivateItemBarcode("i1", "b1");
    await client.lookupBarcode("A B");
    expect([0, 1, 2, 3, 4, 5, 6, 7, 8].map((n) => call(fetchMock, n).url)).toEqual([
      B + "/capabilities", B + "/settings", B + "/units/u%201", B + "/groups/g1/deactivate", B + "/items?search=a%26b&groupId=g1&active=true&type=2&offset=25&limit=25", B + "/items/i1",
      B + "/items/i1/barcodes", B + "/items/i1/barcodes/b1/deactivate", B + "/barcode-lookup?barcode=A%20B",
    ]);
    expect([1, 2, 3, 5].map((n) => headersOf(fetchMock, n)["If-Match"])).toEqual(['"0"', '"3"', '"4"', '"7"']);
    expect([0, 4, 8].map((n) => headersOf(fetchMock, n)["X-Hasm-Request"])).toEqual([undefined, undefined, undefined]);              // reads carry no anti-CSRF header
    expect([1, 2, 3, 5, 6, 7].every((n) => headersOf(fetchMock, n)["X-Hasm-Request"] === "1")).toBe(true);                         // every change does
    expect(JSON.parse(call(fetchMock, 1).init.body as string)).toEqual({ defaultValuation: 2 });
  });

  it("uses the bearer token and no cookies on Desktop for the same warehouse endpoints", async () => {
    const fetchMock = vi.fn().mockImplementation((url: string) => Promise.resolve(json(url.endsWith("/auth/login") ? { user: { id: "u" }, token: "tok" } : { warehouses: [] })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: "desktop" });
    await client.login("a", "b");
    await client.listWarehouses();
    const init = call(fetchMock, 1).init;
    expect((init.headers as Record<string, string>)["Authorization"]).toBe("Bearer tok");
    expect(init.credentials).toBe("omit");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/warehouses");
  });

  it("surfaces the server's short code for warehouse refusals", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "branch_inactive" }, { status: 409 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await expect(client.createWarehouse({ ...input, code: "X", branchId: "b" })).rejects.toMatchObject({ status: 409, code: "branch_inactive" });
  });
});

describe("api client: fiscal calendar (same endpoints for Web and Desktop)", () => {
  const headersOf = (fetchMock: ReturnType<typeof vi.fn>, n = 0) => call(fetchMock, n).init.headers as Record<string, string>;

  it("lists, reads and creates years with the anti-CSRF header on the state change only", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ id: "y1", revision: 1 })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.listFiscalYears();
    await client.getFiscalYear("a b");
    await client.createFiscalYear({ name: "FY2026", startDate: "2026-01-01", periodType: "monthly" });
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/fiscal-years");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/fiscal-years/a%20b");
    expect(JSON.parse(call(fetchMock, 2).init.body as string)).toEqual({ name: "FY2026", startDate: "2026-01-01", periodType: "monthly" });
    expect(headersOf(fetchMock, 0)["X-Hasm-Request"]).toBeUndefined();
    expect(headersOf(fetchMock, 2)["X-Hasm-Request"]).toBe("1");
  });

  it("sends the revision as If-Match on every closing and routine reopening", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ id: "x", revision: 1 })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.softCloseFiscalPeriod("p1", 1);
    await client.reopenFiscalPeriod("p1", 2);
    await client.finalCloseFiscalPeriod("p1", 3);
    await client.closeFiscalYear("y1", 4);
    const paths = [0, 1, 2, 3].map((n) => call(fetchMock, n).url.replace("https://x/api/v1/company/", ""));
    expect(paths).toEqual(["fiscal-periods/p1/soft-close", "fiscal-periods/p1/reopen", "fiscal-periods/p1/final-close", "fiscal-years/y1/close"]);
    expect([0, 1, 2, 3].map((n) => headersOf(fetchMock, n)["If-Match"])).toEqual(['"1"', '"2"', '"3"', '"4"']);
  });

  it("has no one-step exceptional reopening: only a request, then a decision by someone else", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ id: "r1", revision: 1 })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch) as unknown as Record<string, unknown>;
    expect(client.reopenFinalFiscalPeriod).toBeUndefined();
    expect(client.reopenFiscalYear).toBeUndefined();
    const api = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await api.requestFiscalPeriodReopen("p1", 3, "A documented reason");
    await api.requestFiscalYearReopen("y1", 4, "Another documented reason");
    await api.listFiscalReopenRequests();
    await api.approveFiscalReopen("r1", 1);
    await api.denyFiscalReopen("r1", 2, "Not justified");
    await api.denyFiscalReopen("r1", 3);
    await api.cancelFiscalReopen("r1", 4);
    const paths = [0, 1, 2, 3, 4, 5, 6].map((n) => call(fetchMock, n).url.replace("https://x/api/v1/company/", ""));
    expect(paths).toEqual(["fiscal-periods/p1/reopen-requests", "fiscal-years/y1/reopen-requests", "fiscal-reopen-requests", "fiscal-reopen-requests/r1/approve",
      "fiscal-reopen-requests/r1/deny", "fiscal-reopen-requests/r1/deny", "fiscal-reopen-requests/r1/cancel"]);
    expect([0, 1, 3, 4, 5, 6].map((n) => headersOf(fetchMock, n)["If-Match"])).toEqual(['"3"', '"4"', '"1"', '"2"', '"3"', '"4"']);
    expect(JSON.parse(call(fetchMock, 0).init.body as string)).toEqual({ reason: "A documented reason" });
    expect(JSON.parse(call(fetchMock, 4).init.body as string)).toEqual({ note: "Not justified" });
    expect(JSON.parse(call(fetchMock, 5).init.body as string)).toEqual({});
    expect(headersOf(fetchMock, 2)["X-Hasm-Request"]).toBeUndefined();
    expect(headersOf(fetchMock, 3)["X-Hasm-Request"]).toBe("1");
  });


  it("uses the bearer token and no cookies on Desktop for the same fiscal endpoints", async () => {
    const fetchMock = vi.fn().mockImplementation((url: string) => Promise.resolve(json(url.endsWith("/auth/login") ? { user: { id: "u" }, token: "tok" } : { years: [] })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: "desktop" });
    await client.login("a", "b");
    await client.listFiscalYears();
    const init = call(fetchMock, 1).init;
    expect((init.headers as Record<string, string>)["Authorization"]).toBe("Bearer tok");
    expect(init.credentials).toBe("omit");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/fiscal-years");
  });

  it("surfaces the server's short code for fiscal refusals", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "segregation_of_duties" }, { status: 403 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await expect(client.approveFiscalReopen("r1", 1)).rejects.toMatchObject({ status: 403, code: "segregation_of_duties" });
  });
});

describe("api client: chart of accounts (same endpoints for Web and Desktop)", () => {
  const headersOf = (fetchMock: ReturnType<typeof vi.fn>, n = 0) => call(fetchMock, n).init.headers as Record<string, string>;
  const account = { id: "a1", code: "1", revision: 1 };

  it("lists, reads and creates accounts with the anti-CSRF header on the state change only", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json(account)));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.listAccounts();
    await client.getAccount("a b");
    await client.createAccount({ code: null, parentId: "p1", nameAr: null, nameEn: "Cash", isGroup: false });
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/accounts");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/accounts/a%20b");
    expect(JSON.parse(call(fetchMock, 2).init.body as string)).toMatchObject({ code: null, parentId: "p1", nameEn: "Cash", isGroup: false });
    expect(headersOf(fetchMock, 0)["X-Hasm-Request"]).toBeUndefined();
    expect(headersOf(fetchMock, 2)["X-Hasm-Request"]).toBe("1");
  });

  it("sends the revision as If-Match on update, re-coding, moving, activation and the settings, and the template without one", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json(account)));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.updateAccount("a1", { nameAr: "ا", nameEn: null, nature: "debit", isGroup: false, currencyPolicy: "base", currencyCode: null }, 2);
    await client.recodeAccount("a1", "2001", 3);
    await client.moveAccount("a1", null, 4);
    await client.deactivateAccount("a1", 5);
    await client.activateAccount("a1", 6);
    await client.putChartSettings({ segmentWidth: 3, autoCodes: false }, 0);
    await client.applyChartTemplate("generic");
    const paths = [0, 1, 2, 3, 4, 5, 6].map((n) => call(fetchMock, n).url.replace("https://x/api/v1/company/accounts", "") || "/");
    expect(paths).toEqual(["/a1", "/a1/recode", "/a1/move", "/a1/deactivate", "/a1/activate", "/settings", "/apply-template"]);
    expect([0, 1, 2, 3, 4, 5].map((n) => headersOf(fetchMock, n)["If-Match"])).toEqual(['"2"', '"3"', '"4"', '"5"', '"6"', '"0"']);
    expect(headersOf(fetchMock, 6)["If-Match"]).toBeUndefined();
    expect(JSON.parse(call(fetchMock, 1).init.body as string)).toEqual({ code: "2001" });
    expect(JSON.parse(call(fetchMock, 2).init.body as string)).toEqual({ parentId: null });
    expect(JSON.parse(call(fetchMock, 6).init.body as string)).toEqual({ template: "generic" });
  });

  it("uses the bearer token and no cookies on Desktop for the same chart endpoints", async () => {
    const fetchMock = vi.fn().mockImplementation((url: string) => Promise.resolve(json(url.endsWith("/auth/login") ? { user: { id: "u" }, token: "tok" } : { accounts: [] })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: "desktop" });
    await client.login("a", "b");
    await client.listAccounts();
    const init = call(fetchMock, 1).init;
    expect((init.headers as Record<string, string>)["Authorization"]).toBe("Bearer tok");
    expect(init.credentials).toBe("omit");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/accounts");
  });

  it("surfaces the server's short code for chart refusals", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "account_has_postings" }, { status: 409 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await expect(client.updateAccount("a1", { nameAr: "ا", nameEn: null, nature: "credit", isGroup: false, currencyPolicy: "base", currencyCode: null }, 1))
      .rejects.toMatchObject({ status: 409, code: "account_has_postings" });
  });
});

describe("ledger endpoints (Phase 3.2B)", () => {
  const make = () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({})));
    return { fetchMock, client: createApiClient("https://x", fetchMock as unknown as typeof fetch) };
  };
  const h = (init: RequestInit) => init.headers as Record<string, string>;

  it("sends the exchange-rate entry with the currency's latest id as If-Match and the exact decimal text", async () => {
    const { fetchMock, client } = make();
    await client.enterExchangeRate({ currencyCode: "USD", rate: "0.7100000000", validFrom: "2026-01-01", note: null }, 7);
    const { url, init } = call(fetchMock);
    expect(url).toBe("https://x/api/v1/company/exchange-rates");
    expect(h(init)["If-Match"]).toBe('"7"');
    expect(h(init)["X-Hasm-Request"]).toBe("1");
    expect(JSON.parse(init.body as string)).toEqual({ currencyCode: "USD", rate: "0.7100000000", validFrom: "2026-01-01", note: null });
  });

  it("sends every journal workflow step with the entry revision and keeps amounts as text", async () => {
    const { fetchMock, client } = make();
    await client.createJournalEntry({ entryDate: "2026-03-10", branchId: "b", lines: [{ accountId: "a", debit: "100.125" }, { accountId: "c", credit: "100.125" }] });
    await client.updateJournalEntry("j1", { entryDate: "2026-03-10", branchId: "b", lines: [] }, 3);
    await client.submitJournalEntry("j1", 3);
    await client.decideJournalEntry("j1", false, "no", 3);
    await client.postJournalEntry("j1", 3);
    await client.reverseJournalEntry("j1", "2026-04-01", null, 3);
    expect(JSON.parse(call(fetchMock, 0).init.body as string).lines[0].debit).toBe("100.125");
    const urls = [1, 2, 3, 4, 5].map((i) => call(fetchMock, i).url);
    expect(urls).toEqual(["https://x/api/v1/company/journal/j1", "https://x/api/v1/company/journal/j1/submit", "https://x/api/v1/company/journal/j1/decision", "https://x/api/v1/company/journal/j1/post", "https://x/api/v1/company/journal/j1/reverse"]);
    for (const i of [1, 2, 3, 4, 5]) expect(h(call(fetchMock, i).init)["If-Match"]).toBe('"3"');
    expect(JSON.parse(call(fetchMock, 3).init.body as string)).toEqual({ approve: false, comment: "no" });
  });

  it("builds the list and report queries with encoded parameters", async () => {
    const { fetchMock, client } = make();
    await client.listJournal({ status: "posted", from: "2026-01-01", text: "a b" });
    await client.getTrialBalance({ from: "2026-01-01", to: "2026-12-31", branchId: "b1", includeZero: true });
    await client.getGeneralLedger("a 1", { from: "2026-01-01", to: "2026-12-31", costCenterId: "c1" }, 200);
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/journal?status=posted&from=2026-01-01&q=a+b");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/reports/trial-balance?from=2026-01-01&to=2026-12-31&branchId=b1&includeZero=true");
    expect(call(fetchMock, 2).url).toBe("https://x/api/v1/company/reports/general-ledger?accountId=a%201&from=2026-01-01&to=2026-12-31&costCenterId=c1&limit=200&offset=200");
  });

  it("sends the journal paging window (offset and limit) and cash list paging, and reads the server total", async () => {
    const fetchMock = vi.fn().mockImplementation(async () => json({ entries: [], vouchers: [], transfers: [], total: 120, offset: 50, limit: 50, can: {} }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    const j = await client.listJournal({ status: "posted", offset: 50, limit: 50 });
    await client.listJournal({ limit: 200 });
    const v = await client.listCashVouchers({ offset: 100, limit: 25 });
    await client.listCashTransfers({ offset: 0, limit: 200 });
    expect(j.total).toBe(120);
    expect(v.total).toBe(120);
    const urls = fetchMock.mock.calls.map((c) => String(c[0]));
    expect(urls[0]).toBe("https://x/api/v1/company/journal?status=posted&offset=50&limit=50");
    expect(urls[1]).toBe("https://x/api/v1/company/journal?limit=200");
    expect(urls[2]).toBe("https://x/api/v1/company/cash-vouchers?offset=100&limit=25");
    expect(urls[3]).toBe("https://x/api/v1/company/cash-transfers?offset=0&limit=200");
  });

  it("downloads a CSV as a blob over the same transport rules and reports a failure with the server code", async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce(new Response("a,b", { headers: { "Content-Type": "text/csv" } })).mockResolvedValueOnce(json({ error: "forbidden" }, { status: 403 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    const blob = await client.downloadTrialBalanceCsv({ from: "2026-01-01", to: "2026-12-31" });
    expect(await blob.text()).toBe("a,b");
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/reports/trial-balance?from=2026-01-01&to=2026-12-31&format=csv");
    expect(call(fetchMock, 0).init.credentials).toBe("include");
    await expect(client.downloadGeneralLedgerCsv("a1", { from: "2026-01-01", to: "2026-12-31" })).rejects.toMatchObject({ status: 403, code: "forbidden" });
  });

  it("sends the desktop bearer token on a download and never uses cookies there", async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce(json({ user: { id: "u" }, token: "tok" })).mockResolvedValueOnce(new Response("x"));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: "desktop" });
    await client.login("amal", "pw");
    await client.downloadTrialBalanceCsv({ from: "2026-01-01", to: "2026-12-31" });
    const { init } = call(fetchMock, 1);
    expect(h(init)["Authorization"]).toBe("Bearer tok");
    expect(init.credentials).toBe("omit");
  });

  it("manages numbering, cost centers and approval policies with revision control", async () => {
    const { fetchMock, client } = make();
    await client.putNumberingRule("journal_entry", { prefix: "JV", separator: "-", width: 6, perBranch: false, perFiscalYear: true }, 2);
    await client.moveCostCenter("c1", null, 4);
    await client.updateApprovalPolicy("p1", { source: "any", minAmount: "10", requiredApprovals: 2, nameAr: null, nameEn: "x" }, 5);
    expect([0, 1, 2].map((i) => h(call(fetchMock, i).init)["If-Match"])).toEqual(['"2"', '"4"', '"5"']);
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/cost-centers/c1/move");
  });

  it("calls the cost-center policy endpoints with the rule revision (0 = never configured) and the journal lookup", async () => {
    const { fetchMock, client } = make();
    await client.setAccountCostCenterRule("a1", true, 0);
    await client.setCostCenterBranchRule("c1", { restricted: true, branchIds: ["b1"] }, 3);
    await client.listAllocatableCostCenters();
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/cost-center-policies/accounts/a1");
    expect(h(call(fetchMock, 0).init)["If-Match"]).toBe('"0"');
    expect(JSON.parse(call(fetchMock, 0).init.body as string)).toEqual({ required: true });
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/cost-center-policies/branches/c1");
    expect(h(call(fetchMock, 1).init)["If-Match"]).toBe('"3"');
    expect(JSON.parse(call(fetchMock, 1).init.body as string)).toEqual({ restricted: true, branchIds: ["b1"] });
    expect(call(fetchMock, 2).url).toBe("https://x/api/v1/company/journal/cost-centers");
  });

  it("calls the year-end closing endpoints: settings with the revision, preview, close, carry forward and the two reversals", async () => {
    const { fetchMock, client } = make();
    await client.putClosingSettings({ equityAccountId: "a1" }, 2);
    await client.previewYearEnd("y1");
    await client.startYearClosing("y1");
    await client.carryForwardYear("y1");
    await client.reverseYearOpening("y1", "2027-01-01");
    await client.reverseYearClosing("y1");
    const urls = [0, 1, 2, 3, 4, 5].map((i) => call(fetchMock, i).url);
    expect(urls).toEqual([
      "https://x/api/v1/company/fiscal-closing/settings", "https://x/api/v1/company/fiscal-closing/years/y1/preview", "https://x/api/v1/company/fiscal-closing/years/y1/close",
      "https://x/api/v1/company/fiscal-closing/years/y1/carry-forward", "https://x/api/v1/company/fiscal-closing/years/y1/reverse-opening", "https://x/api/v1/company/fiscal-closing/years/y1/reverse-closing",
    ]);
    expect(h(call(fetchMock, 0).init)["If-Match"]).toBe('"2"');
    expect(JSON.parse(call(fetchMock, 4).init.body as string)).toEqual({ entryDate: "2027-01-01" });
  });

  it("sends staged approval policies with their risk conditions and the exclude-closing report flag", async () => {
    const { fetchMock, client } = make();
    await client.createApprovalPolicy({ docType: "journal_entry", source: "any", minAmount: "0", nameAr: null, nameEn: "x", journalType: "reversal", rateOverride: true, closingKind: "closing", stages: [{ required: 1 }, { required: 2 }] });
    await client.getTrialBalance({ from: "2026-01-01", to: "2026-12-31", excludeClosing: true });
    expect(JSON.parse(call(fetchMock, 0).init.body as string)).toMatchObject({ journalType: "reversal", rateOverride: true, closingKind: "closing", stages: [{ required: 1 }, { required: 2 }] });
    expect(call(fetchMock, 1).url).toContain("excludeClosing=true");
  });
});

describe("api client: import template routes (odd names)", () => {
  it("encodes / % ? # and spaces in template names and adapter codes for retire", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ id: "t" })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    for (const name of ["a/b", "50%", "why?", "tag#1", "two words"]) await client.retireImportTemplate("chart/of?accounts", name, 3);
    const urls = fetchMock.mock.calls.map((c) => c[0] as string);
    expect(urls).toEqual([
      "https://x/api/v1/company/imports/templates/chart%2Fof%3Faccounts/a%2Fb/retire",
      "https://x/api/v1/company/imports/templates/chart%2Fof%3Faccounts/50%25/retire",
      "https://x/api/v1/company/imports/templates/chart%2Fof%3Faccounts/why%3F/retire",
      "https://x/api/v1/company/imports/templates/chart%2Fof%3Faccounts/tag%231/retire",
      "https://x/api/v1/company/imports/templates/chart%2Fof%3Faccounts/two%20words/retire",
    ]);
    for (const u of urls) { const parsed = new URL(u); expect(parsed.search).toBe(""); expect(parsed.hash).toBe(""); expect(parsed.pathname.split("/").length).toBe(9); }
    expect(JSON.parse(fetchMock.mock.calls[0]![1].body as string)).toEqual({ expectedVersion: 3 });
  });
});

describe("api client: by-ids lookup of units and item groups", () => {
  const unitRow = (id: string) => ({ id, code: id.toUpperCase() });
  const idsOf = (url: string) => new URL(url).searchParams.getAll("ids");

  it("sends repeated ids on the list call and nothing else changes", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ units: [], groups: [], total: 0 })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.listInventoryUnits({ ids: ["a", "b"], limit: 5 });
    await client.listInventoryGroups({ ids: ["c"] });
    await client.listInventoryUnits();
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/inventory/units?limit=5&ids=a&ids=b");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/inventory/groups?ids=c");
    expect(call(fetchMock, 2).url).toBe("https://x/api/v1/company/inventory/units");
  });

  it("answers an explicit empty ids array locally with an empty page and sends NO request, for units and for groups (it must never become the unfiltered list)", async () => {
    const fetchMock = vi.fn();
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    expect(await client.listInventoryUnits({ ids: [] })).toEqual({ units: [], total: 0 });
    expect(await client.listInventoryUnits({ ids: [], search: "a", limit: 5 })).toEqual({ units: [], total: 0 });
    expect(await client.listInventoryGroups({ ids: [] })).toEqual({ groups: [], total: 0 });
    expect(fetchMock).not.toHaveBeenCalled();
    // an ABSENT ids is still the ordinary list
    const ok = vi.fn().mockImplementation(() => Promise.resolve(json({ units: [], groups: [] })));
    const live = createApiClient("https://x", ok as unknown as typeof fetch);
    await live.listInventoryUnits({});
    await live.listInventoryGroups();
    expect(ok).toHaveBeenCalledTimes(2);
  });

  it("never sends a request for an empty id list (an empty ids would mean everything over HTTP)", async () => {
    const fetchMock = vi.fn();
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    expect(await client.lookupInventoryUnits([])).toEqual([]);
    expect(await client.lookupInventoryGroups([])).toEqual([]);
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("removes duplicates, batches at most 100 ids per request and merges the rows", async () => {
    const fetchMock = vi.fn().mockImplementation((url: string) => Promise.resolve(json({ units: idsOf(url).map(unitRow) })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    const ids = Array.from({ length: 150 }, (_, n) => `id-${n}`);
    const rows = await client.lookupInventoryUnits([...ids, ids[0]!, ids[1]!]);
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(idsOf(call(fetchMock, 0).url)).toHaveLength(100);
    expect(idsOf(call(fetchMock, 1).url)).toHaveLength(50);
    expect(rows.map((r) => r.id)).toEqual(ids);                                       // every id once, in batch order
  });

  it("uses the same endpoint, credentials and no state-changing header for groups, and surfaces the server's refusal", async () => {
    const fetchMock = vi.fn().mockImplementationOnce(() => Promise.resolve(json({ groups: [{ id: "g1" }] }))).mockImplementationOnce(() => Promise.resolve(json({ error: "forbidden" }, { status: 403 })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    expect(await client.lookupInventoryGroups(["g1"])).toEqual([{ id: "g1" }]);
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/inventory/groups?ids=g1");
    expect((call(fetchMock, 0).init.headers as Record<string, string>)["X-Hasm-Request"]).toBeUndefined();      // a read, not a state change
    await expect(client.lookupInventoryGroups(["g2"])).rejects.toBeInstanceOf(ApiError);
  });
});

describe("api client: commercial documents (S6)", () => {
  it("reads the registered types as names only and builds the list query without any client-supplied price or total", async () => {
    const fetchMock = vi.fn().mockImplementation((url: string) => Promise.resolve(json(url.endsWith("/types") ? { types: ["a_type"] } : { documents: [] })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    expect(await client.listCommercialDocumentTypes()).toEqual(["a_type"]);
    await client.listCommercialDocuments({ status: 2, docType: "a_type", branchId: "b", offset: 25, limit: 25 });
    await client.listCommercialDocuments();
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/commercial-documents/types");
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/commercial-documents?status=2&docType=a_type&branchId=b&offset=25&limit=25");
    expect(call(fetchMock, 2).url).toBe("https://x/api/v1/company/commercial-documents");
  });

  it("sends the party, currency and number search to the server and reads the exact total", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ documents: [{ id: "d" }], total: 7 })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    const page = await client.searchCommercialDocuments({ status: 3, branchId: "b", partyId: "p", currency: "JOD", docType: "t", search: "07 7", offset: 50, limit: 50 });
    expect(page.total).toBe(7);
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/commercial-documents?status=3&docType=t&branchId=b&partyId=p&currency=JOD&search=07+7&offset=50&limit=50");
    expect(await client.listCommercialDocuments({ partyId: "p" })).toEqual({ documents: [{ id: "d" }], total: 7 });
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/commercial-documents?partyId=p");
  });

  it("sends the revision as If-Match on every change and the reason in the body of reject and cancel", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ id: "d" })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.submitCommercialDocument("d", 3);
    await client.approveCommercialDocument("d", 4);
    await client.rejectCommercialDocument("d", "no", 5);
    await client.cancelCommercialDocument("d", "gone", 6);
    const heads = [0, 1, 2, 3].map((i) => (call(fetchMock, i).init.headers as Record<string, string>)["If-Match"]);
    expect(heads).toEqual(['"3"', '"4"', '"5"', '"6"']);
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/commercial-documents/d/submit");
    expect(JSON.parse(call(fetchMock, 2).init.body as string)).toEqual({ reason: "no" });
    expect(JSON.parse(call(fetchMock, 3).init.body as string)).toEqual({ reason: "gone" });
  });
});

describe("api client: party list filters", () => {
  it("sends active and withoutRole next to search, limit and offset, and nothing when absent", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(json({ parties: [], total: 0 })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.listParties({ search: "a b", limit: 50, active: true, withoutRole: "customer" });
    await client.listParties({ active: false, withoutRole: "supplier", offset: 5 });
    await client.listParties();
    expect(new URL(call(fetchMock, 0).url).searchParams.get("active")).toBe("true");
    expect(new URL(call(fetchMock, 0).url).searchParams.get("withoutRole")).toBe("customer");
    expect(new URL(call(fetchMock, 0).url).searchParams.get("search")).toBe("a b");
    expect(new URL(call(fetchMock, 1).url).searchParams.get("active")).toBe("false");   // false is sent, not dropped
    expect(new URL(call(fetchMock, 1).url).searchParams.get("withoutRole")).toBe("supplier");
    expect(call(fetchMock, 2).url).toBe("https://x/api/v1/company/parties");
  });
});

describe("api client: document links (S6 follow-up)", () => {
  it("posts a link to the links route, reads the links and the derived line quantities of a document", async () => {
    const fetchMock = vi.fn().mockImplementation((url: string) => Promise.resolve(json(url.endsWith("/links") && !url.includes("/d/") ? { id: "l" } : url.endsWith("/line-quantities") ? { lines: [{ lineNo: 1 }] } : { links: [{ id: "l" }] })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    await client.createDocumentLink({ fromDocumentId: "a", fromLineNo: 1, toDocumentId: "b", toLineNo: 2, kind: 1, quantity: 3, idempotencyKey: "key-00001" });
    expect(await client.listDocumentLinks("d")).toEqual([{ id: "l" }]);
    expect(await client.getLineQuantities("d")).toEqual([{ lineNo: 1 }]);
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/commercial-documents/links");
    expect(JSON.parse(call(fetchMock, 0).init.body as string)).toEqual({ fromDocumentId: "a", fromLineNo: 1, toDocumentId: "b", toLineNo: 2, kind: 1, quantity: 3, idempotencyKey: "key-00001" });
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/commercial-documents/d/links");
    expect(call(fetchMock, 2).url).toBe("https://x/api/v1/company/commercial-documents/d/line-quantities");
  });

  it("closes a document short with the revision as If-Match, reads the operations and the closable types (an absent field is none)", async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(json({ operationId: "op", lines: [{ lineNo: 1, quantity: 6 }], replayed: false }))
      .mockResolvedValueOnce(json({ shortCloses: [{ operationId: "op" }] }))
      .mockResolvedValueOnce(json({ types: ["a"], shortCloseTypes: ["a"] }))
      .mockResolvedValueOnce(json({ types: ["a"] }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    expect((await client.shortCloseDocument("d 1", { reason: "no longer needed", idempotencyKey: "key-00001" }, 7)).operationId).toBe("op");
    expect(await client.listShortCloses("d 1")).toEqual([{ operationId: "op" }]);
    expect(await client.listShortCloseTypes()).toEqual(["a"]);
    expect(await client.listShortCloseTypes()).toEqual([]);
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/commercial-documents/d%201/short-close");
    expect(call(fetchMock, 0).init.method).toBe("POST");
    expect(new Headers(call(fetchMock, 0).init.headers).get("If-Match")).toBe("\"7\"");
    expect(JSON.parse(call(fetchMock, 0).init.body as string)).toEqual({ reason: "no longer needed", idempotencyKey: "key-00001" });   // no creator, no document id, no quantity: the server closes what is open
    expect(call(fetchMock, 1).url).toBe("https://x/api/v1/company/commercial-documents/d%201/short-closes");
    expect(call(fetchMock, 2).url).toBe("https://x/api/v1/company/commercial-documents/types");
  });

  it("reads the registered link pairs from the types route and treats an absent field as none", async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce(json({ types: ["a"], linkPairs: [{ source: "a", target: "a", kind: 1 }] })).mockResolvedValueOnce(json({ types: [] }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    expect(await client.listCommercialLinkPairs()).toEqual([{ source: "a", target: "a", kind: 1 }]);
    expect(await client.listCommercialLinkPairs()).toEqual([]);
    expect(call(fetchMock, 0).url).toBe("https://x/api/v1/company/commercial-documents/types");
  });
});

describe("api client: the second factor (Phase 4.1; one implementation for Web and Desktop)", () => {
  it("names the next step when the password is not enough, and keeps no bearer token", async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(json({ status: "mfa_required", challenge: "c1", challengeExpiresAtUtc: "2026-11-21T12:00:00Z" }))
      .mockResolvedValueOnce(json({ status: "mfa_enrolment_required", challenge: "c2" }))
      .mockResolvedValueOnce(json({ status: "mfa_recovery_required" }))
      .mockImplementation(() => Promise.resolve(json({ companies: [] })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: "desktop" });
    expect(await client.login("l", "p")).toEqual({ step: { kind: "mfa_required", challenge: "c1" } });
    expect(await client.login("l", "p")).toEqual({ step: { kind: "mfa_enrolment_required", challenge: "c2" } });
    expect(await client.login("l", "p")).toEqual({ step: { kind: "mfa_recovery_required" } });
    await client.listCompanies();
    expect((call(fetchMock, 3).init.headers as Record<string, string>)["Authorization"]).toBeUndefined();   // no session was created by any of them
  });

  it("completes a login with the challenge and the code, anonymously, and the desktop keeps the new token in memory", async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(json({ user: { id: "u", login: "l", displayName: "d", isIdentityAdministrator: false }, token: "tok" }))
      .mockImplementation(() => Promise.resolve(json({ companies: [] })));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: "desktop" });
    const result = await client.verifyMfa("c1", "123456");
    expect(result).toMatchObject({ user: { id: "u" } });
    expect(call(fetchMock).url).toBe("https://x/api/v1/auth/mfa/verify");
    expect(JSON.parse(call(fetchMock).init.body as string)).toEqual({ challenge: "c1", code: "123456", client: "desktop" });
    await client.listCompanies();
    expect((call(fetchMock, 1).init.headers as Record<string, string>)["Authorization"]).toBe("Bearer tok");
  });

  it("does not notify the session-ended handler for a refused second step", async () => {
    const onUnauthenticated = vi.fn();
    const fetchMock = vi.fn().mockResolvedValue(json({ error: "invalid_credentials" }, { status: 401 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { onUnauthenticated });
    await expect(client.verifyMfa("c", "000000")).rejects.toMatchObject({ status: 401 });
    await expect(client.beginEnrolment({ challenge: "c", enrolmentCode: "x" })).rejects.toMatchObject({ status: 401 });
    await expect(client.confirmEnrolment({ challenge: "c", code: "000000" })).rejects.toMatchObject({ status: 401 });
    expect(onUnauthenticated).not.toHaveBeenCalled();
  });

  it("begins an enrolment with the one-time code or, voluntarily, with the password, and confirms it", async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(json({ otpauthUri: "otpauth://totp/x?secret=AAAA", secret: "AAAA" }))
      .mockResolvedValueOnce(json({ otpauthUri: "otpauth://totp/x?secret=BBBB", secret: "BBBB" }))
      .mockResolvedValueOnce(json({ user: { id: "u", login: "l", displayName: "d", isIdentityAdministrator: false }, token: null }))
      .mockResolvedValueOnce(json({ user: { id: "u", login: "l", displayName: "d", isIdentityAdministrator: false }, token: null }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    expect((await client.beginEnrolment({ challenge: "c", enrolmentCode: "CODE" })).secret).toBe("AAAA");
    expect(JSON.parse(call(fetchMock, 0).init.body as string)).toEqual({ challenge: "c", enrolmentCode: "CODE", client: "web" });
    expect((await client.beginEnrolment({ password: "pw" })).secret).toBe("BBBB");
    expect(JSON.parse(call(fetchMock, 1).init.body as string)).toEqual({ password: "pw", client: "web" });
    expect(await client.confirmEnrolment({ code: "123456" })).toMatchObject({ user: { id: "u" } });                 // a voluntary enrolment also ends in a NEW session
    expect(await client.confirmEnrolment({ challenge: "c", code: "123456" })).toMatchObject({ user: { id: "u" } });
    expect(call(fetchMock, 2).url).toBe("https://x/api/v1/auth/mfa/enrol/confirm");
  });
});

describe("session gate (D-236)", () => {
  const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

  it("is created CLOSED and refuses every call locally: nothing is sent and the session-ended listener is not called", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ companies: [] }));
    const ended = vi.fn();
    const raw = createApiClient("https://x", fetchMock as unknown as typeof fetch, { onUnauthenticated: ended });
    const gate = createSessionGate();
    const gated = gateClient(raw, gate);
    expect(gate.isOpen()).toBe(false);
    await expect(gated.listCompanies()).rejects.toMatchObject({ status: 401, code: "session_locked" });
    await expect(gated.putProfile({} as never, 3)).rejects.toMatchObject({ status: 401, code: "session_locked" });
    await expect(gated.login("a", "b")).rejects.toMatchObject({ code: "session_locked" });     // a screen never signs in through the gated client
    expect(fetchMock).not.toHaveBeenCalled();
    expect(ended).not.toHaveBeenCalled();
  });

  it("passes calls through unchanged while open, and refuses again as soon as it is closed", async () => {
    const fetchMock = vi.fn().mockImplementation(async () => json({ companies: [{ id: "c1", nameAr: "a", nameEn: null }] }));
    const raw = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    const gate = createSessionGate();
    const gated = gateClient(raw, gate);
    gate.open();
    await expect(gated.listCompanies()).resolves.toEqual({ companies: [{ id: "c1", nameAr: "a", nameEn: null }] });
    expect(fetchMock).toHaveBeenCalledTimes(1);
    gate.close();
    await expect(gated.listCompanies()).rejects.toMatchObject({ code: "session_locked" });
    expect(fetchMock).toHaveBeenCalledTimes(1);
    gate.open();
    await gated.listCompanies();
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it("leaves the ungated client untouched (the session provider signs in through it) and keeps method identities stable", async () => {
    const fetchMock = vi.fn().mockImplementation(async () => json({ authenticated: false }));
    const raw = createApiClient("https://x", fetchMock as unknown as typeof fetch);
    const gate = createSessionGate();
    const gated = gateClient(raw, gate);
    await expect(raw.status()).resolves.toEqual({ authenticated: false });      // the gate is closed, the raw client still works
    expect(gated.listCompanies).toBe(gated.listCompanies);
    expect(gated.listCompanies).not.toBe(raw.listCompanies);
  });

  it("a 401 answered by the server through an open gate still reports the session end exactly once", async () => {
    const ended = vi.fn();
    const raw = createApiClient("https://x", vi.fn().mockImplementation(async () => json({ error: "unauthenticated" }, 401)) as unknown as typeof fetch, { onUnauthenticated: ended });
    const gate = createSessionGate();
    gate.open();
    await expect(gateClient(raw, gate).listCompanies()).rejects.toMatchObject({ status: 401, code: "unauthenticated" });
    expect(ended).toHaveBeenCalledTimes(1);
  });
});

describe("per-user preferences (W1-S6)", () => {
  const row = { key: "language", companyId: null, screen: null, value: "en", revision: 2, updatedAtUtc: "" };
  it.each([["web", "include"], ["desktop", "omit"]] as const)("%s client: If-Match revisions, scope query, CSRF header, bearer only for desktop", async (kind, credentials) => {
    const fetchMock = vi.fn().mockImplementation((url: string, init: RequestInit) => Promise.resolve(url.endsWith("/login") ? json({ user: { id: "u" }, token: "tok" }) : init.method === "DELETE" ? new Response(null, { status: 204 }) : json(url.endsWith("preferences") ? { preferences: [row] } : row)));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: kind });
    await client.login("a", "b");
    fetchMock.mockClear();
    expect(await client.listPreferences()).toEqual([row]);
    await client.getPreference("filters", "journal.list");
    await client.putPreference("language", undefined, "en", 0);
    await client.putPreference("columns", "coa", { visible: ["a"] }, 4);
    await client.deletePreference("columns", "coa", 5);
    const urls = fetchMock.mock.calls.map((c) => `${(c[1] as RequestInit).method} ${c[0]}`);
    expect(urls).toEqual(["GET https://x/api/v1/me/preferences", "GET https://x/api/v1/me/preferences/filters?screen=journal.list", "PUT https://x/api/v1/me/preferences/language", "PUT https://x/api/v1/me/preferences/columns?screen=coa", "DELETE https://x/api/v1/me/preferences/columns?screen=coa"]);
    const h = (n: number) => (call(fetchMock, n).init.headers as Record<string, string>);
    expect(h(2)["If-Match"]).toBe('"0"');
    expect(h(3)["If-Match"]).toBe('"4"');
    expect(h(4)["If-Match"]).toBe('"5"');
    expect(h(2)["X-Hasm-Request"]).toBe("1");
    expect(h(0)["X-Hasm-Request"]).toBeUndefined();
    expect(JSON.parse(call(fetchMock, 3).init.body as string)).toEqual({ value: { visible: ["a"] } });
    expect(call(fetchMock, 0).init.credentials).toBe(credentials);
    expect(h(0)["Authorization"]).toBe(kind === "desktop" ? "Bearer tok" : undefined);
  });

  it("is a background call: a 401, a step-up request and an enrolment refusal never end the session or open a prompt", async () => {
    const onUnauthenticated = vi.fn(); const onEnrolmentRequired = vi.fn(); const stepUp = vi.fn().mockResolvedValue(true);
    const answers = [json({ error: "unauthenticated" }, { status: 401 }), json({ error: "mfa_step_up_required" }, { status: 401 }), json({ error: "mfa_enrolment_required" }, { status: 403 }), json({ error: "revision_conflict", currentRevision: 9 }, { status: 412 })];
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(answers.shift()));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { onUnauthenticated, onEnrolmentRequired, stepUp });
    await expect(client.listPreferences()).rejects.toMatchObject({ status: 401 });
    await expect(client.listPreferences()).rejects.toMatchObject({ status: 401, code: "mfa_step_up_required" });
    await expect(client.listPreferences()).rejects.toMatchObject({ status: 403, code: "mfa_enrolment_required" });
    await expect(client.putPreference("language", undefined, "en", 1)).rejects.toMatchObject({ status: 412, details: { currentRevision: 9 } });
    expect(onUnauthenticated).not.toHaveBeenCalled();
    expect(onEnrolmentRequired).not.toHaveBeenCalled();
    expect(stepUp).not.toHaveBeenCalled();
    expect(fetchMock).toHaveBeenCalledTimes(4);
  });
});

describe("personal notes (W2-S8)", () => {
  const note = { id: "n1", title: "T", body: "B", companyId: null, revision: 2, createdAtUtc: "", updatedAtUtc: "" };
  it.each([["web", "include"], ["desktop", "omit"]] as const)("%s client: scope query, body, If-Match revisions, CSRF header, bearer only for desktop", async (kind, credentials) => {
    const fetchMock = vi.fn().mockImplementation((url: string, init: RequestInit) => Promise.resolve(url.endsWith("/login") ? json({ user: { id: "u" }, token: "tok" }) : init.method === "DELETE" ? new Response(null, { status: 204 }) : json(url.endsWith("/api/v1/me/notes") && init.method === "GET" ? { notes: [] } : note)));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: kind });
    await client.login("a", "b");
    fetchMock.mockClear();
    expect(await client.listNotes()).toEqual([]);
    await client.listNotes("personal");
    await client.listNotes({ companyId: "c 1" });
    await client.getNote("n1");
    await client.createNote({ title: "T", body: "B", companyId: "c1" });
    await client.updateNote("n1", { title: "T2", body: "B2" }, 4);
    await client.deleteNote("n1", 5);
    const urls = fetchMock.mock.calls.map((c) => `${(c[1] as RequestInit).method} ${c[0]}`);
    expect(urls).toEqual(["GET https://x/api/v1/me/notes", "GET https://x/api/v1/me/notes?global=true", "GET https://x/api/v1/me/notes?companyId=c%201", "GET https://x/api/v1/me/notes/n1", "POST https://x/api/v1/me/notes", "PUT https://x/api/v1/me/notes/n1", "DELETE https://x/api/v1/me/notes/n1"]);
    const h = (n: number) => (call(fetchMock, n).init.headers as Record<string, string>);
    expect(h(5)["If-Match"]).toBe('"4"');
    expect(h(6)["If-Match"]).toBe('"5"');
    expect(h(4)["X-Hasm-Request"]).toBe("1");
    expect(JSON.parse(call(fetchMock, 4).init.body as string)).toEqual({ title: "T", body: "B", companyId: "c1" });
    expect(call(fetchMock, 0).init.credentials).toBe(credentials);
    expect(h(0)["Authorization"]).toBe(kind === "desktop" ? "Bearer tok" : undefined);
  });

  it("a foreground refusal is an ApiError with the server code and the current revision (a stale save), and a 401 ends the session", async () => {
    const onUnauthenticated = vi.fn();
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(json({ error: "revision_conflict", currentRevision: 7 }, { status: 412 }))
      .mockResolvedValueOnce(json({ error: "unauthenticated" }, { status: 401 }));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: "web", onUnauthenticated });
    await expect(client.updateNote("n1", { title: "T", body: "B" }, 1)).rejects.toMatchObject({ status: 412, code: "revision_conflict", details: { currentRevision: 7 } });
    await expect(client.listNotes()).rejects.toMatchObject({ status: 401 });
    expect(onUnauthenticated).toHaveBeenCalledTimes(1);
  });
});

describe("flow mode policy (G7, D-321)", () => {
  it.each([["web", "include"], ["desktop", "omit"]] as const)("%s client: paths, bodies and If-Match revisions", async (kind, credentials) => {
    const draft = { id: "d1", revision: 3 };
    const fetchMock = vi.fn().mockImplementation((url: string, init: RequestInit) => Promise.resolve(url.endsWith("/login") ? json({ user: { id: "u" }, token: "tok" }) : json(url.includes("/policies") ? { policies: [] } : url.endsWith("/drafts") && init.method === "GET" ? { drafts: [] } : draft)));
    const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: kind });
    await client.login("a", "b");
    fetchMock.mockClear();
    expect(await client.listFlowModePolicies()).toEqual([]);
    await client.listFlowModePolicies("sales_outbound");
    expect(await client.listFlowModeDrafts()).toEqual([]);
    await client.getFlowModeDraft("d 1");
    const input = { flow: "sales_outbound", allowDirect: true, allowSeparate: false, reason: "r", acknowledgementText: null };
    await client.createFlowModeDraft(input);
    await client.updateFlowModeDraft("d1", input, 4);
    await client.submitFlowModeDraft("d1", 5);
    await client.approveFlowModeDraft("d1", 6);
    await client.rejectFlowModeDraft("d1", 7, "no");
    await client.cancelFlowModeDraft("d1", 8);
    const calls = fetchMock.mock.calls.map((c) => c as [string, RequestInit]);
    expect(calls.map((c) => `${c[1].method} ${c[0]}`)).toEqual([
      "GET https://x/api/v1/company/flow-mode/policies", "GET https://x/api/v1/company/flow-mode/policies?flow=sales_outbound", "GET https://x/api/v1/company/flow-mode/drafts", "GET https://x/api/v1/company/flow-mode/drafts/d%201",
      "POST https://x/api/v1/company/flow-mode/drafts", "PUT https://x/api/v1/company/flow-mode/drafts/d1", "POST https://x/api/v1/company/flow-mode/drafts/d1/submit", "POST https://x/api/v1/company/flow-mode/drafts/d1/approve",
      "POST https://x/api/v1/company/flow-mode/drafts/d1/reject", "POST https://x/api/v1/company/flow-mode/drafts/d1/cancel"]);
    const ifMatch = calls.map((c) => (c[1].headers as Record<string, string>)["If-Match"]);
    expect(ifMatch).toEqual([undefined, undefined, undefined, undefined, undefined, '"4"', '"5"', '"6"', '"7"', '"8"']);
    expect(JSON.parse(calls[5]![1].body as string)).toEqual(input);
    expect(JSON.parse(calls[8]![1].body as string)).toEqual({ reason: "no" });
    for (const c of calls) expect(c[1].credentials).toBe(credentials);
  });
});

describe("generic report transport (getJson / download)", () => {
  it("getJson sends cookie credentials on web, maps errors to ApiError and returns typed JSON", async () => {
    const web = vi.fn().mockImplementation(() => Promise.resolve(json({ rows: [1] })));
    const client = createApiClient("https://x", web as unknown as typeof fetch);
    expect(await client.getJson<{ rows: number[] }>("/api/v1/company/reports/x?a=1")).toEqual({ rows: [1] });
    expect(call(web).url).toBe("https://x/api/v1/company/reports/x?a=1");
    expect(call(web).init.credentials).toBe("include");
    const failing = vi.fn().mockImplementation(() => Promise.resolve(json({ error: "forbidden" }, { status: 403 })));
    await expect(createApiClient("https://x", failing as unknown as typeof fetch).getJson("/api/v1/me/x")).rejects.toMatchObject({ status: 403 });
  });

  it("download returns the blob with the same rules and ApiError on failure", async () => {
    const ok = vi.fn().mockImplementation(() => Promise.resolve(new Response("a,b", { headers: { "Content-Type": "text/csv" } })));
    const client = createApiClient("https://x", ok as unknown as typeof fetch);
    expect(await (await client.download("/api/v1/company/receivables/ageing?format=csv")).text()).toBe("a,b");
    expect((call(ok).init.headers as Record<string, string>).Accept).toBe("text/csv");
    const bad = vi.fn().mockImplementation(() => Promise.resolve(json({ error: "statement_source_not_registered" }, { status: 409 })));
    await expect(createApiClient("https://x", bad as unknown as typeof fetch).download("/api/v1/company/x")).rejects.toMatchObject({ status: 409 });
  });

  it("refuses paths outside company and me routes, dot segments and absolute URLs before any request", async () => {
    const f = vi.fn();
    const client = createApiClient("https://x", f as unknown as typeof fetch);
    for (const p of ["/api/v1/auth/login", "https://evil/api/v1/company/x", "//evil/api/v1/company/x", "/api/v1/company/../auth/x", "/api/v1/company/%2e%2e/x", "api/v1/company/x", "/api/v1/company/a\\b"]) {
      await expect(client.getJson(p)).rejects.toMatchObject({ status: 400 });
      await expect(client.download(p)).rejects.toMatchObject({ status: 400 });
    }
    expect(f).not.toHaveBeenCalled();
  });
});

describe("aggregation read guard and statement CSV upload (Q-C2)", () => {
  it("allows exactly the aggregation trial-balance route (with query) and nothing else under /api/v1/aggregation", async () => {
    const f = vi.fn().mockImplementation(() => Promise.resolve(json({ rows: [] })));
    const client = createApiClient("https://x", f as unknown as typeof fetch);
    await client.getJson("/api/v1/aggregation/trial-balance?from=2026-01-01&to=2026-12-31");
    expect(call(f).url).toBe("https://x/api/v1/aggregation/trial-balance?from=2026-01-01&to=2026-12-31");
    for (const p of ["/api/v1/aggregation/other", "/api/v1/aggregation/trial-balance/x", "/api/v1/aggregation/trial-balance#x", "/api/v1/aggregation/trial-balance?a=b c", "/api/v1/aggregation/../auth/x"]) {
      await expect(client.getJson(p)).rejects.toMatchObject({ status: 400, code: "path_not_allowed" });
    }
    expect(f).toHaveBeenCalledTimes(1);
  });

  const ID = "0b8f5a3e-1c2d-4e5f-8a9b-0c1d2e3f4a5b";
  it("postStatementCsv sends raw text/csv with X-Hasm-Request, cookie on web, bearer on desktop, and keeps the status", async () => {
    const web = vi.fn().mockImplementation(() => Promise.resolve(json({ created: 2 }, { status: 201 })));
    const file = new Blob(["a,b\n1,2"], { type: "text/csv" });
    const r = await createApiClient("https://x", web as unknown as typeof fetch).postStatementCsv<{ created: number }>(ID, file);
    expect(r).toEqual({ status: 201, body: { created: 2 } });
    const c = call(web);
    expect(c.url).toBe(`https://x/api/v1/company/bank-reconciliation/accounts/${ID}/statements`);
    expect(c.init.method).toBe("POST");
    expect(c.init.body).toBe(file);
    expect(c.init.credentials).toBe("include");
    expect(c.init.headers as Record<string, string>).toMatchObject({ "Content-Type": "text/csv", "X-Hasm-Request": "1" });
    expect((c.init.headers as Record<string, string>).Authorization).toBeUndefined();

    const desk = vi.fn()
      .mockImplementationOnce(() => Promise.resolve(json({ user: { id: "u" }, token: "tok" })))
      .mockImplementation(() => Promise.resolve(json({ created: 0 }, { status: 200 })));
    const dc = createApiClient("https://x", desk as unknown as typeof fetch, { client: "desktop" });
    await dc.login("a", "b");
    expect((await dc.postStatementCsv(ID, file)).status).toBe(200);
    const d = call(desk, 1);
    expect(d.init.credentials).toBe("omit");
    expect((d.init.headers as Record<string, string>).Authorization).toBe("Bearer tok");
  });

  it("postStatementCsv refuses a bad id or an oversize file before any request, and maps errors like other calls (403 enrolment hook, 401 hook)", async () => {
    const f = vi.fn().mockImplementation(() => Promise.resolve(json({ error: "mfa_enrolment_required" }, { status: 403 })));
    const onEnrolmentRequired = vi.fn();
    const client = createApiClient("https://x", f as unknown as typeof fetch, { onEnrolmentRequired });
    await expect(client.postStatementCsv("../x", new Blob(["a"]))).rejects.toMatchObject({ status: 400, code: "path_not_allowed" });
    await expect(client.postStatementCsv(ID, { size: 10 * 1024 * 1024 + 1 } as Blob)).rejects.toMatchObject({ status: 413 });
    expect(f).not.toHaveBeenCalled();
    await expect(client.postStatementCsv(ID, new Blob(["a"]))).rejects.toMatchObject({ status: 403, code: "mfa_enrolment_required" });
    expect(onEnrolmentRequired).toHaveBeenCalledTimes(1);
    const unauth = vi.fn().mockImplementation(() => Promise.resolve(json({ error: "unauthorized" }, { status: 401 })));
    const onUnauthenticated = vi.fn();
    await expect(createApiClient("https://x", unauth as unknown as typeof fetch, { onUnauthenticated }).postStatementCsv(ID, new Blob(["a"]))).rejects.toMatchObject({ status: 401 });
    expect(onUnauthenticated).toHaveBeenCalledTimes(1);
  });
});
