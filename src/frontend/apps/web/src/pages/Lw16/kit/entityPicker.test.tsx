import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { ReceivablesStatementPage } from "../receivables-statement/ReceivablesStatementPage";
import { EntityLookupProvider, EntityPicker, type EntityLookups } from "./EntityPicker";
import { fakeTransport, renderLw16 } from "./testKit";

const PARTY = "11111111-1111-4111-8111-111111111111";
const ageingLike = () => ({ lines: [], opening: "0.000", closing: "0.000", currency: "JOD" });

describe("QA-L34-M5 record pickers on id filters", () => {
  it("offers a searchable party picker (server search) and sends the record id, not typed text", async () => {
    const search = vi.fn(async (text: string) => ({ items: [{ id: PARTY, label: "C-100 — Acme" }].filter((r) => r.label.toLowerCase().includes(text.toLowerCase())), total: 1 }));
    const lookups: EntityLookups = { search: { party: search } };
    const transport = fakeTransport(ageingLike);
    renderLw16(<EntityLookupProvider value={lookups}><ReceivablesStatementPage transport={transport} /></EntityLookupProvider>);
    const sel = await screen.findByRole("combobox", { name: "Party" });
    await screen.findByRole("option", { name: "C-100 — Acme" });
    await userEvent.selectOptions(sel, PARTY);
    await userEvent.selectOptions(screen.getByLabelText(/Kind|Type/i), "receivable");
    await userEvent.type(screen.getByLabelText(/Currency/i), "JOD");
    await userEvent.type(screen.getByLabelText(/From/i), "2026-01-01");
    await userEvent.type(screen.getByLabelText(/^To/i), "2026-01-31");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(transport.getJson.mock.calls[0]![0]).toContain(`partyId=${PARTY}`);
  });
  it("without lookups the plain id field remains", () => {
    renderLw16(<ReceivablesStatementPage transport={fakeTransport(ageingLike)} />);
    expect(screen.getAllByRole("textbox").length).toBeGreaterThan(0);
  });
  it("M3: a refused party lookup falls back to the plain id field with a hint, and the id typed is sent", async () => {
    const search = vi.fn(async () => { throw new Error("403"); });
    const transport = fakeTransport(ageingLike);
    renderLw16(<EntityLookupProvider value={{ search: { party: search } }}><ReceivablesStatementPage transport={transport} /></EntityLookupProvider>);
    await screen.findByText(/may not be allowed to view it/i);
    const box = screen.getByLabelText("Party");
    expect(box.tagName).toBe("INPUT");
    await userEvent.type(box, PARTY);
    expect((box as HTMLInputElement).value).toBe(PARTY);
  });
  it("M3: a preselected id shows the id as its label rather than generic text", async () => {
    const search = vi.fn(async () => ({ items: [], total: 0 }));
    renderLw16(<EntityLookupProvider value={{ search: { party: search } }}><EntityPicker kind="party" id="p" label="Party" value={PARTY} onChange={() => undefined} /></EntityLookupProvider>);
    expect(await screen.findByText(PARTY)).toBeInTheDocument();
  });
});
