import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { apiError, fakeClient, renderApp } from "./test-utils";

beforeEach(() => {
  localStorage.clear();
  window.location.hash = "";
});

/** QA-05: a login refused with 503 service_unavailable (database down or starting) shows the actionable, localized message, not the generic one, and never a raw code. */
describe("sign-in while the service or database is unavailable", () => {
  it.each(["ar", "en"] as const)("shows the localized service_unavailable message (%s)", async (lang) => {
    localStorage.setItem("hasm.locale", lang);
    const login = vi.fn().mockRejectedValue(apiError(503, "service_unavailable"));
    renderApp(fakeClient({ login }));
    await userEvent.type(await screen.findByLabelText(new RegExp(catalog[lang]["login.user"]!)), "amal");
    await userEvent.type(screen.getByLabelText(new RegExp(catalog[lang]["login.password"]!)), "Some-Password-1");
    await userEvent.click(screen.getByRole("button", { name: catalog[lang]["login.submit"]! }));
    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent(catalog[lang]["error.service_unavailable"]!);
    expect(alert.textContent).not.toMatch(/service_unavailable|Npgsql|55432/);
  });
});
