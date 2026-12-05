import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { directionOf, findLanguage, resolveEffectiveLanguage, I18nProvider, LanguageSwitcher, useI18n } from "./index";

const catalog = { ar: { hello: "مرحبا" }, en: { hello: "Hello", onlyEn: "English only" } };

function Probe() {
  const { t } = useI18n();
  return <p>{t("hello")} / {t("onlyEn")}</p>;
}

describe("i18n", () => {
  beforeEach(() => localStorage.clear());

  it("maps Arabic to rtl and English to ltr", () => {
    expect(directionOf("ar")).toBe("rtl");
    expect(directionOf("en")).toBe("ltr");
  });

  it("applies lang/dir to the document and switches at runtime", () => {
    render(<I18nProvider catalog={catalog}><Probe /><LanguageSwitcher /></I18nProvider>);
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByText(/مرحبا/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button"));

    expect(document.documentElement.dir).toBe("ltr");
    expect(document.documentElement.lang).toBe("en");
    expect(screen.getByText("Hello / English only")).toBeInTheDocument();
  });

  it("falls back to English for missing translations", () => {
    render(<I18nProvider catalog={catalog}><Probe /></I18nProvider>);
    expect(screen.getByText("مرحبا / English only")).toBeInTheDocument();
  });
});

describe("language registry and effective language (Revision 6 foundation)", () => {
  beforeEach(() => localStorage.clear());

  it("resolves requested vs effective with bundled English fallback", () => {
    expect(resolveEffectiveLanguage("ar", ["ar", "en"])).toEqual({ requested: "ar", effective: "ar", fellBack: false });
    expect(resolveEffectiveLanguage("de", ["ar", "en"])).toEqual({ requested: "de", effective: "en", fellBack: true });
    expect(resolveEffectiveLanguage("xx", ["ar", "en"]).effective).toBe("en");
    expect(resolveEffectiveLanguage(null, ["ar", "en"]).effective).toBe("en");
    // registered but not bundled stays on English even if a catalog key appears
    expect(resolveEffectiveLanguage("de", ["ar", "en", "de"]).effective).toBe("en");
    expect(directionOf("ar")).toBe("rtl");
    expect(findLanguage("de")?.direction).toBe("ltr");
  });

  it("keeps a stored German preference as requested while rendering English LTR", () => {
    localStorage.setItem("hasm.locale", "de");
    function Req() {
      const { requestedLocale, locale, t } = useI18n();
      return <p>{requestedLocale}|{locale}|{t("hello")}</p>;
    }
    render(<I18nProvider catalog={catalog}><Req /></I18nProvider>);
    expect(screen.getByText("de|en|Hello")).toBeInTheDocument();
    expect(document.documentElement.dir).toBe("ltr");
    expect(document.documentElement.lang).toBe("en");
    expect(localStorage.getItem("hasm.locale")).toBe("de");
  });

  it("honours legacy stored ar/en values and ignores unknown codes", () => {
    localStorage.setItem("hasm.locale", "en");
    render(<I18nProvider catalog={catalog}><Probe /></I18nProvider>);
    expect(document.documentElement.dir).toBe("ltr");
    cleanup();
    localStorage.setItem("hasm.locale", "zz");
    render(<I18nProvider catalog={catalog}><Probe /></I18nProvider>);
    expect(document.documentElement.dir).toBe("rtl");
  });

  it("Arabic effective language is rtl", () => {
    localStorage.setItem("hasm.locale", "ar");
    render(<I18nProvider catalog={catalog}><Probe /></I18nProvider>);
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByText("مرحبا / English only")).toBeInTheDocument();
  });

  it("setLocale ignores an unregistered code and keeps the current language", () => {
    function Set() {
      const { setLocale, requestedLocale } = useI18n();
      return <button onClick={() => setLocale("zz")}>{requestedLocale}</button>;
    }
    localStorage.setItem("hasm.locale", "en");
    render(<I18nProvider catalog={catalog}><Set /></I18nProvider>);
    fireEvent.click(screen.getByRole("button"));
    expect(screen.getByRole("button").textContent).toBe("en");
    expect(localStorage.getItem("hasm.locale")).toBe("en");
    expect(document.documentElement.lang).toBe("en");
  });
});
