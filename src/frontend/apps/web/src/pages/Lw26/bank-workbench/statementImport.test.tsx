import { ApiError } from "@hasm/api-client";
import { I18nProvider, type Catalog } from "@hasm/ui";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { catalog as baseCatalog } from "../../../messages";
import { bankImportAr, bankImportEn } from "../../../messages.lwb1.bankimport";
import { lwb1Ar, lwb1En } from "../../Lw16/kit/catalog";
import { sameKeys } from "../../Lw16/kit/testKit";
import { STATEMENT_MAX_BYTES, StatementImportPage, type StatementUploadTransport } from "./StatementImportPage";

const catalog: Catalog = { ar: { ...baseCatalog.ar, ...lwb1Ar, ...bankImportAr }, en: { ...baseCatalog.en, ...lwb1En, ...bankImportEn } };
const ACC = "22222222-2222-2222-2222-222222222222";
const accounts = [{ id: ACC, code: "1010", label: "Main bank" }, { id: "33333333-3333-3333-3333-333333333333", code: "1020", label: "Savings" }];
const body = { importId: "imp-1", supplied: 5, created: 3, accepted: 2, duplicates: 1, inReview: 1 };
const T = bankImportEn;

function setup(post: (path: string) => Promise<{ status: number; body: unknown }>, locale: "ar" | "en" = "en", can?: (p: string) => boolean) {
  localStorage.setItem("hasm.locale", locale);
  const transport = { postCsv: vi.fn(post) } as unknown as StatementUploadTransport & { postCsv: ReturnType<typeof vi.fn> };
  render(<I18nProvider catalog={catalog} defaultLocale={locale}><StatementImportPage transport={transport} accounts={accounts} can={can} /></I18nProvider>);
  return transport;
}
const csv = (name = "s.csv", size?: number) => { const f = new File(["a,b"], name, { type: "text/csv" }); if (size !== undefined) Object.defineProperty(f, "size", { value: size }); return f; };
function pickAccount() {
  const input = screen.getByRole("combobox");
  fireEvent.focus(input);
  fireEvent.change(input, { target: { value: "Main" } });
  fireEvent.keyDown(input, { key: "ArrowDown" });
  fireEvent.keyDown(input, { key: "Enter" });
  return input;
}
const pickFile = (f: File) => fireEvent.change(screen.getByLabelText(new RegExp(`^${T["lwb1.bankimport.file"].replace(/[()]/g, "\\$&")}`)), { target: { files: [f] } });
const submit = () => fireEvent.click(screen.getByRole("button", { name: T["lwb1.bankimport.submit"] }));
const refusal = (status: number, code: string) => async () => { throw new ApiError(status, code); };

async function sendWith(post: () => Promise<{ status: number; body: unknown }>) {
  const transport = setup(post);
  const input = pickAccount();
  const f = csv();
  pickFile(f);
  submit();
  await waitFor(() => expect(transport.postCsv).toHaveBeenCalled());
  return { transport, input, f };
}

describe("LW-V4 bank statement import (screen A)", () => {
  it("201: shows the server counts exactly and posts the raw file to the account path", async () => {
    const { transport, f } = await sendWith(async () => ({ status: 201, body }));
    expect(await screen.findByText(T["lwb1.bankimport.created.title"])).toBeInTheDocument();
    expect(transport.postCsv.mock.calls[0][0]).toBe(`/api/v1/company/bank-reconciliation/accounts/${ACC}/statements`);
    expect(transport.postCsv.mock.calls[0][1]).toBe(f);
    const summary = screen.getByTestId("bank-import-summary");
    for (const v of ["imp-1", "5", "3", "2", "1"]) expect(summary.textContent).toContain(v);
  });

  it("200: all duplicates has its own message", async () => {
    await sendWith(async () => ({ status: 200, body: { ...body, created: 0, duplicates: 5 } }));
    expect(await screen.findByText(T["lwb1.bankimport.duplicates.title"])).toBeInTheDocument();
    expect(screen.queryByText(T["lwb1.bankimport.created.title"])).toBeNull();
  });

  it.each([
    [409, "statement_file_already_imported", "lwb1.bankimport.error.statement_file_already_imported", "bank-import-error"],
    [413, "payload_too_large", "lwb1.bankimport.error.payload_too_large", "bank-import-error"],
    [415, "unsupported_media_type", "lwb1.bankimport.error.unsupported_media_type", "bank-import-error"],
    [501, "statement_source_store_not_configured", "lwb1.bankimport.gated.statement_source_store_not_configured", "bank-import-gated-state"],
    [403, "forbidden", "lwb1.bankimport.forbidden", "bank-import-forbidden-state"],
  ])("%i %s: translated message and the account and file are kept", async (status, code, key, testId) => {
    const { input, f } = await sendWith(refusal(status, code));
    const panel = await screen.findByTestId(testId);
    expect(panel.textContent).toContain(T[key]);
    expect((input as HTMLInputElement).value).toContain("Main bank");
    expect(screen.getByTestId("bank-import-chosen").textContent).toContain(f.name);
  });

  it("an unknown code shows the generic message with the code", async () => {
    await sendWith(refusal(500, "boom_code"));
    expect((await screen.findByTestId("bank-import-error")).textContent).toContain("boom_code");
  });

  it("an oversize file is refused on the client without a call, and stays chosen", async () => {
    const transport = setup(async () => ({ status: 201, body }));
    pickAccount();
    pickFile(csv("big.csv", STATEMENT_MAX_BYTES + 1));
    submit();
    expect(await screen.findByText(T["lwb1.bankimport.tooLarge"])).toBeInTheDocument();
    expect(transport.postCsv).not.toHaveBeenCalled();
    expect(screen.getByTestId("bank-import-chosen").textContent).toContain("big.csv");
  });

  it("missing account and file are refused without a call", async () => {
    const transport = setup(async () => ({ status: 201, body }));
    submit();
    expect((await screen.findAllByText(T["lwb1.bankimport.required"])).length).toBe(2);
    expect(transport.postCsv).not.toHaveBeenCalled();
  });

  it("a non-CSV pick clears the chooser and keeps the not-CSV error, also after pressing Import", async () => {
    const transport = setup(async () => ({ status: 201, body }));
    pickAccount();
    const input = screen.getByLabelText(/Statement file/) as HTMLInputElement;
    const bad = new File(["x"], "s.pdf", { type: "application/pdf" });
    fireEvent.change(input, { target: { files: [bad] } });
    expect(input.value).toBe("");
    expect(screen.getByText(T["lwb1.bankimport.notCsv"])).toBeInTheDocument();
    submit();
    expect(await screen.findByText(T["lwb1.bankimport.notCsv"])).toBeInTheDocument();
    expect(transport.postCsv).not.toHaveBeenCalled();
    pickFile(csv());
    expect(screen.queryByText(T["lwb1.bankimport.notCsv"])).toBeNull();
  });

  it("the file chooser accepts CSV only", () => {
    setup(async () => ({ status: 201, body }));
    expect(screen.getByLabelText(/Statement file/).getAttribute("accept")).toBe(".csv,text/csv");
  });

  it("the account is chosen with the keyboard and the form is submitted with Enter", async () => {
    const transport = setup(async () => ({ status: 201, body }));
    const input = pickAccount();
    expect((input as HTMLInputElement).value).toContain("Main bank");
    pickFile(csv());
    fireEvent.submit(screen.getByRole("form", { name: T["lwb1.bankimport.title"] }));
    await waitFor(() => expect(transport.postCsv).toHaveBeenCalledTimes(1));
  });

  it("without the display permission the forbidden state shows and nothing is rendered to send", () => {
    setup(async () => ({ status: 201, body }), "en", () => false);
    expect(screen.getByTestId("bank-import-forbidden")).toBeInTheDocument();
    expect(screen.queryByRole("combobox")).toBeNull();
  });

  it("Arabic renders right to left and English left to right", () => {
    setup(async () => ({ status: 201, body }), "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByRole("button", { name: bankImportAr["lwb1.bankimport.submit"] })).toBeInTheDocument();
  });

  it("English renders left to right", () => {
    setup(async () => ({ status: 201, body }), "en");
    expect(document.documentElement.dir).toBe("ltr");
  });

  it("catalog keys match in both languages and are prefixed", () => {
    const d = sameKeys(bankImportAr, bankImportEn);
    expect(d.onlyAr).toEqual([]);
    expect(d.onlyEn).toEqual([]);
    expect(Object.keys(bankImportEn).every((k) => k.startsWith("lwb1.bankimport."))).toBe(true);
  });
});
