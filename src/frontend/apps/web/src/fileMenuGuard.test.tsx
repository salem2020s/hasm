import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import * as router from "./router";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/**
 * R5-B2 review F2 (PR 469): the File command must leave the page ONLY through the unsaved-changes guard (so the late decision is re-checked), not through the router blocker alone.
 * The shell's `navigate` is observed: with unsaved input it must not be called until the user chose Discard. A File port that runs the action at once calls it first (the blocker would
 * still ask, so the address alone cannot tell the two apart).
 */
vi.mock("./router", async (orig) => { const real = await orig<typeof import("./router")>(); return { ...real, navigate: vi.fn(real.navigate) }; });

beforeEach(() => { localStorage.clear(); window.location.hash = ""; vi.mocked(router.navigate).mockClear(); });
const profile = { nameAr: "شركة الأمل", nameEn: "Amal Co", legalName: null, commercialRegistrationNo: null, taxRegistrationNo: null, countryCode: "SA", addressLine1: null, addressLine2: null, city: "Riyadh", region: null, postalCode: null, phone: null, email: null, website: null };

describe("File > Import data with unsaved input", () => {
  it("does not navigate before Discard (Stay never navigates); Discard navigates exactly once to the import screen", async () => {
    const api = { importAdapters: vi.fn().mockResolvedValue({ adapters: [], limits: { maxFileBytes: 1, maxRows: 1, maxColumns: 1, formats: [], encodings: [] } }), listImports: vi.fn().mockResolvedValue({ imports: [] }),
      getImportSettings: vi.fn().mockResolvedValue({ settings: { retentionDays: 30, pendingExpiryDays: 30, revision: 1, configured: true }, can: { configure: true } }),
      getProfile: vi.fn().mockResolvedValue({ profile, revision: 1, updatedAtUtc: null, projection: "synced" }) };
    renderApp(signedIn(api, [...ALL_PERMISSIONS, "company.imports.view"]));
    await screen.findByTestId("company-name");
    window.location.hash = "#/company/details";
    fireEvent(window, new HashChangeEvent("hashchange"));
    await userEvent.type(await screen.findByDisplayValue("Riyadh"), "X");
    vi.mocked(router.navigate).mockClear();
    await userEvent.click(screen.getByTestId("file-menu-button"));
    await userEvent.click(screen.getByTestId("file-import"));
    const dialog = await screen.findByRole("dialog");
    expect(router.navigate, "nothing navigates while the question is open").not.toHaveBeenCalled();
    await userEvent.click(within(dialog).getByRole("button", { name: catalog.ar["unsaved.stay"]! }));
    expect(router.navigate).not.toHaveBeenCalled();
    await userEvent.click(screen.getByTestId("file-menu-button"));
    await userEvent.click(screen.getByTestId("file-import"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: catalog.ar["unsaved.discard"]! }));
    await waitFor(() => expect(window.location.hash).toBe("#/company/imports"));
    expect(router.navigate).toHaveBeenCalledExactlyOnceWith("/company/imports");
  });
});
