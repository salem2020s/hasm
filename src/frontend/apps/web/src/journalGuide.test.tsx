import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { A, E, clickSave, fillDate, fillDescription, journalClient, mountApp, openExisting, openNew, openPanel, pickAccount, savedEntry, toEnglish, typeAmount } from "./fixtures/journalKit";
import { companyToday } from "./format";
import { assistantBus, assistantDocuments } from "./learning/assistant/events";
import { apiError } from "./test-utils";

/** UI slice 7b: the journal guided procedure on the real screen. Every action is the user's own (type, choose, press Save); the guide only reads typed events. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; assistantBus.clear(); });

const GUIDED = { guided: true } as const;
const step = () => screen.getByTestId("guide-step").getAttribute("data-step");
const progress = () => screen.getByTestId("guide-progress").textContent;
const live = () => screen.getByTestId("guide-live").textContent;
const target = () => document.querySelector("[data-assist-target]")?.getAttribute("data-tour") ?? null;
const start = async () => { await userEvent.click(await screen.findByTestId("guide-primary")); await screen.findByTestId("guide-step"); };
/** New entry, panel open, guide started (English). */
async function begin(client = journalClient()) {
  mountApp(client, GUIDED);
  await screen.findByTestId("company-name");
  toEnglish();
  await openNew(E("jrn.new"));
  await openPanel();
  await start();
  return client;
}
const doDate = async () => fillDate();
const doDescription = async () => fillDescription("Office rent paid for November 2026");
const doAccount = async () => pickAccount(0, "Rent", true);
const doAmount = async () => typeAmount("debit", 0, "18.750", true);
const doBalance = async () => { await pickAccount(1, "Cash", true); await typeAmount("credit", 1, "18.750", true, false); };

describe("offer and rendering", () => {
  it("offers Start only voluntarily, for an editable draft, with the interface and steps in English LTR", async () => {
    mountApp(journalClient(), GUIDED);
    await screen.findByTestId("company-name");
    toEnglish();
    await openNew(E("jrn.new"));
    await openPanel();
    expect(screen.getByTestId("assist-guided")).toBeInTheDocument();
    const guide = await screen.findByTestId("guide");
    expect(guide).toHaveAttribute("dir", "ltr");
    expect(guide).toHaveAttribute("data-phase", "idle");                                       // nothing runs until the user presses Start
    expect(screen.getByTestId("guide-primary")).toHaveTextContent("Start guided procedure");
    expect(target()).toBeNull();                                                               // nothing is highlighted before Start
    expect(assistantBus.subscriberCount).toBe(0);                                              // and nothing is subscribed
    await start();
    expect(progress()).toBe("Step 1 of 6");
    expect(within(screen.getByTestId("guide-step")).getByRole("heading", { level: 5 })).toHaveTextContent("Set the entry date");
    await waitFor(() => expect(target()).toBe("journal.date"));
    expect(live()).toBe("Step 1 of 6: Set the entry date");
  });

  it("renders the same procedure in Arabic RTL with «الخطوة x من y», البيان and سطور القيد", async () => {
    mountApp(journalClient(), GUIDED);
    await openNew();
    await openPanel();
    const guide = await screen.findByTestId("guide");
    expect(guide).toHaveAttribute("dir", "rtl");
    expect(guide).toHaveAttribute("lang", "ar");
    await start();
    expect(progress()).toBe("الخطوة 1 من 6");
    await doDate();
    expect(progress()).toBe("الخطوة 2 من 6");
    expect(screen.getByTestId("guide-step")).toHaveTextContent("«البيان»");
    await doDescription();
    await waitFor(() => expect(screen.getByTestId("guide-step")).toHaveTextContent("سطور القيد"));
    expect(screen.getByTestId("guide-primary")).toHaveTextContent(A("guide.pause"));
    expect(screen.getByTestId("guide-unreviewed")).toHaveAttribute("data-content-status", "UNREVIEWED");
  });

  it("offers no guide to a user who cannot edit, and none for an entry that is not a draft", async () => {
    mountApp(journalClient({}, { existing: savedEntry(3), can: { create: false, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false } }), GUIDED);
    await screen.findByTestId("company-name");
    toEnglish();
    await openExisting();
    await openPanel();
    expect(await screen.findByTestId("guide-unavailable")).toHaveTextContent("You do not have permission to edit this entry");
    expect(screen.queryByTestId("guide-primary")).toBeNull();
  });

  it("explains that a posted entry is outside the draft procedure", async () => {
    mountApp(journalClient({}, { existing: savedEntry(3, "posted") }), GUIDED);
    await screen.findByTestId("company-name");
    toEnglish();
    await openExisting();
    await openPanel();
    expect(await screen.findByTestId("guide-unavailable")).toHaveTextContent("applies to entries that are drafts");
    expect(screen.queryByTestId("guide-primary")).toBeNull();
  });
});

describe("verified completion from the real form's events", () => {
  it("walks all six steps, each completed only by the user's own matching action, and never saves for the user", async () => {
    const client = await begin();
    expect(step()).toBe("date");
    await fillDescription("Office rent paid for November 2026");                      // an event for a LATER step does not advance step 1
    expect(step()).toBe("date");
    await doDate();
    expect(step()).toBe("description");
    expect(await screen.findByTestId("guide-live")).toHaveTextContent("Step 2 of 6");
    await waitFor(() => expect(target()).toBe("journal.description"));
    await doDescription();
    expect(step()).toBe("account");
    await waitFor(() => expect(target()).toBe("journal.line-account"));
    await doAccount();
    expect(step()).toBe("amount");
    await waitFor(() => expect(target()).toBe("journal.line-debit"));
    await doAmount();
    expect(step()).toBe("balance");
    await waitFor(() => expect(target()).toBe("journal.difference"));
    await doBalance();
    expect(step()).toBe("save");
    await waitFor(() => expect(target()).toBe("journal.save-draft"));
    expect(client.createJournalEntry).not.toHaveBeenCalled();                          // the guide never presses Save
    await clickSave(true);
    await waitFor(() => expect(client.createJournalEntry).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(screen.getByTestId("guide-live")).toHaveTextContent("All steps were verified"));
    expect(target()).toBeNull();                                                       // finished: nothing highlighted, nothing subscribed
    expect(assistantBus.subscriberCount).toBe(0);
  });

  it("a rejected save never advances: the step stays, the explanation is shown IN ADDITION to the form's own message", async () => {
    const create = vi.fn().mockRejectedValueOnce(apiError(400, "validation_failed", { fields: [{ field: "lines[0].accountId", code: "account_not_postable" }] })).mockResolvedValue(savedEntry(1));
    const client = await begin(journalClient({ createJournalEntry: create }));
    await doDate(); await doDescription(); await doAccount(); await doAmount(); await doBalance();
    await clickSave(true);
    const explain = await screen.findByTestId("guide-explain");
    expect(explain).toHaveAttribute("data-code", "account_not_postable");
    expect(explain).toHaveTextContent("Amounts are recorded only on active, postable accounts");
    expect(explain).toHaveTextContent("How to correct it:");
    expect(await screen.findByTestId("jrn-error")).toHaveTextContent(E("jrn.error.validation_failed"));   // the operational message is untouched
    expect(step()).toBe("save");
    expect(screen.getByTestId("guide-live")).not.toHaveTextContent("All steps were verified");
    await clickSave(true);                                                              // the user corrects and saves again
    await waitFor(() => expect(screen.getByTestId("guide-live")).toHaveTextContent("All steps were verified"));
    expect(client.createJournalEntry).toHaveBeenCalledTimes(2);
  });

  it("an unknown error code gets no explanation (the form's message stands alone) and the step stays", async () => {
    await begin(journalClient({ createJournalEntry: vi.fn().mockRejectedValue(apiError(400, "validation_failed", { fields: [{ field: "lines[0].somethingNew", code: "some_future_code" }] })) }));
    await doDate(); await doDescription(); await doAccount(); await doAmount(); await doBalance();
    await clickSave(true);
    await waitFor(() => expect(screen.getByTestId("jrn-error")).toBeInTheDocument());
    expect(screen.queryByTestId("guide-explain")).toBeNull();
    expect(step()).toBe("save");
  });

  it("a revision conflict ends the procedure with an explanation and the latest version loaded; restart is offered", async () => {
    const update = vi.fn().mockRejectedValue(apiError(412, "precondition_failed"));
    mountApp(journalClient({ updateJournalEntry: update }, { existing: savedEntry(3) }), GUIDED);
    await screen.findByTestId("company-name");
    toEnglish();
    await openExisting();
    await openPanel();
    await start();
    for (let i = 0; i < 5; i++) await userEvent.click(screen.getByTestId("guide-skip"));
    expect(step()).toBe("save");
    await userEvent.click(screen.getByRole("button", { name: E("jrn.save_draft") }));
    await waitFor(() => expect(screen.getByTestId("guide")).toHaveAttribute("data-phase", "ended"));
    expect(screen.getByTestId("guide-live")).toHaveTextContent("This entry was changed elsewhere");
    expect(screen.getByTestId("jrn-conflict")).toBeInTheDocument();
    expect(screen.getByTestId("guide-primary")).toHaveTextContent("Restart");
    await userEvent.click(screen.getByTestId("guide-primary"));
    await waitFor(() => expect(screen.getByTestId("guide")).toHaveAttribute("data-phase", "active"));
    expect(step()).toBe("date");
  });

  it("skipping every step reports completed-with-skips, which differs from verified completion", async () => {
    await begin();
    for (let i = 0; i < 6; i++) await userEvent.click(screen.getByTestId("guide-skip"));
    expect(screen.getByTestId("guide")).toHaveAttribute("data-phase", "completedWithSkips");
    expect(live()).toBe(E("guide.completed_skips"));
    expect(live()).not.toBe(E("guide.completed"));
  });

  it("events of ANOTHER document are inert", async () => {
    await begin();
    const cur = assistantDocuments.current()!;
    for (const doc of [{ companyId: "c1", documentId: "other" }, { companyId: "other", documentId: cur.doc.documentId }]) {
      act(() => assistantBus.publish(() => ({ ...doc, type: "fieldCommitted", target: "journal.date", status: "draft" })));
    }
    expect(step()).toBe("date");
    act(() => assistantBus.publish(() => ({ ...cur.doc, type: "fieldCommitted", target: "journal.date", status: "draft" })));   // the same document: advances (control)
    expect(step()).toBe("description");
  });
});

describe("controls: pause, resume, skip, restart, dismiss, locate", () => {
  it("pause keeps the step and observes nothing; resume continues at the same step", async () => {
    await begin();
    await doDate();
    expect(step()).toBe("description");
    await userEvent.click(screen.getByTestId("guide-primary"));                         // Pause
    expect(screen.getByTestId("guide")).toHaveAttribute("data-phase", "paused");
    expect(live()).toBe(E("guide.paused"));
    expect(assistantBus.subscriberCount).toBe(0);
    expect(target()).toBeNull();
    await doDescription();                                                              // hidden activity completes nothing
    expect(screen.getByTestId("guide-progress")).toHaveTextContent("Step 2 of 6");
    await userEvent.click(screen.getByTestId("guide-primary"));                         // Resume
    expect(step()).toBe("description");
    await waitFor(() => expect(target()).toBe("journal.description"));
    expect(assistantBus.subscriberCount).toBe(1);
  });

  it("restart resets only the guidance cursor and never replays an action; dismiss ends it for this entry", async () => {
    const client = await begin();
    await doDate(); await doDescription();
    expect(step()).toBe("account");
    await userEvent.click(screen.getByTestId("guide-restart"));
    expect(step()).toBe("date");
    expect(client.createJournalEntry).not.toHaveBeenCalled();
    expect((document.getElementById("jrn-date") as HTMLInputElement).value).toBe("2026-03-11");   // the user's input is untouched
    await userEvent.click(screen.getByTestId("guide-dismiss"));
    expect(live()).toBe(E("guide.dismissed"));
    expect(screen.queryByTestId("guide-primary")).toBeNull();                           // no restart after dismissal
    expect(assistantBus.subscriberCount).toBe(0);
    expect(target()).toBeNull();
  });

  it("Escape inside the guide pauses; Locate moves focus to the highlighted control only when pressed", async () => {
    await begin();
    const date = document.getElementById("jrn-date") as HTMLInputElement;
    expect(document.activeElement).not.toBe(date);
    await userEvent.click(screen.getByTestId("guide-locate"));
    expect(document.activeElement).toBe(date);
    expect(date.value).toBe(companyToday(null));                    // focusing never edits; the fixture has no company zone, so the company date is the UTC date (D-278 (3))
    screen.getByTestId("guide-skip").focus();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByTestId("guide")).toHaveAttribute("data-phase", "paused");
  });

  it("closing the entry ends the procedure (the document closed)", async () => {
    await begin();
    await userEvent.click(screen.getByRole("button", { name: E("jrn.back") }));
    expect(await screen.findByTestId("guide-nodoc")).toHaveTextContent("Open an entry or create a new one");
    expect(assistantBus.subscriberCount).toBe(0);
    expect(target()).toBeNull();
  });

  it("hiding the panel pauses the procedure and showing it again offers the same step", async () => {
    await begin();
    await doDate();
    await userEvent.click(screen.getByTestId("view-menu-button"));
    await userEvent.click(await screen.findByTestId("view-menu-learning"));            // close the learning panel
    await waitFor(() => expect(screen.queryByTestId("guide")).toBeNull());
    expect(assistantBus.subscriberCount).toBe(0);                                      // nothing observed while it is hidden
    await doDescription();                                                              // hidden activity completes nothing
    await openPanel();
    expect(await screen.findByTestId("guide")).toHaveAttribute("data-phase", "paused");
    expect(screen.getByTestId("guide-progress")).toHaveTextContent("Step 2 of 6");
    await userEvent.click(screen.getByTestId("guide-primary"));
    expect(step()).toBe("description");
  });
});

describe("the user's work is never disturbed", () => {
  it("unsaved input, selection and focus survive while the guide advances", async () => {
    await begin();
    const desc = document.getElementById("jrn-desc") as HTMLInputElement;
    await userEvent.click(desc);
    await userEvent.type(desc, "Rent for Marc");
    desc.setSelectionRange(5, 8);
    fireEvent.change(document.getElementById("jrn-date") as HTMLInputElement, { target: { value: "2026-03-12" } });   // a step advances while the user is in the description
    await waitFor(() => expect(step()).toBe("description"));
    expect(document.activeElement).toBe(desc);
    expect(desc.value).toBe("Rent for Marc");
    expect([desc.selectionStart, desc.selectionEnd]).toEqual([5, 8]);
    await userEvent.click(screen.getByTestId("guide-primary"));                         // pause (the user's own click)
    await userEvent.click(screen.getByTestId("guide-primary"));                         // resume
    expect(desc.value).toBe("Rent for Marc");
  });

  it("the highlight is a mark only: the highlighted control stays editable and enabled, nothing is dimmed or covered", async () => {
    await begin();
    await waitFor(() => expect(target()).toBe("journal.date"));
    const date = document.getElementById("jrn-date") as HTMLInputElement;
    expect(date).toBeEnabled();
    expect(date.closest("fieldset")).not.toBeDisabled();
    expect(document.querySelectorAll("[data-assist-target]")).toHaveLength(1);
    expect(document.querySelector(".guide-overlay, [data-assist-overlay]")).toBeNull();
  });

  it("is keyboard accessible with named controls, a polite live region and a labelled control group", async () => {
    await begin();
    const group = screen.getByRole("group", { name: E("guide.controls") });
    for (const name of ["Pause", "Skip step", "Locate field", "Restart", "Dismiss guide"]) expect(within(group).getByRole("button", { name })).toBeEnabled();
    expect(screen.getByTestId("guide-live")).toHaveAttribute("aria-live", "polite");
    expect(screen.getByTestId("guide-live")).toHaveAttribute("role", "status");
    // the order of the controls is the reading order, and every one is reachable with Tab
    await userEvent.click(within(group).getByRole("button", { name: "Pause" }));
    await userEvent.tab();
    expect(document.activeElement).toBe(within(group).getByRole("button", { name: "Restart" }) as HTMLElement);
  });
});
