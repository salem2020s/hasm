import { fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { Field } from "./components";
import { catalog } from "./messages";
import { renderApp, signedIn, ALL_PERMISSIONS } from "./test-utils";

const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "app.css"), "utf8");

describe("Field size roles (R4-1)", () => {
  it("puts the role on the labelled wrapper only; the control keeps no width, maxlength or role of its own", () => {
    render(<Field id="x" label="X" size="L" hint="h" error="e">{(a) => <input {...a} defaultValue="v" />}</Field>);
    const wrapper = screen.getByLabelText("X").closest(".field")!;
    expect(wrapper.getAttribute("data-field-size")).toBe("l");
    const input = screen.getByLabelText("X");
    expect(input.hasAttribute("maxlength")).toBe(false);
    expect(input.hasAttribute("size")).toBe(false);
    expect(input.hasAttribute("style")).toBe(false);
    expect(wrapper.contains(document.getElementById("x-hint"))).toBe(true);   // hint and error stay inside the wrapper
    expect(wrapper.contains(document.getElementById("x-error"))).toBe(true);
    expect(input.getAttribute("aria-describedby")).toBe("x-error x-hint");
  });
  it("adds nothing without a size", () => {
    render(<Field id="y" label="Y">{(a) => <input {...a} />}</Field>);
    expect(screen.getByLabelText("Y").closest(".field")!.hasAttribute("data-field-size")).toBe(false);
  });
  it("keeps a long value, including an 18-integer/10-fraction quantity, whole and editable (no width-driven change)", async () => {
    const qty = "123456789012345678.1234567890";
    render(<Field id="q" label="Q" size="M">{(a) => <input {...a} inputMode="decimal" defaultValue={qty} />}</Field>);
    const input = screen.getByLabelText("Q") as HTMLInputElement;
    const wrapper = input.closest(".field")!;
    expect(input.value).toBe(qty);
    await userEvent.type(input, "5");
    expect(input.value).toBe(`${qty}5`);
    expect(wrapper.getAttribute("data-field-size")).toBe("m");
    expect(wrapper.hasAttribute("style")).toBe(false);   // typing never writes a width
  });
  it("defines the role CSS before the media-query block, from tokens, with logical properties and no fixed width", () => {
    const start = css.indexOf("Field size roles (Revision 4");
    const end = Math.min(...["Stock documents list (slice 8b)", "Mobile web slice 3"].map((m) => css.indexOf(m)).filter((i) => i > start));   // the role block ends where the next page-scoped block or the media-query block begins
    const raw = css.slice(start, end);
    const block = raw.replace(/\/\*[\s\S]*?\*\//g, "").replace(/@container \(max-width: (48|30)rem\)/g, "");   // the one container threshold is a query condition, not a size
    expect(block.length).toBeGreaterThan(200);
    expect(block).toContain("--fs-pref: var(--field-m-pref)");   // M is the default of the role rule
    for (const r of ["xs", "s", "l", "xl", "fluid"]) expect(block).toContain(`[data-field-size="${r}"]`);
    expect(block).not.toMatch(/\b(width|min-width|max-width):/);
    expect(block).not.toMatch(/\d(px|rem)\b(?!\))/);   // every size comes from a token
    expect(block).not.toMatch(/@media/);
    expect(raw).toMatch(/@container \(max-width: 30rem\) \{ \.field\[data-field-size\]:not\(\[data-field-size="fluid"\]\) \{ flex: 1 1 100%; max-inline-size: none; \} \}/);   // phone: stacked full width
  });
});

describe("journal header roles (R4-1 pilot)", () => {
  it("sizes date S, branch M and description Fluid in one wrapping row, without limiting the description", async () => {
    const client = signedIn({
      listJournal: async () => ({ entries: [], total: 0, can: { create: true, approve: true, post: true, reverse: true, rateOverride: false, postInSoftClosed: false } }),
      listAccounts: async () => ({ accounts: [], settings: null, templates: [], usageChecksImplemented: true, can: {} }),
      getCurrencies: async () => ({ currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: true, reason: null }, can: {} }),
      listBranches: async () => ({ branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
      listAllocatableCostCenters: async () => ({ costCenters: [] }),
    } as never, [...ALL_PERMISSIONS, "company.accounts.view", "company.journal.view", "company.currencies.view", "company.costcenters.view"]);
    renderApp(client);
    await screen.findByTestId("company-name");
    window.location.hash = "#/accounting/journal";
    fireEvent(window, new HashChangeEvent("hashchange"));
    await userEvent.click(await screen.findByRole("button", { name: catalog.ar["jrn.new"]! }));
    await screen.findByTestId("jrn-lines");
    const role = (id: string) => document.getElementById(id)!.closest(".field")!.getAttribute("data-field-size");
    expect([role("jrn-date"), role("jrn-branch"), role("jrn-desc")]).toEqual(["s", "m", "fluid"]);
    expect(document.getElementById("jrn-date")!.closest("fieldset")!.classList.contains("field-row")).toBe(true);
    const desc = document.getElementById("jrn-desc") as HTMLInputElement;
    const long = "ب".repeat(500);
    await userEvent.click(desc);
    await userEvent.paste(long);
    expect(desc.value).toBe(long);
    expect(desc.maxLength).toBe(500);   // the existing validation limit, unchanged
    expect(desc.closest(".field")!.hasAttribute("style")).toBe(false);
  });
});
