import { I18nProvider } from "@hasm/ui";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { BackendAddressGate } from "./BackendAddressGate";
import { apiBaseUrl } from "./config";
import { catalog } from "./messages";

const native = vi.hoisted(() => ({ invoke: vi.fn() }));
vi.mock("@tauri-apps/api/core", () => ({ invoke: native.invoke }));
const tauri = () => { (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {}; };

const show = (locale: "ar" | "en") => {
  localStorage.setItem("hasm.locale", locale);
  return render(<I18nProvider catalog={catalog} defaultLocale={locale}><BackendAddressGate><p data-testid="app">app</p></BackendAddressGate></I18nProvider>);
};

beforeEach(() => { native.invoke.mockReset(); localStorage.clear(); });
afterEach(() => { delete (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__; });

describe("desktop first-run backend address (E10)", () => {
  it("web build: renders the app at once and never asks the native layer", () => {
    show("en");
    expect(screen.getByTestId("app")).toBeTruthy();
    expect(native.invoke).not.toHaveBeenCalled();
  });

  it("desktop with a stored origin: configures the API base and renders the app", async () => {
    tauri();
    native.invoke.mockResolvedValue("https://hasm.example.com");
    show("en");
    await screen.findByTestId("app");
    expect(native.invoke).toHaveBeenCalledWith("get_backend_origin");
    expect(apiBaseUrl).toBe("https://hasm.example.com");
  });

  for (const [locale, dir] of [["en", "ltr"], ["ar", "rtl"]] as const) {
    it(`desktop first run (${locale}, ${dir}): asks, validates, stores the normalised origin`, async () => {
      tauri();
      native.invoke.mockImplementation(async (cmd: string) => (cmd === "get_backend_origin" ? null : undefined));
      show(locale);
      const input = await screen.findByRole("textbox", { name: /(Server address|عنوان الخادم)/ });
      expect(document.documentElement.dir).toBe(dir);
      expect(input.getAttribute("dir")).toBe("ltr");   // an address is always read left to right
      expect(screen.queryByTestId("app")).toBeNull();
      const connect = screen.getByRole("button", { name: locale === "en" ? "Connect" : "اتصال" });

      await userEvent.type(input, "http://hasm.example.com");
      await userEvent.click(connect);
      expect(input.getAttribute("aria-invalid")).toBe("true");
      expect(document.getElementById("backend-address-error")!.textContent).toBe(catalog[locale]["backend.error.scheme"]);
      expect(native.invoke).not.toHaveBeenCalledWith("set_backend_origin", expect.anything());

      await userEvent.clear(input);
      await userEvent.type(input, "https://user:pw@hasm.example.com");
      await userEvent.click(connect);
      expect(document.getElementById("backend-address-error")!.textContent).toBe(catalog[locale]["backend.error.credentials"]);

      await userEvent.clear(input);
      await userEvent.type(input, " https://hasm.example.com/ ");
      await userEvent.click(connect);
      await waitFor(() => expect(native.invoke).toHaveBeenCalledWith("set_backend_origin", { origin: "https://hasm.example.com" }));
    });
  }

  it("shows the refusal when the native layer cannot save, and allows another try", async () => {
    tauri();
    native.invoke.mockImplementation(async (cmd: string) => { if (cmd === "set_backend_origin") throw new Error("refused"); return null; });
    show("en");
    await userEvent.type(await screen.findByRole("textbox", { name: /Server address/ }), "https://hasm.example.com");
    await userEvent.click(screen.getByRole("button", { name: "Connect" }));
    expect((await screen.findByTestId("backend-save-failed")).getAttribute("role")).toBe("alert");
    expect((screen.getByRole("button", { name: "Connect" }) as HTMLButtonElement).disabled).toBe(false);
  });

  it("asks (with a notice) when the stored settings cannot be read, instead of guessing a server", async () => {
    tauri();
    native.invoke.mockRejectedValue(new Error("io"));
    show("en");
    expect(await screen.findByTestId("backend-unavailable")).toBeTruthy();
    expect(screen.queryByTestId("app")).toBeNull();
  });
});
