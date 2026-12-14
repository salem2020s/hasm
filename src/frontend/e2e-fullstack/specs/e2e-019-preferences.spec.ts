import { expect, test, apiContext, signInApi, selectCompany, API_HEADERS, apiUrl, state } from "../support";

/**
 * E2E-019 user preferences through the REAL API (`/api/v1/me/preferences`, D-297), no mocked response. Exactly what `PreferenceEndpoints` and `UserPreferenceService` implement: the user is always the session's user
 * (per-user isolation), `If-Match` is mandatory for writes (428 when absent, 412 `revision_conflict` with `currentRevision` when stale, "0" = create), the key registry and the value schema refuse an unknown key (`unknown_key`) and an
 * out-of-range value (`invalid_value`), a malformed scope is `invalid_scope`, a company the user is not a member of is 403, and nothing is readable without a session (401). The key used is `pageSize` (enum "25","50","100","200").
 * Cleans up the rows it creates (DELETE with the revision) so it works alone and in any suite order.
 */
const KEY = "pageSize";
const url = (suffix = "") => apiUrl(`/api/v1/me/preferences${suffix}`);
const im = (rev: number | string) => ({ ...API_HEADERS, "if-match": `"${rev}"` });

/** The revision of the caller's row (0 when there is none), so the scenario does not depend on what an earlier scenario left behind. */
async function revisionOf(api: Awaited<ReturnType<typeof apiContext>>): Promise<number> {
  const r = await api.get(url(`/${KEY}`));
  if (r.status() === 404) return 0;
  expect(r.status()).toBe(200);
  return (await r.json()).revision as number;
}

async function clear(api: Awaited<ReturnType<typeof apiContext>>) {
  const rev = await revisionOf(api);
  if (rev > 0) expect((await api.delete(url(`/${KEY}`), { headers: im(rev) })).status(), "cleanup").toBe(204);
}

test("E2E-019a preferences: read, write an allowed key, read back, revision rules, refusals and no session", async () => {
  // no session: nothing is readable or writable
  const anon = await apiContext();
  expect((await anon.get(url())).status()).toBe(401);
  expect((await anon.put(url(`/${KEY}`), { headers: im(0), data: { value: "50" } })).status()).toBe(401);
  await anon.dispose();

  const api = await apiContext();
  await signInApi(api, "admin");
  await clear(api);

  const listed = await api.get(url());
  expect(listed.status()).toBe(200);
  expect(Array.isArray((await listed.json()).preferences)).toBe(true);
  expect((await api.get(url(`/${KEY}`))).status(), "no row yet: the default applies").toBe(404);

  // write needs If-Match
  expect((await api.put(url(`/${KEY}`), { headers: API_HEADERS, data: { value: "50" } })).status()).toBe(428);
  const created = await api.put(url(`/${KEY}`), { headers: im(0), data: { value: "50" } });
  expect(created.status(), await created.text()).toBe(200);
  expect(created.headers()["etag"]).toBe('"1"');
  expect(await created.json()).toMatchObject({ key: KEY, value: "50", revision: 1 });

  // read back
  const back = await api.get(url(`/${KEY}`));
  expect(back.status()).toBe(200);
  expect(await back.json()).toMatchObject({ key: KEY, value: "50", revision: 1 });

  // creating again with "0" is a stale write: 412 with the current revision
  const stale = await api.put(url(`/${KEY}`), { headers: im(0), data: { value: "100" } });
  expect(stale.status()).toBe(412);
  expect(await stale.json()).toEqual({ error: "revision_conflict", currentRevision: 1 });
  const updated = await api.put(url(`/${KEY}`), { headers: im(1), data: { value: "100" } });
  expect(updated.status()).toBe(200);
  expect(await updated.json()).toMatchObject({ value: "100", revision: 2 });

  // refusals (the exact codes of the service)
  expect(await (await api.put(url(`/${KEY}`), { headers: im(2), data: { value: "7" } })).json()).toEqual({ error: "invalid_value" });
  expect((await api.put(url(`/${KEY}`), { headers: im(2), data: { value: "7" } })).status()).toBe(400);
  expect((await api.put(url(`/${KEY}`), { headers: im(2), data: { value: 50 } })).status(), "a number is not one of the enum strings").toBe(400);
  expect((await api.put(url(`/${KEY}`), { headers: im(2), data: {} })).status(), "no value").toBe(400);
  const unknownKey = await api.put(url("/notARealKey"), { headers: im(0), data: { value: "x" } });
  expect(unknownKey.status()).toBe(400);
  expect(await unknownKey.json()).toEqual({ error: "unknown_key" });
  expect((await api.get(url("/notARealKey"))).status()).toBe(400);
  expect((await api.put(url(`/${KEY}`), { headers: { ...API_HEADERS, "if-match": "abc" }, data: { value: "50" } })).status(), "malformed If-Match").toBe(400);
  // scope rules: this key has no company or screen scope; unknown query parameters are refused
  expect(await (await api.get(url(`/${KEY}?companyId=${state.companyA.id}`))).json()).toEqual({ error: "invalid_scope" });
  expect((await api.get(url(`/${KEY}?screen=x`))).status()).toBe(400);
  expect((await api.get(url("?bogus=1"))).status()).toBe(400);
  expect((await api.get(url("?companyId=not-a-guid"))).status()).toBe(400);
  // the value did not change by any refused write
  expect(await (await api.get(url(`/${KEY}`))).json()).toMatchObject({ value: "100", revision: 2 });

  // a stale delete is refused, a current one resets to the default
  expect((await api.delete(url(`/${KEY}`), { headers: im(1) })).status()).toBe(412);
  expect((await api.delete(url(`/${KEY}`), { headers: API_HEADERS })).status(), "delete needs If-Match").toBe(428);
  expect((await api.delete(url(`/${KEY}`), { headers: im(2) })).status()).toBe(204);
  expect((await api.get(url(`/${KEY}`))).status()).toBe(404);
  await api.dispose();
});

test("E2E-019b preferences are per user: another user neither sees nor changes them, and a company the user is not a member of is refused", async () => {
  const admin = await apiContext();
  await signInApi(admin, "admin");
  await clear(admin);
  const other = await apiContext();
  await signInApi(other, "nobody");
  await clear(other);

  expect((await admin.put(url(`/${KEY}`), { headers: im(0), data: { value: "200" } })).status()).toBe(200);
  // the other user has NO row (404), and his own write starts at revision 1 independent of the administrator's row
  expect((await other.get(url(`/${KEY}`))).status()).toBe(404);
  const mine = await other.put(url(`/${KEY}`), { headers: im(0), data: { value: "25" } });
  expect(mine.status()).toBe(200);
  expect(await mine.json()).toMatchObject({ value: "25", revision: 1 });
  expect(await (await admin.get(url(`/${KEY}`))).json()).toMatchObject({ value: "200", revision: 1 });   // untouched
  // nothing in the request can name another user: the list holds only the caller's rows
  const otherKeys = ((await (await other.get(url())).json()).preferences as { key: string; value: unknown }[]).filter((p) => p.key === KEY);
  expect(otherKeys).toHaveLength(1);
  expect(otherKeys[0]!.value).toBe("25");

  // company-scoped keys: a company the user belongs to is accepted (a row may exist from an earlier scenario), one he does not belong to is refused for read and list
  expect((await selectCompany(admin, state.companyA.id)).status()).toBe(200);
  // accepted = never 403: 404 when no row exists, 200 when an earlier scenario of the suite (E2E-015, Notification Center) left its seen watermark for this user and company; the scenario must not depend on suite order
  expect([200, 404], "a member's company is accepted").toContain((await admin.get(url(`/notificationsSeen?companyId=${state.companyA.id}`))).status());
  expect((await admin.get(url(`/notificationsSeen?companyId=${state.companyB.id}`))).status(), "not a member of company B").toBe(403);
  expect((await admin.get(url(`?companyId=${state.companyB.id}`))).status()).toBe(403);

  await clear(admin);
  await clear(other);
  await admin.dispose();
  await other.dispose();
});
