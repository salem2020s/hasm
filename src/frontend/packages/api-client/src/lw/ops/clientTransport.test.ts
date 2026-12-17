// Q-L11 production OpsTransport (Q-L14): the route guard over an injected source. The `createApiClient(...).ops` source (api-client index.ts) and its web/desktop
// tests are HELD on branch local/q-l14-held-ui-mod until the UI-MOD-BATCH-1 reservation of index.ts is resolved.
import { describe, expect, it, vi } from "vitest";
import { ApiError } from "../../index";
import { createOpsTransport, createPrintTemplateAdapter, createRecurringAdapter, OPS_ROUTE_PREFIXES, type OpsRequest, type OpsSource } from "../index";

const G = "11111111-2222-3333-4444-555555555555";
const code = async (p: Promise<unknown>) => { try { await p; } catch (e) { return e instanceof ApiError ? `${e.status} ${e.code}` : `other ${String(e)}`; } return "resolved"; };
const source = () => { const ops = vi.fn(async (_req: OpsRequest): Promise<unknown> => ({ ok: true })); return { ops, src: { ops } as unknown as OpsSource }; };

describe("Q-L11 production OpsTransport route guard", () => {
  it("accepts exactly the three operate route families and forwards the request unchanged", async () => {
    const { ops, src } = source();
    const t = createOpsTransport(src);
    for (const p of OPS_ROUTE_PREFIXES) await expect(t.request({ method: "GET", path: `${p}/${G}` })).resolves.toEqual({ ok: true });
    await createPrintTemplateAdapter(t).retire(G, 3);
    expect(ops).toHaveBeenCalledTimes(4);
    expect(ops.mock.calls.at(-1)![0]).toMatchObject({ method: "POST", path: `/api/v1/company/print/templates/${G}/retire`, ifMatch: 3 });
  });

  it("refuses every other path, traversal and method with 400 path_not_allowed before any call", async () => {
    const { ops, src } = source();
    const t = createOpsTransport(src);
    for (const path of ["/api/v1/company/journal", "/api/v1/company/recurringX", "/api/v1/company/recurring/../journal", "/api/v1/company/recurring/%2e%2e/x", "/api/v1/company/recurring/.%2e/journal", "/api/v1/company/recurring/%2e./journal", "/api/v1/company/recurring/%2E/x", "/api/v1/company/recurring/./x", "/api/v1/company/recurring%2f..%2fjournal", "/api/v1/company/recurring/a%5cb", "/api/v1/admin/users", "https://evil/api/v1/company/recurring", "/api/v1/company/recurring/a b", "/api/v1/company/recurring\\x", "/api/v1/company/recurring#x"])
      expect(await code(t.request({ method: "GET", path })), path).toBe("400 path_not_allowed");
    expect(await code(t.request({ method: "DELETE" as "GET", path: OPS_ROUTE_PREFIXES[0] }))).toBe("400 path_not_allowed");
    expect(ops).not.toHaveBeenCalled();
  });

  it("refuses whitespace, a backslash or a hash anywhere in an otherwise allowed path (dedicated guard clause)", async () => {
    const { ops, src } = source();
    const t = createOpsTransport(src);
    const base = `${OPS_ROUTE_PREFIXES[2]}/${G}`;
    for (const path of [`${base} `, ` ${base}`, `${base}\t`, `${base}\n`, `${base}\u00a0`, `${base}\u2028`, `${OPS_ROUTE_PREFIXES[0]}/a b`, `${base}\\x`, `${base}\\..\\journal`, `${OPS_ROUTE_PREFIXES[1]}\\${G}`, `${base}#x`, `${base}/#/..`, `${base}?a=1#frag`, `${base}?a=b c`, `${base}?a=\\`]) {
      expect(await code(t.request({ method: "GET", path })), JSON.stringify(path)).toBe("400 path_not_allowed");
    }
    await expect(t.request({ method: "GET", path: `${base}?a=1&b=2` })).resolves.toEqual({ ok: true });   // the same path without them still passes
    expect(ops).toHaveBeenCalledTimes(1);
  });

  it("passes the source's refusal through unchanged and exposes no retry route", async () => {
    const t = createOpsTransport({ ops: async () => { throw new ApiError(501, "recurring_retry_not_available"); } } as unknown as OpsSource);
    expect(await code(t.request({ method: "GET", path: "/api/v1/company/recurring/templates" }))).toBe("501 recurring_retry_not_available");
    expect((createRecurringAdapter(t) as unknown as Record<string, unknown>)["retryRun"]).toBeUndefined();
  });
});
