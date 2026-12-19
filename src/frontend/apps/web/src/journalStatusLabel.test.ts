import { describe, expect, it } from "vitest";
import { journalStatusLabel } from "./journalStatusLabel";
import { catalog } from "./messages";

describe.each(["ar", "en"] as const)("journal status label and wording (%s)", (locale) => {
  const t = (k: string) => catalog[locale][k] ?? k;
  it("localizes known statuses and never shows the raw key of an unknown one", () => {
    expect(journalStatusLabel(t, "posted")).toBe(catalog[locale]["jrn.status.posted"]);
    const unknown = journalStatusLabel(t, "weird_state");
    expect(unknown).toBe(catalog[locale]["u19acct.status_unknown"]);
    expect(unknown).not.toContain("weird_state");
  });
  it("the unbalanced explanation does not promise a draft save (it also shows for pending and approved entries)", () => {
    const text = catalog[locale]["u19acct.unbalanced_why"]!;
    expect(text).not.toMatch(/draft|مسودة/i);
    expect(catalog[locale]["u19acct.account_unknown"]).toBeTruthy();
  });
  it("the reversal note says the reversal is a draft that still needs posting", () => {
    expect(catalog[locale]["u19acct.reverse_note"]).toMatch(/draft|مسودة/i);
  });
});
