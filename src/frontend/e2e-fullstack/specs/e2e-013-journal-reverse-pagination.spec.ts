import { expect, test, signedInContext, API_HEADERS, apiUrl, apiContext, state, createNextFiscalYear } from "../support";
import type { APIRequestContext } from "@playwright/test";

/**
 * E2E-013 journal create / post / reverse and list pagination through the REAL API (no mocked response). A ledger user (own role incl. `company.journal.reverse`, own user) creates five drafts in
 * company A's own its own fiscal year (the next one contiguous with the live state), the list is read page by page (limit 2: pages of 2, 2, 1, disjoint, `total` 5, a page past the end is empty), one entry is posted, then
 * reversed: the reversal is drafted (type reversal, `reversesId`, swapped debit and credit, same total), submitted and posted, the original becomes `reversed`. Guards: reversing the reversal and
 * reversing the original again are refused `entry_not_reversible`, a reversal dated before its original is `reversal_before_original`, a missing If-Match is 428.
 */
const POSTER = { login: "e2e.ledger", password: "E2e-Ledger-Pw-2033!x", name: "E2E Ledger User" };
const TAG = "E2E-013";

const ifMatch = (rev: number | string) => ({ ...API_HEADERS, "if-match": `"${rev}"` });
const revOf = (r: { headers(): Record<string, string> }) => Number((r.headers()["etag"] ?? "").replace(/"/g, ""));

async function ok(r: Awaited<ReturnType<APIRequestContext["get"]>>, what: string, status = 200) {
  expect(r.status(), `${what}: ${await r.text()}`).toBe(status);
  return r;
}

test("E2E-013 five drafts are listed page by page; an entry is posted and reversed (reversal drafted, posted, original reversed); reversal guards refuse with documented codes", async ({ context }) => {
  await signedInContext(context);
  const admin = context.request;
  const get = (p: string) => admin.get(apiUrl(p));

  const settings = await (await ok(await get("/api/v1/company/settings"), "settings")).json();
  if (!settings.settings.timeZone) await ok(await admin.put(apiUrl("/api/v1/company/settings"), { headers: ifMatch(settings.revision), data: { ...settings.settings, timeZone: "UTC" } }), "set time zone");
  const cur = await (await ok(await get("/api/v1/company/currencies"), "currencies")).json();
  if (!cur.baseCurrencySelected) {
    const sar = (cur.currencies as { code: string; revision: number }[]).find((c) => c.code === "SAR");
    await ok(await admin.put(apiUrl("/api/v1/company/currencies/SAR"), { headers: ifMatch(sar?.revision ?? 0), data: { enabled: true, isBase: true } }), "set base currency");
  }
  const year = await createNextFiscalYear(admin, "FY-E2E-013");
  const Y = year.startDate.slice(0, 4);   // every entry date below lies in February of this year

  const accounts = (await (await get("/api/v1/company/accounts")).json()).accounts as { id: string; type: string; isGroup: boolean; isActive?: boolean; currencyPolicy?: string }[];
  const postable = (type: string) => accounts.find((a) => a.type === type && !a.isGroup && a.isActive !== false && (a.currencyPolicy === undefined || ["base", "any"].includes(a.currencyPolicy)));
  const debit = postable("asset"), credit = postable("revenue");
  expect(debit && credit, "the generic chart offers a postable asset and revenue account").toBeTruthy();
  const branches = (await (await ok(await get("/api/v1/company/branches"), "branches")).json()).branches as { id: string; isMain: boolean }[];
  const branchId = (branches.find((b) => b.isMain) ?? branches[0])!.id;

  const roleId = (await (await ok(await admin.post(apiUrl("/api/v1/access/roles"), { headers: API_HEADERS, data: { name: "E2E Ledger User", permissions: ["company.journal.view", "company.journal.create", "company.journal.update", "company.journal.submit", "company.journal.post", "company.journal.reverse", "company.accounts.view", "company.fiscalyears.view"] } }), "ledger role", 201)).json()).id as string;
  const userBody = await (await ok(await admin.post(apiUrl("/api/v1/admin/users"), { headers: API_HEADERS, data: { login: POSTER.login, displayName: POSTER.name, password: POSTER.password, isIdentityAdministrator: false } }), "ledger user", 201)).json();
  const userId = (userBody.user?.id ?? userBody.id) as string;
  await ok(await admin.post(apiUrl("/api/v1/access/members"), { headers: API_HEADERS, data: { login: POSTER.login } }), "membership", 201);
  await ok(await admin.post(apiUrl("/api/v1/access/assignments"), { headers: API_HEADERS, data: { userId, roleId, scope: "company" } }), "assignment", 201);

  const user = await apiContext();
  expect((await user.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { login: POSTER.login, password: POSTER.password, client: "web" } })).status(), "password step").toBe(200);
  expect((await user.post(apiUrl("/api/v1/session/company"), { headers: API_HEADERS, data: { companyId: state.companyA.id } })).status(), "select company A").toBe(200);

  const input = (date: string, amount: string, text: string) => ({ entryDate: date, description: text, branchId, lines: [{ accountId: debit!.id, debit: amount }, { accountId: credit!.id, credit: amount }] });
  const create = async (date: string, amount: string, text: string) => {
    const r = await ok(await user.post(apiUrl("/api/v1/company/journal"), { headers: API_HEADERS, data: input(date, amount, text) }), `create ${text}`, 201);
    return { id: (await r.json()).entry.id as string, revision: revOf(r) };
  };
  const toPosted = async (e: { id: string; revision: number }, text: string) => {
    const sub = await ok(await user.post(apiUrl(`/api/v1/company/journal/${e.id}/submit`), { headers: ifMatch(e.revision) }), `submit ${text}`);
    return (await (await ok(await user.post(apiUrl(`/api/v1/company/journal/${e.id}/post`), { headers: ifMatch(revOf(sub)) }), `post ${text}`)).json()).entry;
  };

  // ---- (1) five drafts, listed page by page (the filter keeps this scenario's entries apart from any other)
  const created = [];
  for (let i = 1; i <= 5; i++) created.push(await create(`${Y}-02-0${i}`, `${i * 10}.0000`, `${TAG} draft ${i}`));
  const page = async (offset: number) => (await (await ok(await user.get(apiUrl(`/api/v1/company/journal?q=${TAG}&limit=2&offset=${offset}`)), `list offset ${offset}`)).json()) as { entries: { id: string; description: string }[]; total: number; offset: number; limit: number };
  const [p1, p2, p3, p4] = [await page(0), await page(2), await page(4), await page(6)];
  expect([p1.entries.length, p2.entries.length, p3.entries.length, p4.entries.length], "pages of 2, 2, 1 and an empty page past the end").toEqual([2, 2, 1, 0]);
  expect([p1.total, p2.total, p3.total, p4.total], "total is the same on every page").toEqual([5, 5, 5, 5]);
  expect([p1.limit, p2.offset]).toEqual([2, 2]);
  const seen = [...p1.entries, ...p2.entries, ...p3.entries].map((e) => e.id);
  expect(new Set(seen).size, "pages are disjoint").toBe(5);
  expect([...seen].sort(), "the union of the pages is exactly the five drafts").toEqual(created.map((c) => c.id).sort());
  expect((await user.get(apiUrl("/api/v1/company/journal?status=bogus"))).status(), "an unknown status filter is refused").toBe(400);

  // ---- (2) post one entry, reverse it: the reversal is a drafted counter-entry
  const original = await toPosted(created[2]!, "entry 3");
  expect(original).toMatchObject({ status: "posted", baseTotal: "30.0000", type: "normal" });
  const noHeader = await user.post(apiUrl(`/api/v1/company/journal/${original.id}/reverse`), { headers: API_HEADERS, data: { entryDate: `${Y}-02-20` } });
  expect(noHeader.status(), "If-Match is required").toBe(428);
  const early = await user.post(apiUrl(`/api/v1/company/journal/${original.id}/reverse`), { headers: ifMatch(original.revision), data: { entryDate: `${Y}-02-01`, description: `${TAG} too early` } });
  expect(early.status(), "a reversal dated before its original").toBe(409);
  expect(await early.json()).toMatchObject({ error: "reversal_before_original" });

  const drafted = await (await ok(await user.post(apiUrl(`/api/v1/company/journal/${original.id}/reverse`), { headers: ifMatch(original.revision), data: { entryDate: `${Y}-02-20`, description: `${TAG} reversal` } }), "reverse")).json();
  expect(drafted.entry).toMatchObject({ status: "draft", type: "reversal", reversesId: original.id, baseTotal: "30.0000", entryDate: `${Y}-02-20` });
  const origLines = (await (await ok(await user.get(apiUrl(`/api/v1/company/journal/${original.id}`)), "read original")).json()).lines as { debit: string; credit: string; accountId: string }[];
  expect(drafted.lines.map((l: { accountId: string; debit: string; credit: string }) => `${l.accountId}:${l.debit}/${l.credit}`), "debit and credit are swapped").toEqual(origLines.map((l) => `${l.accountId}:${l.credit}/${l.debit}`));
  const twice = await user.post(apiUrl(`/api/v1/company/journal/${original.id}/reverse`), { headers: ifMatch(original.revision), data: { entryDate: `${Y}-02-21` } });
  expect(twice.status(), "the original already has a pending reversal").toBe(409);
  expect(["already_reversed", "entry_not_reversible"]).toContain((await twice.json()).error);

  // ---- (3) the reversal is submitted and posted: the original becomes reversed; neither can be reversed again
  const posted = await toPosted({ id: drafted.entry.id, revision: drafted.entry.revision }, "reversal");
  expect(posted).toMatchObject({ status: "posted", type: "reversal", reversesId: original.id });
  const originalAfter = (await (await ok(await user.get(apiUrl(`/api/v1/company/journal/${original.id}`)), "read original")).json()).entry;
  expect(originalAfter.status, "the original is reversed").toBe("reversed");
  for (const target of [{ id: original.id, revision: originalAfter.revision }, { id: posted.id, revision: posted.revision }]) {
    const again = await user.post(apiUrl(`/api/v1/company/journal/${target.id}/reverse`), { headers: ifMatch(target.revision), data: { entryDate: `${Y}-02-25` } });
    expect(again.status()).toBe(409);
    expect(await again.json()).toMatchObject({ error: "entry_not_reversible" });
  }
  const reversedList = await (await ok(await user.get(apiUrl(`/api/v1/company/journal?q=${TAG}&status=reversed`)), "list reversed")).json();
  expect(reversedList.entries.map((e: { id: string }) => e.id)).toEqual([original.id]);
  await user.dispose();
});
