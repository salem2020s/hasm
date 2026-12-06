import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { DEFAULT_WIDTH_POLICY, WIDTH_POLICIES, resolveWidthPolicy, widthPolicyAttrs } from "./widthPolicy";

const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "tokens.css"), "utf8");

describe("width policy resolver (RM-3)", () => {
  it("knows exactly operational, bounded and reading; bounded is the fail-safe default", () => {
    expect([...WIDTH_POLICIES]).toEqual(["operational", "bounded", "reading"]);
    expect(DEFAULT_WIDTH_POLICY).toBe("bounded");
  });
  it("keeps declared policies and turns anything else into bounded", () => {
    for (const p of WIDTH_POLICIES) expect(resolveWidthPolicy(p)).toBe(p);
    for (const bad of [undefined, null, "", "wide", "Operational", "fluid"]) expect(resolveWidthPolicy(bad)).toBe("bounded");
  });
  it("publishes the policy as data-width-policy", () => {
    expect(widthPolicyAttrs("operational")).toEqual({ "data-width-policy": "operational" });
    expect(widthPolicyAttrs(undefined)).toEqual({ "data-width-policy": "bounded" });
  });
  it("tokens: bounded stays 72rem (look unchanged), reading is narrower, and the universal --content-max is gone", () => {
    expect(css).toMatch(/--content-max-bounded:\s*72rem;/);
    const reading = /--content-max-reading:\s*([\d.]+)rem;/.exec(css);
    expect(reading).not.toBeNull();
    expect(Number(reading![1])).toBeLessThan(72);
    expect(css).not.toMatch(/--content-max:/);
  });
});
