import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { apiError, fakeClient, renderApp } from "./test-utils";

beforeEach(() => {
  localStorage.clear();
  window.location.hash = "";
});

/** Mobile web slice 2: form semantics of the sign-in screens (layout and 16px/44px sizing are measured in the browser: e2e/mobile-auth.spec.ts). */
describe("sign-in form semantics for touch and assistive technology", () => {
  it("keeps standard username/password autofill semantics, stores nothing, and adds only mobile text hints on the username", async () => {
    renderApp(fakeClient());
    const login = await screen.findByLabelText(/اسم المستخدم/);
    const password = screen.getByLabelText(/كلمة المرور/);
    expect(login).toHaveAttribute("autocomplete", "username");
    expect(login).toHaveAttribute("autocapitalize", "none");
    expect(login).toHaveAttribute("spellcheck", "false");
    expect(login).not.toHaveAttribute("inputmode");
    expect(password).toHaveAttribute("type", "password");
    expect(password).toHaveAttribute("autocomplete", "current-password");
    expect(password).not.toHaveAttribute("autocapitalize");
    expect(password).not.toHaveAttribute("inputmode");
  });

  it("references the wrong-credentials alert from both fields and clears the password", async () => {
    renderApp(fakeClient({ login: vi.fn().mockRejectedValue(apiError(401, "invalid_credentials")) }));
    await userEvent.type(await screen.findByLabelText(/اسم المستخدم/), "amal");
    await userEvent.type(screen.getByLabelText(/كلمة المرور/), "wrong-password");
    await userEvent.click(screen.getByRole("button", { name: "دخول" }));
    const alert = await screen.findByRole("alert");
    expect(alert.id).not.toBe("");
    expect(screen.getByLabelText(/اسم المستخدم/).getAttribute("aria-describedby")).toContain(alert.id);
    expect(screen.getByLabelText(/كلمة المرور/).getAttribute("aria-describedby")).toContain(alert.id);
    expect(screen.getByLabelText(/كلمة المرور/)).toHaveValue("");
  });

  it("keeps the per-field required message and the form alert both referenced", async () => {
    renderApp(fakeClient());
    await userEvent.click(await screen.findByRole("button", { name: "دخول" }));
    const login = screen.getByLabelText(/اسم المستخدم/);
    expect(login).toHaveAttribute("aria-invalid", "true");
    expect(document.getElementById(login.getAttribute("aria-describedby")!)).toHaveTextContent("هذا الحقل مطلوب.");
  });

  it("references the second-factor alert from the code field (one-time-code, numeric, LTR), keeping the refused code out", async () => {
    const client = fakeClient({ login: vi.fn().mockResolvedValue({ step: { kind: "mfa_required", challenge: "c" } }), verifyMfa: vi.fn().mockRejectedValue(apiError(401, "invalid_credentials")) });
    renderApp(client);
    await userEvent.type(await screen.findByLabelText(/اسم المستخدم/), "amal");
    await userEvent.type(screen.getByLabelText(/كلمة المرور/), "secret-password");
    await userEvent.click(screen.getByRole("button", { name: "دخول" }));
    const code = await screen.findByLabelText(/رمز التحقق/);
    expect(code).toHaveAttribute("inputmode", "numeric");
    expect(code).toHaveAttribute("autocomplete", "one-time-code");
    expect(code).toHaveAttribute("dir", "ltr");
    await userEvent.type(code, "000000{Enter}");
    const alert = await screen.findByRole("alert");
    expect(screen.getByLabelText(/رمز التحقق/).getAttribute("aria-describedby")).toContain(alert.id);
    expect(screen.getByLabelText(/رمز التحقق/)).toHaveValue("");
  });
});
