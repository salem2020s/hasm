import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider } from "@hasm/ui";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { FILE_COMMANDS, PILOT_COMMANDS, createCommandRegistry, executeCommand, listCommands, REASON_MESSAGE_KEYS } from "./commands";
import { makeCtx, makePorts } from "./commands/testKit";
import { FileMenu } from "./FileMenu";
import { IMPORT_ADAPTERS } from "./importLinks";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/**
 * Revision 5, slice R5-B2 (D-401): the File menu. One entry, "Import data", opens the ONE shared import screen through the command registry (permission-filtered, guarded, stale-refusing).
 * No export command exists here, no adapter or file travels with the command, and nothing is imported by choosing it.
 */
const registry = createCommandRegistry([...PILOT_COMMANDS, ...FILE_COMMANDS], catalog);
const IMPORT = "company.imports.view";
const A = (k: string) => catalog.ar[k] ?? k;
const E = (k: string) => catalog.en[k] ?? k;
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

describe("File commands in the registry", () => {
  it("registers exactly one command: file.import, plain navigation to the existing import screen, gated like its route", () => {
    expect(FILE_COMMANDS.map((c) => c.id)).toEqual(["file.import"]);
    const c = registry.get("file.import")!;
    expect(c.effect).toEqual({ type: "navigate", path: "/company/imports" });
    expect(c.access).toEqual({ permission: IMPORT });
    expect(c.requiresCapability).toBeUndefined();
  });

  it("the gate is the route table's: App.tsx lists /company/imports with the same permission", async () => {
    const { readRoutes } = await import("./screenHarness");
    const route = readRoutes().find((r) => r.path === "/company/imports");
    expect(route?.permission).toBe(IMPORT);
  });

  it("no export, adapter, file, query or mutation can be registered by this menu: every File command is a bare navigation", () => {
    for (const c of FILE_COMMANDS) {
      expect(c.effect.type).toBe("navigate");
      expect((c.effect as { path: string }).path).not.toMatch(/[?#]/);
      expect(c.id).not.toMatch(/export/);
    }
  });

  it("listed only with the import permission (no name for anyone else); a locked or signed-out shell lists nothing", () => {
    expect(listCommands(registry, makeCtx({ perms: [IMPORT] }), "file").map((c) => c.id)).toEqual(["file.import"]);
    expect(listCommands(registry, makeCtx({ perms: ["company.imports.upload", "company.accounts.view"] }), "file")).toEqual([]);
    expect(listCommands(registry, makeCtx({ perms: [IMPORT], locked: true }), "file")).toEqual([]);
    expect(listCommands(registry, makeCtx({ perms: [IMPORT], signedIn: false }), "file")).toEqual([]);
  });

  it("executes through the unsaved guard: now navigates once; a deferred decision re-checks the permission and never navigates when it was lost", () => {
    const now = makePorts("now");
    expect(executeCommand(registry, "file.import", makeCtx({ perms: [IMPORT] }), now.ports).kind).toBe("executed");
    expect(now.navigated).toEqual([["/company/imports"]]);

    const later = makePorts("defer");
    const outcomes: string[] = [];
    let current = makeCtx({ perms: [IMPORT] });
    const first = executeCommand(registry, "file.import", current, later.ports, { recheck: () => current, onDeferred: (r) => outcomes.push(r.kind) });
    expect(first.kind).toBe("refused-guard");
    current = makeCtx({ perms: [] });                         // permission revoked while the Stay/Discard question was open
    later.release();
    expect(later.navigated).toEqual([]);
    expect(outcomes).toEqual(["refused-permission"]);
  });

  it("refuses a choice made for another company or shell instance, and a locked shell, without navigating", () => {
    const p = makePorts("now");
    expect(executeCommand(registry, "file.import", makeCtx({ perms: [IMPORT], companyId: "c2" }), p.ports, { presentedFor: { companyId: "c1", epoch: 1 } })).toMatchObject({ kind: "refused-stale", reason: "context-changed" });
    expect(executeCommand(registry, "file.import", makeCtx({ perms: [IMPORT], epoch: 2 }), p.ports, { presentedFor: { companyId: "c1", epoch: 1 } })).toMatchObject({ kind: "refused-stale", reason: "context-changed" });
    expect(executeCommand(registry, "file.import", makeCtx({ perms: [IMPORT], locked: true }), p.ports)).toMatchObject({ kind: "refused-stale", reason: "session-locked" });
    expect(p.navigated).toEqual([]);
  });
});

describe("FileMenu component", () => {
  function Host({ ctx, ports, onResult, locale = "en" }: { ctx: () => ReturnType<typeof makeCtx>; ports: ReturnType<typeof makePorts>["ports"]; onResult: (r: unknown) => void; locale?: "en" | "ar" }) {
    return <I18nProvider catalog={catalog} defaultLocale={locale}><FileMenu registry={registry} readContext={ctx} ports={ports} onResult={onResult} /></I18nProvider>;
  }

  it.each([["en", E], ["ar", A]] as const)("(%s) offers the one entry, named from the catalog, and choosing it navigates through the guard", async (locale, L) => {
    const p = makePorts("now");
    render(<Host locale={locale} ctx={() => makeCtx({ perms: [IMPORT] })} ports={p.ports} onResult={vi.fn()} />);
    const button = screen.getByTestId("file-menu-button");
    expect(button).toHaveAccessibleName(L("cmd.menu.file"));
    await userEvent.click(button);
    expect(screen.getAllByRole("menuitem").map((e) => e.textContent)).toEqual([L("cmd.file.import")]);
    await userEvent.click(screen.getByTestId("file-import"));
    expect(p.navigated).toEqual([["/company/imports"]]);
    expect(p.guardCalls()).toBe(1);
  });

  it("renders nothing without the permission, so the button and its name are absent", () => {
    render(<Host ctx={() => makeCtx({ perms: [] })} ports={makePorts().ports} onResult={vi.fn()} />);
    expect(screen.queryByTestId("file-menu-button")).toBeNull();
  });

  it("stale choice: permission lost after the menu was drawn refuses with the localized reason, opens nothing", async () => {
    const p = makePorts("now"), onResult = vi.fn();
    let ctx = makeCtx({ perms: [IMPORT] });
    render(<Host ctx={() => ctx} ports={p.ports} onResult={onResult} />);
    await userEvent.click(screen.getByTestId("file-menu-button"));
    ctx = makeCtx({ perms: [] });
    await userEvent.click(screen.getByTestId("file-import"));
    expect(p.navigated).toEqual([]);
    expect(onResult).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ kind: "refused-permission", messageKey: REASON_MESSAGE_KEYS["not-authorized"] }));
  });

  it("stale company or shell instance: a choice made after the company changed refuses as context-changed and opens nothing", async () => {
    const p = makePorts("now"), onResult = vi.fn();
    let ctx = makeCtx({ perms: [IMPORT], companyId: "c1", epoch: 1 });
    render(<Host ctx={() => ctx} ports={p.ports} onResult={onResult} />);
    await userEvent.click(screen.getByTestId("file-menu-button"));
    ctx = makeCtx({ perms: [IMPORT], companyId: "c2", epoch: 1 });
    await userEvent.click(screen.getByTestId("file-import"));
    expect(p.navigated).toEqual([]);
    expect(onResult).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ kind: "refused-stale", reason: "context-changed" }));
  });

  it("the decision after the Stay/Discard question is made on the CURRENT permissions: revoked meanwhile, nothing opens and the refusal is reported", async () => {
    const p = makePorts("defer"), onResult = vi.fn();
    let ctx = makeCtx({ perms: [IMPORT] });
    render(<Host ctx={() => ctx} ports={p.ports} onResult={onResult} />);
    await userEvent.click(screen.getByTestId("file-menu-button"));
    await userEvent.click(screen.getByTestId("file-import"));
    ctx = makeCtx({ perms: [] });
    act(() => p.release());
    expect(p.navigated).toEqual([]);
    expect(onResult).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ kind: "refused-permission" }));
  });

  it("a File command whose capability the screen does not advertise is not offered (never a dead entry)", () => {
    const gated = createCommandRegistry([{ ...FILE_COMMANDS[0]!, requiresCapability: "file.import" }], catalog);
    render(<I18nProvider catalog={catalog} defaultLocale="en"><FileMenu registry={gated} readContext={() => makeCtx({ perms: [IMPORT] })} ports={makePorts().ports} onResult={vi.fn()} /></I18nProvider>);
    expect(screen.queryByTestId("file-menu-button")).toBeNull();
  });

  it("the Stay/Discard question is not reported as a refusal (the dialog is the feedback); the late outcome is", async () => {
    const p = makePorts("defer"), onResult = vi.fn();
    render(<Host ctx={() => makeCtx({ perms: [IMPORT] })} ports={p.ports} onResult={onResult} />);
    await userEvent.click(screen.getByTestId("file-menu-button"));
    await userEvent.click(screen.getByTestId("file-import"));
    expect(onResult).not.toHaveBeenCalled();
    act(() => p.release());
    expect(p.navigated).toEqual([["/company/imports"]]);
    expect(onResult).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ kind: "executed" }));
  });
});

const importApi = () => ({
  importAdapters: vi.fn().mockResolvedValue({
    adapters: IMPORT_ADAPTERS.map((code) => ({ code, version: 1, nameAr: `ع-${code}`, nameEn: `E-${code}`, canUpload: true })),
    limits: { maxFileBytes: 10485760, maxRows: 50000, maxColumns: 50, formats: ["xlsx", "csv"], encodings: ["utf-8"] },
  }),
  listImports: vi.fn().mockResolvedValue({ imports: [] }),
  uploadImport: vi.fn(),
  getImportSettings: vi.fn().mockResolvedValue({ settings: { retentionDays: 30, pendingExpiryDays: 30, revision: 1, configured: true }, can: { configure: true } }),
});
const WITH_IMPORT = [...ALL_PERMISSIONS, "company.imports.view", "company.imports.upload"];
const header = () => document.querySelector(".header-tools") as HTMLElement;

describe.each([["ar", A], ["en", E]] as const)("File menu in the application (%s)", (locale, L) => {
  const toLocale = async () => { if (locale === "en") await userEvent.click(within(header()).getByRole("button", { name: "English" })); };

  it("is the first menu of the bar; choosing Import data opens the shared import screen and starts no upload", async () => {
    const api = importApi();
    renderApp(signedIn(api, ["company.imports.view", "company.imports.upload", "company.accounts.view"]));
    await screen.findByTestId("company-name");
    await toLocale();
    const bar = within(header()).getByRole("toolbar", { name: L("view.menu_bar") });
    const order = Array.from(bar.querySelectorAll("button[aria-haspopup='menu']")).map((b) => b.getAttribute("data-testid"));
    expect(order[0]).toBe("file-menu-button");
    expect(order).toContain("go-menu-button");
    await userEvent.click(screen.getByTestId("file-menu-button"));
    await userEvent.click(screen.getByTestId("file-import"));
    await waitFor(() => expect(window.location.hash).toBe("#/company/imports"));
    await userEvent.click(await screen.findByRole("button", { name: L("imp.new_title") }));   // the upload stage lives in the New import wizard
    expect(await screen.findByLabelText(new RegExp(L("imp.adapter")))).toBeInTheDocument();
    expect(api.uploadImport).not.toHaveBeenCalled();
    await userEvent.click(screen.getByTestId("file-menu-button"));
    expect(screen.getByTestId("file-import")).toHaveAttribute("aria-current", "page");
  });

  it("is absent for a user without the import permission (and so is the sidebar entry)", async () => {
    renderApp(signedIn({}, ["company.accounts.view"]));
    await screen.findByTestId("company-name");
    await toLocale();
    expect(screen.queryByTestId("file-menu-button")).toBeNull();
    expect(screen.queryByText(L("cmd.file.import"))).toBeNull();
  });

  it("an unsaved draft is guarded: File > Import data asks first, Stay keeps the draft and the address, Discard opens the import screen", async () => {
    const profile = { nameAr: "شركة الأمل", nameEn: "Amal Co", legalName: null, commercialRegistrationNo: null, taxRegistrationNo: null, countryCode: "SA", addressLine1: null, addressLine2: null, city: "Riyadh", region: null, postalCode: null, phone: null, email: null, website: null };
    renderApp(signedIn({ ...importApi(), getProfile: vi.fn().mockResolvedValue({ profile, revision: 1, updatedAtUtc: null, projection: "synced" }) }, WITH_IMPORT));
    await screen.findByTestId("company-name");
    window.location.hash = "#/company/details";
    fireEvent(window, new HashChangeEvent("hashchange"));
    const city = await screen.findByDisplayValue("Riyadh");
    await userEvent.type(city, "X");
    await toLocale();
    await userEvent.click(screen.getByTestId("file-menu-button"));
    await userEvent.click(screen.getByTestId("file-import"));
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(within(dialog).getByRole("button", { name: L("unsaved.stay") }));
    await new Promise((r) => setTimeout(r, 50));
    expect(window.location.hash).toBe("#/company/details");
    expect(screen.getByDisplayValue("RiyadhX")).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("file-menu-button"));
    await userEvent.click(screen.getByTestId("file-import"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: L("unsaved.discard") }));
    await waitFor(() => expect(window.location.hash).toBe("#/company/imports"));
  });
});
