import { I18nProvider, Combobox } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { accountPickerOptions } from "./reportPickers";

const accounts = [
  { id: "p", code: "11", nameAr: "الأصول المتداولة", nameEn: "Current assets", parentId: null },
  { id: "c", code: "1101", nameAr: "الصندوق", nameEn: "Cash", parentId: "p" },
];

describe("QA-027 report pickers on the shared Combobox", () => {
  it("shows the parent as hierarchy hint and finds by code, Arabic (with alef variants) and English name", async () => {
    const onChange = vi.fn();
    const opts = accountPickerOptions(accounts, "en");
    expect(opts[1]!.label).toBe("Cash ‹ 11 Current assets");
    render(<I18nProvider catalog={catalog} defaultLocale="en"><Combobox label="acct" value="" options={opts} onChange={onChange} /></I18nProvider>);
    const box = screen.getByRole("combobox", { name: "acct" });
    await userEvent.type(box, "الاصول");           // plain alef finds the hamza form
    expect(await screen.findAllByRole("option")).toHaveLength(2); // the parent itself and its child through the parent text
    await userEvent.clear(box);
    await userEvent.type(box, "1101");
    await userEvent.click(await screen.findByRole("option", { name: /1101/ }));
    expect(onChange).toHaveBeenCalledWith("c", expect.anything());
  });
  it("never commits free text", async () => {
    const onChange = vi.fn();
    render(<I18nProvider catalog={catalog} defaultLocale="en"><Combobox label="acct" value="" options={accountPickerOptions(accounts, "en")} onChange={onChange} /></I18nProvider>);
    await userEvent.type(screen.getByRole("combobox", { name: "acct" }), "zzz{Enter}");
    expect(onChange).not.toHaveBeenCalled();
  });
});
