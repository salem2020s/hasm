import { fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { renderApp, signedIn } from "./test-utils";

/** R5-1b: how the shell reports a Go entry that stopped being available at the moment it was chosen. GoMenu is replaced by a stub that raises the refusal, so only the shell wiring is under test. */
vi.mock("./GoMenu", () => ({
  GoMenu: ({ onOpen, onUnavailable }: { onOpen: (r: string) => void; onUnavailable: (r: string) => void }) => (
    <><button type="button" data-testid="stub-refuse" onClick={() => onUnavailable("/accounting/journal")}>refuse</button><button type="button" data-testid="stub-open" onClick={() => onOpen("/company/accounts")}>open</button></>
  ),
}));

beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

describe("stale Go choice in the shell", () => {
  it.each([["ar", "go.unavailable"], ["en", "go.unavailable"]] as const)("shows the explanation (%s), leaves the page where it is, and clears it on the next navigation", async (locale, key) => {
    renderApp(signedIn({}, ["company.accounts.view"]));
    await screen.findByTestId("company-name");
    if (locale === "en") await userEvent.click(screen.getByRole("button", { name: "English" }));
    const before = window.location.hash;
    await userEvent.click(screen.getByTestId("stub-refuse"));
    const note = await screen.findByTestId("go-unavailable");
    expect(note).toHaveAttribute("role", "alert");
    expect(note).toHaveTextContent(catalog[locale][key]!);
    expect(window.location.hash).toBe(before);
    await userEvent.click(screen.getByTestId("stub-open"));
    await waitFor(() => expect(window.location.hash).toBe("#/company/accounts"));
    expect(screen.queryByTestId("go-unavailable")).toBeNull();
    fireEvent(window, new HashChangeEvent("hashchange"));
  });
});
