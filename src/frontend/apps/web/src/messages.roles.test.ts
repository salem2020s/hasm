import { describe, expect, it } from "vitest";
import { roleDisplayName, rolesAr, rolesEn } from "./messages.roles";

describe("preset role labels (Preview 18)", () => {
  it("carry exactly the same keys in Arabic and English and translate every one", () => {
    expect(Object.keys(rolesAr).sort()).toEqual(Object.keys(rolesEn).sort());
    expect(Object.keys(rolesEn).length).toBe(45);
    for (const k of Object.keys(rolesAr)) {
      expect(rolesAr[k]).not.toBe(rolesEn[k]);
      expect(rolesAr[k]).not.toMatch(/[A-Za-z]/);
    }
  });
  it("name data migration without the posting term and flow mode with the approved glossary term", () => {
    expect(rolesAr["role.preset.migration-operator"]).not.toContain("الترحيل");
    expect(rolesAr["role.preset.flow-mode-approver"]).toContain("سياسة سير المستندات");
  });
  it("shows the localized label of a known preset and the stored name otherwise", () => {
    const t = (k: string) => rolesAr[k] ?? k;
    expect(roleDisplayName({ name: "Cashier", presetKey: "cashier" }, t)).toBe("أمين الصندوق");
    expect(roleDisplayName({ name: "My custom role", presetKey: null }, t)).toBe("My custom role");
    expect(roleDisplayName({ name: "Future preset", presetKey: "not-listed" }, t)).toBe("Future preset");
  });
});
