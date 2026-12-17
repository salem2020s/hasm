// @vitest-environment jsdom
// CLEARANCE-C2 R-8 (Q-L34/Q-L35-1): `postRawJson` sends the caller's string UNCHANGED, so the exact decimal of a Match body is never re-serialised through a float.
import { describe, expect, it, vi } from "vitest";
import { ApiError, createApiClient, type ClientKind } from "../index";
import { buildMatchBody } from "./matchBody";

const S = "11111111-2222-3333-4444-555555555555", J = "66666666-7777-8888-9999-000000000000";
function harness(kind: ClientKind, answer: () => Response = () => new Response("{}", { headers: { "Content-Type": "application/json" } })) {
  const sent: { url: string; method: string; headers: Record<string, string>; credentials?: RequestCredentials; body: unknown }[] = [];
  const fetchMock = vi.fn().mockImplementation(async (url: string, init: RequestInit) => {
    sent.push({ url, method: init.method ?? "GET", headers: { ...(init.headers as Record<string, string>) }, credentials: init.credentials, body: init.body });
    if (url.endsWith("/api/v1/auth/login")) return new Response(JSON.stringify({ user: { id: "u", login: "l", displayName: "d", isIdentityAdministrator: false }, token: "tok" }), { headers: { "Content-Type": "application/json" } });
    return answer();
  });
  return { client: createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: kind, onUnauthenticated: vi.fn() }), sent, fetchMock };
}

describe.each(["web", "desktop"] as ClientKind[])("postRawJson on the %s client", (kind) => {
  it.each(["0.1", "0.2", "0.1234", "250.00", "1234567890123.1234"])("sends the body string byte for byte (amount %s stays an unquoted JSON number)", async (amount) => {
    const h = harness(kind);
    await h.client.login("l", "p");
    const body = buildMatchBody(S, J, amount);
    await h.client.postRawJson(`/api/v1/company/bank-reconciliation/sessions/${S}/matches`, body);
    const r = h.sent.at(-1)!;
    expect(r.body).toBe(body);                                                          // identical string, no JSON.stringify of a string, no Number
    expect(typeof r.body).toBe("string");
    expect((r.body as string).includes(`"amount":${amount}}`)).toBe(true);
    expect(r.method).toBe("POST");
    expect(r.headers["Content-Type"]).toBe("application/json");
    expect(r.headers["X-Hasm-Request"]).toBe("1");
    expect(r.credentials).toBe(kind === "web" ? "include" : "omit");
    expect(r.headers["Authorization"]).toBe(kind === "web" ? undefined : "Bearer tok");
  });

  it("refuses a path outside the company routes before any request and surfaces a server refusal unchanged", async () => {
    const h = harness(kind, () => new Response(JSON.stringify({ error: "match_invalid" }), { status: 422, headers: { "Content-Type": "application/json" } }));
    await expect(h.client.postRawJson("/api/v1/admin/users", "{}")).rejects.toMatchObject({ status: 400, code: "path_not_allowed" });
    expect(h.fetchMock).not.toHaveBeenCalled();
    const e = await h.client.postRawJson("/api/v1/company/bank-reconciliation/sessions/x/matches", "{}").catch((x) => x);
    expect(e).toBeInstanceOf(ApiError);
    expect((e as ApiError).status).toBe(422);
    expect((e as ApiError).code).toBe("match_invalid");
  });
});

// Q-L34 review M1: the shared generic guard refuses dot-segments in every encoding mix and encoded separators, for EVERY generic method, before any request.
describe.each(["web", "desktop"] as ClientKind[])("generic path guard on the %s client", (kind) => {
  const bad = ["/api/v1/company/.%2e/admin/users", "/api/v1/company/%2e./admin/users", "/api/v1/company/%2E%2e/admin/users", "/api/v1/company/./x", "/api/v1/company/a%2fb", "/api/v1/company/a%5Cb", "/api/v1/company/%2e%2e/x"];
  const methods: [string, (c: ReturnType<typeof harness>["client"], p: string) => Promise<unknown>][] = [
    ["getJson", (c, p) => c.getJson(p)], ["download", (c, p) => c.download(p)],
    ["ops", (c, p) => c.ops({ method: "POST", path: p })], ["postRawJson", (c, p) => c.postRawJson(p, "{}")],
  ];
  for (const [name, call] of methods) for (const p of bad) it(`${name} refuses ${p} with 400 path_not_allowed and sends nothing`, async () => {
    const h = harness(kind);
    await expect(call(h.client, p)).rejects.toMatchObject({ status: 400, code: "path_not_allowed" });
    expect(h.fetchMock).not.toHaveBeenCalled();
  });
  it("still accepts an ordinary encoded segment and a dotted name", async () => {
    const h = harness(kind);
    await h.client.getJson("/api/v1/company/items/a%20b/v1.2");
    expect(h.fetchMock).toHaveBeenCalledTimes(1);
  });
});
