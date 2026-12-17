import { describe, expect, it, vi } from "vitest";
import { ApiError } from "../index";
import { ENTITY_KINDS, EntityLookupUnavailableError, createEntityLookup, lookupScopeOf, type EntityLookupClient } from "./entityLookup";

const CO = "0A1B2C3D-0000-4000-8000-00000000ABCD";
const SCOPE = "c:0a1b2c3d00004000800000000000abcd";
const guid = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, "0")}`;
const client = (over: Partial<EntityLookupClient> = {}) => {
  const lookupEntities = vi.fn(async (_k: string, _q?: unknown) => ({ items: [{ id: guid(1), label: "A - one" }], nextCursor: null as string | null, scope: SCOPE }));
  const lookupEntityLabels = vi.fn(async (_k: string, ids: readonly string[], _q?: unknown) => ({ labels: ids.filter((_, i) => i % 2 === 0).map((id) => ({ id, label: `L ${id.slice(-3)}` })) }));
  return { lookupEntities, lookupEntityLabels, ...over } as unknown as EntityLookupClient & { lookupEntities: typeof lookupEntities; lookupEntityLabels: typeof lookupEntityLabels };
};
const reason = async (p: Promise<unknown>) => { try { await p; } catch (e) { return e instanceof EntityLookupUnavailableError ? e.reason : `other ${String(e)}`; } return "resolved"; };

describe("lookupScopeOf", () => {
  it("is c: plus the 32 lower-case hex digits without hyphens", () => expect(lookupScopeOf(CO)).toBe(SCOPE));
  it("refuses anything that is not a GUID", () => {
    for (const bad of ["", "c:1", "not-a-guid", `${CO} `, CO.slice(1), "../x"]) expect(() => lookupScopeOf(bad), bad).toThrow(EntityLookupUnavailableError);
  });
});

describe("createEntityLookup.search", () => {
  it("sends the trimmed text, lang and scope, and no limit or cursor", async () => {
    const c = client();
    await createEntityLookup({ client: c, scope: SCOPE, lang: "ar" }).search("party", "  acme  ");
    expect(c.lookupEntities).toHaveBeenCalledWith("party", { scope: SCOPE, lang: "ar", text: "acme" });
    const q = c.lookupEntities.mock.calls[0]![1] as Record<string, unknown>;
    expect("limit" in q || "cursor" in q).toBe(false);
  });
  it("omits the text when it is empty or blank", async () => {
    const c = client();
    const l = createEntityLookup({ client: c, scope: SCOPE, lang: "en" });
    await l.search("branch", "");
    await l.search("branch", "   ");
    for (const call of c.lookupEntities.mock.calls) expect("text" in (call[1] as object)).toBe(false);
  });
  it("reports hasMore from nextCursor only, without inventing a total", async () => {
    const c = client({ lookupEntities: vi.fn(async () => ({ items: [{ id: guid(1), label: "x" }], nextCursor: "abc", scope: SCOPE })) });
    const r = await createEntityLookup({ client: c, scope: SCOPE, lang: "en" }).search("item", "");
    expect(r.hasMore).toBe(true);
    expect(Object.keys(r).sort()).toEqual(["hasMore", "items"]);
    const last = await createEntityLookup({ client: client(), scope: SCOPE, lang: "en" }).search("item", "");
    expect(last.hasMore).toBe(false);
  });
  it("treats a different echoed scope as unavailable", async () => {
    const c = client({ lookupEntities: vi.fn(async () => ({ items: [], nextCursor: null, scope: "c:ffffffffffffffffffffffffffffffff" })) });
    expect(await reason(createEntityLookup({ client: c, scope: SCOPE, lang: "en" }).search("party", ""))).toBe("scope_mismatch");
  });
  it("passes a 403 through unchanged", async () => {
    const c = client({ lookupEntities: vi.fn(async () => { throw new ApiError(403, "forbidden"); }) });
    await expect(createEntityLookup({ client: c, scope: SCOPE, lang: "en" }).search("party", "")).rejects.toMatchObject({ status: 403, code: "forbidden" });
  });
  it("refuses recurringTemplate and unknown or wrong-case kinds before any request", async () => {
    const c = client();
    const l = createEntityLookup({ client: c, scope: SCOPE, lang: "en" });
    for (const kind of ["recurringTemplate", "Party", "parties", "", "../x", "party/labels"]) expect(await reason(l.search(kind, "")), kind).toBe("unsupported_kind");
    expect(c.lookupEntities).not.toHaveBeenCalled();
    expect(ENTITY_KINDS).not.toContain("recurringTemplate");
    expect(ENTITY_KINDS).toHaveLength(11);
  });
  it("refuses a malformed scope when created", () => {
    for (const s of ["", "c:1", "c:0A1B2C3D00004000800000000000ABCD", `${SCOPE}/x`]) expect(() => createEntityLookup({ client: client(), scope: s, lang: "en" }), s).toThrow(EntityLookupUnavailableError);
  });
});

describe("createEntityLookup.labels", () => {
  it("makes no request for an empty list", async () => {
    const c = client();
    expect((await createEntityLookup({ client: c, scope: SCOPE, lang: "en" }).labels("party", [])).size).toBe(0);
    expect(c.lookupEntityLabels).not.toHaveBeenCalled();
  });
  it("chunks at 100 ids (150 ids make 2 calls) and passes scope and lang", async () => {
    const c = client();
    const ids = Array.from({ length: 150 }, (_, i) => guid(i + 1));
    await createEntityLookup({ client: c, scope: SCOPE, lang: "ar" }).labels("item", ids);
    expect(c.lookupEntityLabels).toHaveBeenCalledTimes(2);
    expect((c.lookupEntityLabels.mock.calls[0]![1] as string[]).length).toBe(100);
    expect((c.lookupEntityLabels.mock.calls[1]![1] as string[]).length).toBe(50);
    expect(c.lookupEntityLabels.mock.calls[0]![2]).toEqual({ scope: SCOPE, lang: "ar" });
  });
  it("sends exactly 100 ids in one call and de-duplicates", async () => {
    const c = client();
    const ids = Array.from({ length: 100 }, (_, i) => guid(i + 1));
    await createEntityLookup({ client: c, scope: SCOPE, lang: "en" }).labels("item", [...ids, ...ids]);
    expect(c.lookupEntityLabels).toHaveBeenCalledTimes(1);
  });
  it("returns only the ids the server answered (hidden ids are absent, no raw id is invented)", async () => {
    const c = client();
    const ids = [guid(1), guid(2), guid(3)];
    const m = await createEntityLookup({ client: c, scope: SCOPE, lang: "en" }).labels("warehouse", ids);
    expect([...m.keys()]).toEqual([guid(1), guid(3)]);
    expect(m.has(guid(2))).toBe(false);
  });
  it("refuses an unsupported kind without a request", async () => {
    const c = client();
    expect(await reason(createEntityLookup({ client: c, scope: SCOPE, lang: "en" }).labels("recurringTemplate", [guid(1)]))).toBe("unsupported_kind");
    expect(c.lookupEntityLabels).not.toHaveBeenCalled();
  });
});

describe("CLEARANCE-C3 R-6: the lookup scope is the company scope only (review L1)", () => {
  it("refuses a scope with a /b: branch part, with the right shape otherwise", () => {
    for (const scope of [`${SCOPE}/b:0a1b2c3d00004000800000000000abcd`, `${SCOPE}/b:`, `${SCOPE}/`, `${SCOPE}/x`, "c:", "b:0a1b2c3d00004000800000000000abcd", `${SCOPE}0`, SCOPE.toUpperCase()]) {
      expect(() => createEntityLookup({ client: client(), scope, lang: "en" }), scope).toThrow(expect.objectContaining({ reason: "invalid_scope" }));
    }
    expect(() => createEntityLookup({ client: client(), scope: SCOPE, lang: "en" })).not.toThrow();
  });
});

