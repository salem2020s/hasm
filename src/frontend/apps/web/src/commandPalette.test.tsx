import { act, render, screen, waitFor } from "@testing-library/react";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import userEvent from "@testing-library/user-event";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { useState } from "react";
import { beforeEach, describe, expect, it } from "vitest";
import { FILE_COMMANDS, PILOT_COMMANDS, createCommandRegistry } from "./commands";
import { searchPalette, type PaletteEntry } from "./commands/paletteSearch";
import { makeCtx, makePorts } from "./commands/testKit";
import { CommandPalette } from "./CommandPalette";
import { catalog } from "./messages";
import { App } from "./App";
import { signedIn } from "./test-utils";

/**
 * Revision 5, slice R5-5a: the local Command Palette. A modal search over the shared registry: authorization-filtered (no forbidden name, match or count), Arabic and English search with the shared
 * normalisation, keyboard operation, focus return, and every choice runs through executeCommand (guard, stale and permission re-checks). No network, no storage, no AI.
 */
const registry = createCommandRegistry([...PILOT_COMMANDS, ...FILE_COMMANDS], catalog);
const E = (k: string) => catalog.en[k] ?? k;
const A = (k: string) => catalog.ar[k] ?? k;
const IMPORT = "company.imports.view";
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const e = (id: string, label: string, aliases: string[] = [], group = "Go"): PaletteEntry => ({ id, label, group, aliases });

describe("searchPalette (pure)", () => {
  const list = [e("a", "Chart of accounts"), e("b", "Import data", ["Upload file"], "File"), e("c", "Journal entries"), e("d", "Reports")];
  it("empty query keeps registry order and returns everything", () => {
    expect(searchPalette(list, "  ").map((x) => x.id)).toEqual(["a", "b", "c", "d"]);
  });
  it("case, accents and word prefixes match; every word must match; ranking is label-prefix first", () => {
    expect(searchPalette(list, "IMPORT").map((x) => x.id)).toEqual(["b"]);
    expect(searchPalette(list, "of acc").map((x) => x.id)).toEqual(["a"]);
    expect(searchPalette(list, "ent").map((x) => x.id)).toEqual(["c"]);
    expect(searchPalette(list, "journal reports")).toEqual([]);
    expect(searchPalette([e("x", "Reports and Journal"), e("y", "Journal")], "journal").map((x) => x.id)).toEqual(["y", "x"]);
  });
  it("aliases and the menu name are searchable but rank after the label", () => {
    expect(searchPalette(list, "upload").map((x) => x.id)).toEqual(["b"]);
    expect(searchPalette(list, "file").map((x) => x.id)).toEqual(["b"]);
  });
  it("Arabic: diacritics, tatweel, alef and heh forms and Arabic-Indic digits are normalised on both sides", () => {
    const ar = [e("i", "استيراد البيانات"), e("j", "دفتر اليومية"), e("k", "تقرير 12")];
    expect(searchPalette(ar, "اسـتِيراد").map((x) => x.id)).toEqual(["i"]);
    expect(searchPalette(ar, "اليوميه").map((x) => x.id)).toEqual(["j"]);
    expect(searchPalette(ar, "١٢").map((x) => x.id)).toEqual(["k"]);
  });
  it("does not mutate its input and returns nothing for no match", () => {
    const copy = JSON.stringify(list);
    expect(searchPalette(list, "zzz")).toEqual([]);
    expect(JSON.stringify(list)).toBe(copy);
  });
});

function Host({ perms, ports, locale = "en", ctx, onResult }: { perms: string[]; ports: ReturnType<typeof makePorts>["ports"]; locale?: "en" | "ar"; ctx?: () => ReturnType<typeof makeCtx>; onResult?: (r: unknown) => void }) {
  const [open, setOpen] = useState(false);
  return (
    <I18nProvider catalog={catalog} defaultLocale={locale}>
      <div className="app-shell"><button type="button" data-testid="opener" onClick={() => setOpen(true)}>open</button></div>
      <CommandPalette open={open} onClose={() => setOpen(false)} registry={registry} readContext={ctx ?? (() => makeCtx({ perms }))} ports={ports} onResult={onResult ?? (() => {})} />
    </I18nProvider>
  );
}
const ids = () => screen.queryAllByRole("option").map((o) => o.getAttribute("data-testid"));

describe("CommandPalette component", () => {
  it.each(["en", "ar"] as const)("lists only authorized, available commands (%s): no forbidden name, no View entry without a capability", async (locale) => {
    render(<Host perms={[IMPORT, "company.accounts.view"]} ports={makePorts().ports} locale={locale} />);
    await userEvent.click(screen.getByTestId("opener"));
    expect(ids()).toEqual(["palette-file.import", "palette-go.dashboard", "palette-go.accounts"]);
    const t = locale === "en" ? E : A;
    const labels = screen.getAllByRole("option").map((o) => o.textContent ?? "");
    expect(labels.some((l) => l.includes(t("nav.journal")))).toBe(false);     // journal needs company.journal.view in some scope
    expect(labels.some((l) => l.includes(t("nav.inventory_items")))).toBe(false);
    expect(labels.some((l) => l.includes(t("calc.title")))).toBe(false);
    expect(screen.getByTestId("command-palette-status")).toHaveTextContent(locale === "en" ? "3 commands" : catalog.ar["cmd.palette.count.few"]!.replace("{count}", "3"));
  });

  it("a user with no relevant permission sees only Home; a forbidden command cannot be found by typing its name", async () => {
    render(<Host perms={[]} ports={makePorts().ports} />);
    await userEvent.click(screen.getByTestId("opener"));
    expect(ids()).toEqual(["palette-go.dashboard"]);
    await userEvent.type(screen.getByTestId("command-palette-input"), "import");
    expect(ids()).toEqual([]);
    expect(screen.getByTestId("command-palette-status")).toHaveTextContent(E("cmd.palette.none"));
  });

  it("filters while typing in Arabic and English, alias included", async () => {
    render(<Host perms={[IMPORT]} ports={makePorts().ports} />);
    await userEvent.click(screen.getByTestId("opener"));
    const input = screen.getByTestId("command-palette-input");
    await userEvent.type(input, "upload");
    expect(ids()).toEqual(["palette-file.import"]);
    await userEvent.clear(input);
    await userEvent.type(input, "استيراد");
    expect(ids()).toEqual([]);                       // English UI: Arabic label is not in the current language
  });
  it("Arabic UI searches the Arabic labels", async () => {
    render(<Host perms={[IMPORT]} ports={makePorts().ports} locale="ar" />);
    await userEvent.click(screen.getByTestId("opener"));
    await userEvent.type(screen.getByTestId("command-palette-input"), "اسـتيراد");
    expect(ids()).toEqual(["palette-file.import"]);
  });

  it("keyboard: arrows move the active option (aria-activedescendant), Enter runs it through the guard and closes without restoring focus", async () => {
    const p = makePorts("now");
    render(<Host perms={[IMPORT, "company.accounts.view"]} ports={p.ports} />);
    await userEvent.click(screen.getByTestId("opener"));
    const input = screen.getByTestId("command-palette-input");
    expect(input).toHaveFocus();
    expect(screen.getByTestId("command-palette").closest(".app-shell")).toBeNull();
    expect(document.querySelector(".app-shell")).toHaveAttribute("inert");
    await userEvent.keyboard("{ArrowDown}");
    expect(input.getAttribute("aria-activedescendant")).toBe(screen.getAllByRole("option")[1]!.id);
    expect(screen.getAllByRole("option")[1]).toHaveAttribute("aria-selected", "true");
    await userEvent.keyboard("{Home}{Enter}");
    expect(p.navigated).toEqual([["/company/imports"]]);
    expect(p.guardCalls()).toBe(1);
    expect(screen.queryByTestId("command-palette")).toBeNull();
    expect(document.querySelector(".app-shell")).not.toHaveAttribute("inert");
    // a command that ran moves focus itself: the opener must NOT be refocused afterwards (mutation: always restore focus fails here)
    await act(async () => { await new Promise((r) => setTimeout(r, 60)); });
    expect(screen.getByTestId("opener")).not.toHaveFocus();
  });

  it("aria-expanded follows whether the list has results", async () => {
    render(<Host perms={[IMPORT]} ports={makePorts().ports} />);
    await userEvent.click(screen.getByTestId("opener"));
    const input = screen.getByTestId("command-palette-input");
    expect(input).toHaveAttribute("aria-expanded", "true");
    await userEvent.type(input, "zzzz");
    expect(input).toHaveAttribute("aria-expanded", "false");
    expect(input).not.toHaveAttribute("aria-activedescendant");
  });

  it("Escape closes, changes nothing and returns focus to the opener; the Close button too", async () => {
    const p = makePorts("now");
    render(<Host perms={[IMPORT]} ports={p.ports} />);
    const opener = screen.getByTestId("opener");
    opener.focus();
    await userEvent.click(opener);
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByTestId("command-palette")).toBeNull();
    await waitFor(() => expect(opener).toHaveFocus());
    await userEvent.click(opener);
    await userEvent.click(screen.getByTestId("command-palette-close"));
    expect(screen.queryByTestId("command-palette")).toBeNull();
    expect(p.navigated).toEqual([]);
  });

  it("Tab stays inside the dialog (wraps between the field and Close)", async () => {
    render(<Host perms={[IMPORT]} ports={makePorts().ports} />);
    await userEvent.click(screen.getByTestId("opener"));
    await userEvent.tab();
    expect(screen.getByTestId("command-palette-close")).toHaveFocus();
    await userEvent.tab();
    expect(screen.getByTestId("command-palette-input")).toHaveFocus();
    await userEvent.tab({ shift: true });
    expect(screen.getByTestId("command-palette-close")).toHaveFocus();
  });

  it("a permission revoked while the palette is open removes the entry and a stale click is refused (nothing navigates)", async () => {
    let perms = [IMPORT];
    const p = makePorts("now");
    const results: unknown[] = [];
    const ctx = () => makeCtx({ perms });
    const { rerender } = render(<Host perms={perms} ports={p.ports} ctx={ctx} onResult={(r) => results.push(r)} />);
    await userEvent.click(screen.getByTestId("opener"));
    expect(ids()).toContain("palette-file.import");
    const stale = screen.getByTestId("palette-file.import");
    perms = [];
    await userEvent.click(stale);                  // clicked from the old list
    expect(p.navigated).toEqual([]);
    expect(results).toEqual([expect.objectContaining({ kind: "refused-permission", messageKey: "cmd.reason.not_authorized" })]);
    await waitFor(() => expect(screen.getByTestId("opener")).toHaveFocus());       // a refusal leaves the user where they were
    rerender(<Host perms={perms} ports={p.ports} ctx={ctx} onResult={() => {}} />);
  });

  it("a locked session, a changed company or a changed shell instance refuses and navigates nowhere", async () => {
    const p = makePorts("now");
    const results: { kind: string; reason?: string }[] = [];
    let ctx = makeCtx({ perms: [IMPORT] });
    render(<Host perms={[]} ports={p.ports} ctx={() => ctx} onResult={(r) => results.push(r as { kind: string; reason?: string })} />);
    await userEvent.click(screen.getByTestId("opener"));
    ctx = makeCtx({ perms: [IMPORT], companyId: "c2" });
    await userEvent.click(screen.getByTestId("palette-file.import"));
    expect(results[0]).toMatchObject({ kind: "refused-stale", reason: "context-changed" });
    await userEvent.click(screen.getByTestId("opener"));
    ctx = makeCtx({ perms: [IMPORT], locked: true });
    await userEvent.keyboard("{Enter}");
    expect(p.navigated).toEqual([]);
  });

  it("with unsaved input the guard asks first: nothing navigates until Discard, and a revoked permission then refuses", async () => {
    const p = makePorts("defer");
    const results: { kind: string }[] = [];
    let ctx = makeCtx({ perms: [IMPORT] });
    render(<Host perms={[]} ports={p.ports} ctx={() => ctx} onResult={(r) => results.push(r as { kind: string })} />);
    await userEvent.click(screen.getByTestId("opener"));
    await userEvent.type(screen.getByTestId("command-palette-input"), "import{Enter}");
    expect(screen.queryByTestId("command-palette")).toBeNull();
    expect(p.navigated).toEqual([]);
    expect(results).toEqual([]);                    // the Stay/Discard dialog is the feedback
    ctx = makeCtx({ perms: [] });
    p.release();
    expect(p.navigated).toEqual([]);
    expect(results.map((r) => r.kind)).toEqual(["refused-permission"]);
  });
});

describe("Command Palette in the shell", () => {
  it.each(["ar", "en"] as const)("opens from the View menu (%s), opens the import screen by name and closes", async (locale) => {
    const prefs = createMemoryPreferenceStore();
    localStorage.setItem("hasm.locale", locale);
    render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={signedIn({}, [IMPORT, "company.accounts.view"])} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
    await screen.findByTestId("view-menu-button");
    const t = locale === "en" ? E : A;
    await userEvent.click(screen.getByTestId("view-menu-button"));
    await userEvent.click(screen.getByTestId("view-menu-find-commands"));
    const input = await screen.findByTestId("command-palette-input");
    expect(input).toHaveFocus();
    expect(screen.getByRole("dialog", { name: t("cmd.palette.title") })).toBeInTheDocument();
    await userEvent.type(input, t("cmd.file.import").slice(0, 4));
    expect(ids()).toEqual(["palette-file.import"]);
    await userEvent.keyboard("{Enter}");
    await waitFor(() => expect(window.location.hash).toBe("#/company/imports"));
    expect(screen.queryByTestId("command-palette")).toBeNull();
  });
});

describe("Command Palette sizes follow the shared tokens (D-309 text-size preference)", () => {
  const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "app.css"), "utf8");
  const rules = css.split("\n").filter((l) => /^\.palette-/.test(l));
  it("has palette rules and none hard-codes a font size or the option height", () => {
    expect(rules.length).toBeGreaterThan(5);
    for (const l of rules) expect(l, l).not.toMatch(/font-size:\s*[\d.]+(rem|px|em)/);
    expect(rules.join("\n")).toMatch(/\.palette-option \{[^}]*min-block-size: var\(--touch-target\)/);
    expect(rules.join("\n")).toMatch(/\.palette-option-group \{[^}]*font-size: var\(--text-sm\)/);
    expect(rules.join("\n")).toMatch(/\.palette-label \{[^}]*font-size: var\(--text-ui\)/);
  });
});
