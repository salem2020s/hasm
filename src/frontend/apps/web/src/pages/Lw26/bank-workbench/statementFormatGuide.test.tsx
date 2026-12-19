import { I18nProvider, useI18n, type Catalog } from "@hasm/ui";
import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { catalog as baseCatalog } from "../../../messages";
import { bankImportAr, bankImportEn } from "../../../messages.lwb1.bankimport";
import { reconAr, reconEn } from "../../../messages.lwb1.recon";
import { lwb1Ar, lwb1En } from "../../Lw16/kit/catalog";
import { StatementFormatGuide } from "./StatementFormatGuide";
import { StatementImportPage, type StatementUploadTransport } from "./StatementImportPage";

/** WP-C2-5 / F11: Screen A format region. The recon catalog is merged here because its registration in messages.ts is held. */
const catalog: Catalog = { ar: { ...baseCatalog.ar, ...lwb1Ar, ...bankImportAr, ...reconAr }, en: { ...baseCatalog.en, ...lwb1En, ...bankImportEn, ...reconEn } };
const ACC = "22222222-2222-2222-2222-222222222222";

function LangSwitch() {
  const { setLocale } = useI18n();
  return <button type="button" onClick={() => setLocale("ar")}>to-ar</button>;
}
function mount(locale: "ar" | "en" = "en") {
  localStorage.setItem("hasm.locale", locale);
  const transport = { postCsv: vi.fn(async () => ({ status: 201, body: {} })) } as unknown as StatementUploadTransport & { postCsv: ReturnType<typeof vi.fn> };
  const view = render(<I18nProvider catalog={catalog} defaultLocale={locale}><LangSwitch /><StatementImportPage transport={transport} accounts={[{ id: ACC, label: "Main bank" }]} /></I18nProvider>);
  return { transport, view };
}

describe("statement import format region (WP-C2-5, F11)", () => {
  it("is present, closed by default, and opening it issues no request", () => {
    const { transport } = mount();
    const toggle = screen.getByTestId("bank-import-format-toggle");
    expect(toggle.textContent).toBe(reconEn["lwb1.recon.bankimport.format.title"]);
    expect(toggle.getAttribute("aria-expanded")).toBe("false");
    expect(screen.getByTestId("bank-import-format-body").hasAttribute("hidden")).toBe(true);
    fireEvent.click(toggle);
    expect(toggle.getAttribute("aria-expanded")).toBe("true");
    expect(screen.getByTestId("bank-import-format-body").hasAttribute("hidden")).toBe(false);
    expect(toggle.getAttribute("aria-controls")).toBe(screen.getByTestId("bank-import-format-body").id);
    expect(transport.postCsv).not.toHaveBeenCalled();
  });

  it("lists every rule and the example as a left-to-right block with its three lines", () => {
    mount();
    fireEvent.click(screen.getByTestId("bank-import-format-toggle"));
    for (const r of ["encoding", "required", "amount", "optional", "refusal"]) expect(screen.getByText(reconEn[`lwb1.recon.bankimport.format.rule.${r}`]!)).toBeInTheDocument();
    const pre = screen.getByTestId("bank-import-format-example");
    expect(pre.tagName).toBe("PRE");
    expect(pre.getAttribute("dir")).toBe("ltr");
    expect(pre.getAttribute("tabindex")).toBe("0");
    expect(pre.getAttribute("aria-label")).toBeTruthy();
    expect(pre.textContent!.split("\n")).toEqual([
      "date,amount,currency,bank_txn_id,reference",
      "2026-01-31,-250.00,USD,TX-0001,Rent January",
      "2026-02-01,1200.00,USD,TX-0002,Customer payment",
    ]);
  });

  it("keeps its open state across a language switch and shows the Arabic texts", () => {
    mount();
    fireEvent.click(screen.getByTestId("bank-import-format-toggle"));
    fireEvent.click(screen.getByText("to-ar"));
    const toggle = screen.getByTestId("bank-import-format-toggle");
    expect(toggle.getAttribute("aria-expanded")).toBe("true");
    expect(toggle.textContent).toBe(reconAr["lwb1.recon.bankimport.format.title"]);
    expect(screen.getByText(reconAr["lwb1.recon.bankimport.format.rule.amount"]!)).toBeInTheDocument();
    expect(screen.getByTestId("bank-import-format-example").getAttribute("dir")).toBe("ltr");
  });

  it("renders alone (the same component, no page)", () => {
    render(<I18nProvider catalog={catalog} defaultLocale="en"><StatementFormatGuide /></I18nProvider>);
    expect(screen.getByTestId("bank-import-format")).toBeInTheDocument();
  });
});
