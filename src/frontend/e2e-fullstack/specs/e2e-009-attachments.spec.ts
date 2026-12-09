import { createHash } from "node:crypto";
import { expect, test, signedInContext, API_HEADERS, apiUrl } from "../support";

/**
 * E2E-009 attachment lifecycle through the REAL API (no mocked response), only what exists on main: upload a file to a record (a local party), read it back (bytes, size, SHA-256, the
 * download-only headers), remove it with a reason (revision-fenced), and check the fail-closed retention behaviour: the removed file is gone from reads, there is no DELETE route, and the
 * read-only retention preview answers `no_valid_policy` (this company has no approved policy; with one it answers `retention_basis_pending` while the basis is owner-pending, D-109) with `basisConfirmed: false`, and nothing is ever eligible for purge.
 * Retrieval of a REMOVED file is an unbuilt question: only the current behaviour "not served" (content answers 404) is asserted, nothing about a future read-only retrieval.
 */
const BODY = Buffer.from("E2E-009 attachment body\nline two: مرحبا\n", "utf8");
const SHA = createHash("sha256").update(BODY).digest("hex");

test("E2E-009 upload, read back (hash and size), remove; purge stays disabled (no eligible item, basis unconfirmed), no delete route", async ({ context }) => {
  await signedInContext(context);
  const api = context.request;
  const ifMatch = (rev: number | string) => ({ ...API_HEADERS, "if-match": `"${rev}"` });

  const party = await api.post(apiUrl("/api/v1/company/parties"), { headers: API_HEADERS, data: { code: "E2E009", displayName: "E2E attachment subject", identity: { kind: 1, legalNameAr: "جهة مرفقات الاختبار", legalNameEn: "E2E attachment subject" } } });
  expect(party.status(), await party.text()).toBe(201);
  const partyId = (await party.json()).id ?? (await party.json()).party?.id;
  expect(partyId, "party id").toBeTruthy();

  const caps = await (await api.get(apiUrl("/api/v1/company/attachments/capabilities"))).json();
  expect(caps).toMatchObject({ view: true, upload: true, delete: true });

  const up = await api.post(apiUrl("/api/v1/company/attachments"), {
    headers: API_HEADERS,
    multipart: { subjectKind: "local_party", subjectId: partyId, file: { name: "e2e-009.txt", mimeType: "text/plain", buffer: BODY } },
  });
  expect(up.status(), await up.text()).toBe(200);
  const att = await up.json();
  expect(att).toMatchObject({ subjectKind: "local_party", subjectId: partyId, fileName: "e2e-009.txt", contentType: "text/plain", sizeBytes: BODY.length, sha256: SHA, isSensitive: false });

  const listed = (await (await api.get(apiUrl(`/api/v1/company/attachments?subjectKind=local_party&subjectId=${partyId}`))).json()).items as { id: string }[];
  expect(listed.map((i) => i.id)).toEqual([att.id]);

  const dl = await api.get(apiUrl(`/api/v1/company/attachments/${att.id}/content`));
  expect(dl.status()).toBe(200);
  const got = await dl.body();
  expect(got.length, "size read back").toBe(BODY.length);
  expect(createHash("sha256").update(got).digest("hex"), "hash read back").toBe(SHA);
  expect(dl.headers()["content-disposition"]).toMatch(/^attachment/);
  expect(dl.headers()["x-content-type-options"]).toBe("nosniff");
  expect(dl.headers()["cache-control"]).toContain("no-store");

  // removal needs the revision (If-Match) and a reason; there is no DELETE route
  const noReason = await api.post(apiUrl(`/api/v1/company/attachments/${att.id}/remove`), { headers: ifMatch(att.revision), data: {} });
  expect(noReason.status(), "a reason is required").toBe(400);
  const del = await api.fetch(apiUrl(`/api/v1/company/attachments/${att.id}`), { method: "DELETE", headers: API_HEADERS });
  expect([404, 405], "no DELETE route").toContain(del.status());
  const removed = await api.post(apiUrl(`/api/v1/company/attachments/${att.id}/remove`), { headers: ifMatch(att.revision), data: { reason: "E2E-009 removal" } });
  expect(removed.status(), await removed.text()).toBe(200);

  expect((await api.get(apiUrl(`/api/v1/company/attachments?subjectKind=local_party&subjectId=${partyId}`))).status()).toBe(200);
  const after = (await (await api.get(apiUrl(`/api/v1/company/attachments?subjectKind=local_party&subjectId=${partyId}`))).json()).items as unknown[];
  expect(after, "a removed file is no longer listed").toHaveLength(0);
  expect((await api.get(apiUrl(`/api/v1/company/attachments/${att.id}/content`))).status(), "a removed file is not served").toBe(404);

  // fail-closed retention: the file is only PREVIEWED, never eligible while the basis is owner-pending; nothing here deletes
  const prev = await api.get(apiUrl(`/api/v1/company/attachment-retention/preview?subjectKind=local_party&subjectId=${partyId}`));
  expect(prev.status(), await prev.text()).toBe(200);
  const p = await prev.json();
  expect(p.basisConfirmed).toBe(false);
  expect(p.items.find((i: { attachmentId: string }) => i.attachmentId === att.id)).toMatchObject({ reason: "no_valid_policy", holdId: null, eligibleAtUtc: null });
  expect(p.items.some((i: { reason: string }) => i.reason === "eligible"), "nothing is ever eligible for purge").toBe(false);
});
