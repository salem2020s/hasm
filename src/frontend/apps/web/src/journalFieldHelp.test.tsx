import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it } from "vitest";
import { FIELD_HELP } from "./learning/fieldHelp";
import { A, E, journalClient, mountApp, openNew, openPanel, pickAccount, toEnglish, typeAmount } from "./fixtures/journalKit";
import { assistantBus } from "./learning/assistant/events";

/** UI slice 7b: field-level help (learningFieldHelp) for the journal fields: bilingual, on focus only, independent of the other choices, never altering the field. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; assistantBus.clear(); });
const help = () => screen.getByTestId("assist-field-state");

describe("field-level help on the journal", () => {
  it("shows the focused field's help in English, then another field's, and the idle text when a plain control is focused", async () => {
    mountApp(journalClient(), { fieldHelp: true });
    await screen.findByTestId("company-name");
    toEnglish();
    await openNew(E("jrn.new"));
    await openPanel();
    expect(help()).toHaveTextContent("Select a field that has help to see it here.");
    await userEvent.click(document.getElementById("jrn-date") as HTMLElement);
    await waitFor(() => expect(help()).toHaveTextContent("The entry date decides the fiscal period"));
    expect(help()).toHaveAttribute("data-field", "journal.date");
    await userEvent.click(document.getElementById("jrn-desc") as HTMLElement);
    await waitFor(() => expect(help()).toHaveTextContent("Office rent paid for November 2026"));
    expect(help()).toHaveTextContent("The description is optional, but filling it in is recommended");
    await userEvent.click(screen.getAllByLabelText(E("jrn.debit"))[0] as HTMLElement);
    await waitFor(() => expect(help()).toHaveTextContent("When rent is paid in cash, the debit increases rent expense"));
    await userEvent.click(screen.getAllByLabelText(E("jrn.credit"))[0] as HTMLElement);
    await waitFor(() => expect(help()).toHaveTextContent("enter the amount paid in Credit on the Cash line"));
    await userEvent.click(screen.getAllByRole("combobox", { name: E("jrn.account") })[0] as HTMLElement);
    await waitFor(() => expect(help()).toHaveTextContent("Choose a postable account"));
    await pickAccount(0, "Rent", true); await typeAmount("debit", 0, "5", true);
    await pickAccount(1, "Cash", true); await typeAmount("credit", 1, "5", true);
    await userEvent.click(screen.getByRole("button", { name: E("jrn.save_draft") }));     // enabled once the lines are valid; focusing it shows its help
    await waitFor(() => expect(help()).toHaveTextContent("Saving a draft is not submission, approval or posting"));
  });

  it("is Arabic RTL with البيان and the Arabic text of the same fields", async () => {
    mountApp(journalClient(), { fieldHelp: true });
    await openNew();
    await openPanel();
    await userEvent.click(document.getElementById("jrn-desc") as HTMLElement);
    await waitFor(() => expect(help()).toHaveTextContent("حقل البيان اختياري"));
    expect(help()).toHaveAttribute("dir", "rtl");
    expect(within(help()).getByText("البيان")).toBeInTheDocument();
    fireEvent.focusIn(document.getElementById("jrn-date") as HTMLElement);
    await waitFor(() => expect(help()).toHaveTextContent("يحدّد تاريخ القيد الفترة المالية"));
    expect(A("jrn.date")).toBe("التاريخ");
  });

  it("every journal field has help text and focusing a field never changes its value", async () => {
    mountApp(journalClient(), { fieldHelp: true });
    await openNew();
    await openPanel();
    const date = document.getElementById("jrn-date") as HTMLInputElement;
    const before = date.value;
    await userEvent.click(date);
    await waitFor(() => expect(help()).toHaveAttribute("data-field", "journal.date"));
    expect(date.value).toBe(before);
    expect(Object.keys(FIELD_HELP["accounting.journal"]!)).toHaveLength(8);
  });

  it("is absent when Field-level help is off even though Learning Mode and guided assistance are on", async () => {
    mountApp(journalClient(), { mode: true, guided: true });
    await openNew();
    await openPanel();
    expect(screen.queryByTestId("assist-field-help")).toBeNull();
  });
});
