import { describe, expect, it, vi } from "vitest";
import { ApiError, createApiClient } from "./index";

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const summary = { companyId: "company", unread: 2 };

describe("notification transport", () => {
  it.each(["web", "desktop"] as const)("revalidates with an ETag and reads a bodyless 304 (%s)", async (client) => {
    const fetch = vi.fn<typeof globalThis.fetch>()
      .mockResolvedValueOnce(json({ user: { id: "user" }, token: "bearer" }))
      .mockResolvedValueOnce(new Response(JSON.stringify(summary), { headers: { ETag: '"v1"' } }))
      .mockResolvedValueOnce(new Response(null, { status: 304 }));
    const api = createApiClient("https://hasm.test", fetch, { client });
    await api.login("user", "password");
    expect(await api.inboxSummary()).toEqual({ status: 200, summary, etag: '"v1"' });
    expect(await api.inboxSummary('"v1"')).toEqual({ status: 304 });
    const [url, options] = fetch.mock.calls[2]!;
    expect(url).toBe("https://hasm.test/api/v1/company/inbox/summary");
    expect(options).toMatchObject({ credentials: client === "web" ? "include" : "omit", headers: { "If-None-Match": '"v1"' } });
    expect(new Headers(options?.headers).get("Authorization")).toBe(client === "desktop" ? "Bearer bearer" : null);
  });

  it("uses the current company on the preference path and keeps CSRF and If-Match", async () => {
    const fetch = vi.fn<typeof globalThis.fetch>().mockResolvedValueOnce(json({ revision: 3 })).mockResolvedValueOnce(json({ error: "revision_conflict" }, 412));
    const api = createApiClient("https://hasm.test", fetch);
    await api.getNotificationPreference("notificationsMute", "company");
    await expect(api.putNotificationPreference("notificationsMute", "company", { categories: ["alerts"] }, 3))
      .rejects.toMatchObject({ status: 412, code: "revision_conflict" } satisfies Partial<ApiError>);
    expect(fetch).toHaveBeenLastCalledWith("https://hasm.test/api/v1/me/preferences/notificationsMute?companyId=company", expect.objectContaining({
      method: "PUT", headers: expect.objectContaining({ "X-Hasm-Request": "1", "If-Match": '"3"' }), body: '{"value":{"categories":["alerts"]}}',
    }));
  });

  it("announces only successful source decisions and preserves refusals", async () => {
    const fetch = vi.fn<typeof globalThis.fetch>().mockResolvedValueOnce(json({ error: "forbidden" }, 403)).mockResolvedValueOnce(json({}));
    const api = createApiClient("https://hasm.test", fetch);
    const changed = vi.fn();
    const unsubscribe = api.subscribeInboxDecisions(changed);
    await expect(api.approveImport("batch", null, 2)).rejects.toMatchObject({ status: 403 });
    expect(changed).not.toHaveBeenCalled();
    await api.approveImport("batch", null, 2);
    expect(changed).toHaveBeenCalledOnce();
    unsubscribe();
  });
});
