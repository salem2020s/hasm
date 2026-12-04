import { fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { renderApp, signedIn } from "./test-utils";

/** R5-B2: how the shell reports a refused File command. FileMenu is replaced by a stub that raises results, so only the shell wiring is under test. */
vi.mock("./FileMenu", () => ({
  FileMenu: ({ onResult, ports }: { onResult: (r: unknown) => void; ports: { navigate: (p: string) => void } }) => (
    <>
      <button type="button" data-testid="stub-refuse" onClick={() => onResult({ kind: "refused-permission", id: "file.import", reason: "not-authorized", messageKey: "cmd.reason.not_authorized" })}>refuse</button>
      <button type="button" data-testid="stub-ok" onClick={() => onResult({ kind: "executed", id: "file.import" })}>ok</button>
      <button type="button" data-testid="stub-open" onClick={() => ports.navigate("/company/accounts")}>open</button>
    </>
  ),
}));

beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

describe("refused File command in the shell", () => {
  it.each(["ar", "en"] as const)("shows the localized reason (%s) without moving, clears it on success and on the next navigation", async (locale) => {
    renderApp(signedIn({}, ["company.accounts.view"]));
    await screen.findByTestId("company-name");
    if (locale === "en") await userEvent.click(screen.getByRole("button", { name: "English" }));
    const before = window.location.hash;
    await userEvent.click(screen.getByTestId("stub-refuse"));
    const note = await screen.findByTestId("command-refused");
    expect(note).toHaveAttribute("role", "alert");
    expect(note).toHaveTextContent(catalog[locale]["cmd.reason.not_authorized"]!);
    expect(window.location.hash).toBe(before);
    await userEvent.click(screen.getByTestId("stub-ok"));
    expect(screen.queryByTestId("command-refused")).toBeNull();
    await userEvent.click(screen.getByTestId("stub-refuse"));
    await screen.findByTestId("command-refused");
    await userEvent.click(screen.getByTestId("stub-open"));
    await waitFor(() => expect(window.location.hash).toBe("#/company/accounts"));
    expect(screen.queryByTestId("command-refused")).toBeNull();
    fireEvent(window, new HashChangeEvent("hashchange"));
  });
});
