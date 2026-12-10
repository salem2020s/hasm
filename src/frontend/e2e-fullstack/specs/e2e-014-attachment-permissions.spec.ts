import { expect, test, signedInContext, signInApi, selectCompany, API_HEADERS, apiUrl, apiContext, state } from "../support";

/**
 * E2E-014 attachment permissions and fail-closed retention through the REAL API (no mocked response), complementing E2E-009 (lifecycle). The administrator uploads a file to a local party; a company
 * member WITHOUT any role sees no capability and is refused list, download, upload and removal (never a 2xx, no bytes); a user holding ONLY `company.attachments.view` plus the owner-record view `company.parties.view` the attachment of a party needs (own role, own user) lists and
 * downloads the file but is refused upload and removal (403); the unsupported content type is refused on upload; the retention surface cannot be used to purge: the reader has no retention
 * capability, the policy list is refused without the retention permission, and no purge route exists (404/405). The file is intact afterwards.
 */
const READER = { login: "e2e.attreader", password: "E2e-AttReader-Pw-2035!x", name: "E2E Attachment Reader" };
const BODY = Buffer.from("E2E-014 attachment body\n", "utf8");

const ifMatch = (rev: number | string) => ({ ...API_HEADERS, "if-match": `"${rev}"` });

test("E2E-014 attachments: a roleless member and a view-only reader are refused upload/remove (and the roleless one list/download); no purge route; the file stays intact", async ({ context }) => {
  await signedInContext(context);
  const admin = context.request;

  const party = await admin.post(apiUrl("/api/v1/company/parties"), { headers: API_HEADERS, data: { code: "E2E014", displayName: "E2E attachment permissions", identity: { kind: 1, legalNameAr: "جهة صلاحيات المرفقات", legalNameEn: "E2E attachment permissions" } } });
  expect(party.status(), await party.text()).toBe(201);
  const partyBody = await party.json();
  const partyId = (partyBody.id ?? partyBody.party?.id) as string;
  expect(partyId, "party id").toBeTruthy();
  const up = await admin.post(apiUrl("/api/v1/company/attachments"), { headers: API_HEADERS, multipart: { subjectKind: "local_party", subjectId: partyId, file: { name: "e2e-014.txt", mimeType: "text/plain", buffer: BODY } } });
  expect(up.status(), await up.text()).toBe(200);
  const att = await up.json();
  const listUrl = apiUrl(`/api/v1/company/attachments?subjectKind=local_party&subjectId=${partyId}`);
  const contentUrl = apiUrl(`/api/v1/company/attachments/${att.id}/content`);
  const upload = (api: typeof admin, type = "text/plain", name = "x.txt") => api.post(apiUrl("/api/v1/company/attachments"), { headers: API_HEADERS, multipart: { subjectKind: "local_party", subjectId: partyId, file: { name, mimeType: type, buffer: BODY } } });
  const remove = (api: typeof admin) => api.post(apiUrl(`/api/v1/company/attachments/${att.id}/remove`), { headers: ifMatch(att.revision), data: { reason: "E2E-014 must be refused" } });

  // ---- a company member without any role
  const nobody = await apiContext();
  await signInApi(nobody, "nobody");
  expect((await selectCompany(nobody, state.companyA.id)).status(), "nobody selects company A").toBe(200);
  expect(await (await nobody.get(apiUrl("/api/v1/company/attachments/capabilities"))).json(), "no capability").toMatchObject({ view: false, upload: false, delete: false });
  const nl = await nobody.get(listUrl);
  expect(nl.status(), "list is refused").toBe(403);
  const nd = await nobody.get(contentUrl);
  expect([403, 404], "download is refused (forbidden or looks missing)").toContain(nd.status());
  expect((await nd.body()).includes(BODY), "no bytes are served").toBe(false);
  expect((await upload(nobody)).status(), "upload is refused").toBe(403);
  expect((await remove(nobody)).status(), "removal is refused").toBe(403);
  await nobody.dispose();

  // ---- a user holding only the view permissions (the attachment view and the view of the owner record, a local party)
  const roleId = (await (await admin.post(apiUrl("/api/v1/access/roles"), { headers: API_HEADERS, data: { name: "E2E Attachment Reader", permissions: ["company.attachments.view", "company.parties.view"] } })).json()).id as string;
  expect(roleId, "reader role").toBeTruthy();
  const userBody = await (await admin.post(apiUrl("/api/v1/admin/users"), { headers: API_HEADERS, data: { login: READER.login, displayName: READER.name, password: READER.password, isIdentityAdministrator: false } })).json();
  const userId = (userBody.user?.id ?? userBody.id) as string;
  expect((await admin.post(apiUrl("/api/v1/access/members"), { headers: API_HEADERS, data: { login: READER.login } })).status()).toBe(201);
  expect((await admin.post(apiUrl("/api/v1/access/assignments"), { headers: API_HEADERS, data: { userId, roleId, scope: "company" } })).status()).toBe(201);
  const reader = await apiContext();
  expect((await reader.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { login: READER.login, password: READER.password, client: "web" } })).status(), "reader password step").toBe(200);
  expect((await selectCompany(reader, state.companyA.id)).status()).toBe(200);
  expect(await (await reader.get(apiUrl("/api/v1/company/attachments/capabilities"))).json()).toMatchObject({ view: true, upload: false, delete: false });
  const listed = (await (await reader.get(listUrl)).json()).items as { id: string }[];
  expect(listed.map((i) => i.id), "the reader sees the file").toEqual([att.id]);
  const dl = await reader.get(contentUrl);
  expect(dl.status(), "the reader may download").toBe(200);
  expect((await dl.body()).equals(BODY), "the exact bytes").toBe(true);
  expect(dl.headers()["content-disposition"]).toMatch(/^attachment/);
  expect((await upload(reader)).status(), "reader upload is refused").toBe(403);
  expect((await remove(reader)).status(), "reader removal is refused").toBe(403);

  // ---- retention: the reader holds no retention permission; nothing can purge
  const policies = await reader.get(apiUrl("/api/v1/company/attachment-retention/policies"));
  expect(policies.status(), "the policy list needs the retention permission").toBe(403);
  for (const path of ["/api/v1/company/attachment-retention/purge", `/api/v1/company/attachments/${att.id}/purge`, "/api/v1/company/attachments/maintenance/purge"]) {
    const r = await admin.post(apiUrl(path), { headers: API_HEADERS, data: {} });
    expect([404, 405], `no purge route ${path}`).toContain(r.status());
  }
  await reader.dispose();

  // ---- an unsupported content type is refused on upload (administrator, who may upload)
  const bad = await upload(admin, "application/x-msdownload", "e2e-014.exe");
  expect(bad.status(), "an unsupported type is refused").toBeGreaterThanOrEqual(400);
  expect(bad.status()).toBeLessThan(500);

  // ---- the file is intact and still the only one
  const finalList = (await (await admin.get(listUrl)).json()).items as { id: string; sha256: string }[];
  expect(finalList.map((i) => i.id)).toEqual([att.id]);
  expect((await (await admin.get(contentUrl)).body()).equals(BODY)).toBe(true);
});
