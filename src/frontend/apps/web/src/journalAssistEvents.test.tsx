import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { COMBOS, label } from "./fixtures/learningKit";
import { A, clickSave, fillDate, fillDescription, journalClient, mountApp, openExisting, openNew, openPanel, pickAccount, savedEntry, typeAmount } from "./fixtures/journalKit";
import { assistantBus, assistantDocuments, type AssistantEvent } from "./learning/assistant/events";
import { apiError } from "./test-utils";

/** UI slice 7b: the journal form PUBLISHES typed facts (and nothing else) and its behaviour is byte-identical with every combination of the four learning choices. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; assistantBus.clear(); });

const listen = () => {
  const cur = assistantDocuments.current()!;
  const seen: AssistantEvent[] = [];
  assistantBus.subscribe(cur.doc, (e) => seen.push(e));
  return { cur, seen };
};
const brief = (seen: AssistantEvent[]) => seen.filter((e) => e.type !== "contextChanged").map((e) => `${e.type}:${e.target ?? ""}:${e.code ?? ""}`);

describe("the journal form publishes typed facts after its own validation", () => {
  it("registers the open document with its identity and a read-only projection", async () => {
    mountApp(journalClient());
    await openNew();
    const cur = assistantDocuments.current()!;
    expect(cur.pageId).toBe("accounting.journal");
    expect(cur.doc.companyId).toBe("c1");
    expect(cur.doc.documentId).toMatch(/^draft-\d+$/);                 // an unsaved entry is an instance id, never text
    expect(cur.projection()).toEqual({ status: "draft", revision: undefined, editable: true });
    await userEvent.click(screen.getByRole("button", { name: A("jrn.back") }));
    await waitFor(() => expect(assistantDocuments.current()).toBeUndefined());   // closing the entry unregisters it
  });

  it("a complete draft: date, description, account, amount, balance and the API-confirmed save, each in order", async () => {
    const client = journalClient();
    mountApp(client);
    await openNew();
    const { seen } = listen();
    await fillDate();
    await fillDescription("Office rent paid for November 2026");
    await pickAccount(0, "Rent");
    await typeAmount("debit", 0, "18.750");
    await pickAccount(1, "Cash");
    await typeAmount("credit", 1, "18.750");
    expect(brief(seen)).toEqual([
      "fieldCommitted:journal.date:", "fieldCommitted:journal.description:filled", "fieldCommitted:journal.line-account:",
      "fieldCommitted:journal.difference:unbalanced", "fieldCommitted:journal.line-amount:debit", "fieldCommitted:journal.line-account:",
      "fieldCommitted:journal.difference:balanced", "fieldCommitted:journal.line-amount:credit",
    ]);
    expect(seen.some((e) => e.type === "draftSaveSucceeded")).toBe(false);          // nothing is claimed before the API answers
    await clickSave();
    await waitFor(() => expect(client.createJournalEntry).toHaveBeenCalled());
    await waitFor(() => expect(seen.some((e) => e.type === "draftSaveSucceeded")).toBe(true));
    const saved = seen.find((e) => e.type === "draftSaveSucceeded")!;
    expect(saved).toMatchObject({ companyId: "c1", status: "draft", revision: 1 });
    expect(saved.requestId).toMatch(/^jrn-save-\d+$/);
    // events carry identity, a stable target and a code: never a typed amount, the description text, an account or any personal data
    const wire = JSON.stringify(seen);
    for (const secret of ["18.750", "18750", "Office rent", "Rent", "Cash", "a1", "a2", "5101", "1101", "Amal", "amal"]) expect(wire, secret).not.toContain(secret);
  });

  it("an empty description is a deliberate blank: leaving the optional field publishes code empty", async () => {
    mountApp(journalClient());
    await openNew();
    const { seen } = listen();
    await fillDescription("");
    expect(brief(seen)).toEqual(["fieldCommitted:journal.description:empty"]);
  });

  it("the form's own refusal of an unreadable amount is a rejection with a stable code, and no amount", async () => {
    mountApp(journalClient());
    await openNew();
    const { seen } = listen();
    await typeAmount("debit", 0, "1.2.3");
    expect(brief(seen).filter((s) => s.startsWith("validationRejected"))).toEqual(["validationRejected:journal.line-amount:amount_invalid"]);
    expect(JSON.stringify(seen)).not.toContain("1.2.3");
  });

  it("a rejected save publishes the field code the REAL 400 validation_failed body carries (never a success) and the screen shows its usual message", async () => {
    const client = journalClient({ createJournalEntry: vi.fn().mockRejectedValue(apiError(400, "validation_failed", { fields: [{ field: "lines[0].accountId", code: "account_not_postable" }] })) });
    mountApp(client);
    await openNew();
    await pickAccount(0, "Rent"); await typeAmount("debit", 0, "10");
    await pickAccount(1, "Cash"); await typeAmount("credit", 1, "10");
    const { seen } = listen();
    await clickSave();
    await waitFor(() => expect(seen.some((e) => e.type === "validationRejected")).toBe(true));
    const rej = seen.find((e) => e.type === "validationRejected")!;
    expect(rej).toMatchObject({ target: "journal.save-draft", code: "account_not_postable" });
    expect(seen.some((e) => e.type === "draftSaveSucceeded")).toBe(false);
    expect(await screen.findByTestId("jrn-error")).toHaveTextContent(A("jrn.error.validation_failed"));   // the operational message is untouched
    expect(screen.getByText(/lines\[0\]\.accountId/)).toBeInTheDocument();                  // and so is the form's own field message
  });

  it("a revision conflict (412) on an existing draft publishes revisionConflict with the document's revision", async () => {
    const client = journalClient({ updateJournalEntry: vi.fn().mockRejectedValue(apiError(412, "precondition_failed")) }, { existing: savedEntry(3) });
    mountApp(client);
    await openExisting();
    const { cur, seen } = listen();
    expect(cur.doc.documentId).toBe("j1");
    expect(cur.projection()).toMatchObject({ status: "draft", revision: 3, editable: true });
    await userEvent.type((document.getElementById("jrn-desc") as HTMLElement), "x");
    await clickSave();
    await waitFor(() => expect(seen.some((e) => e.type === "revisionConflict")).toBe(true));
    expect(seen.find((e) => e.type === "revisionConflict")).toMatchObject({ documentId: "j1", revision: 3, requestId: expect.stringMatching(/^jrn-save-/) });
    expect(await screen.findByTestId("jrn-conflict")).toBeInTheDocument();
  });

  it("a successful save of an existing draft carries the NEW revision", async () => {
    const client = journalClient({}, { existing: savedEntry(3) });
    mountApp(client);
    await openExisting();
    const { seen } = listen();
    await userEvent.type((document.getElementById("jrn-desc") as HTMLElement), "x");
    await clickSave();
    await waitFor(() => expect(seen.some((e) => e.type === "draftSaveSucceeded")).toBe(true));
    expect(seen.find((e) => e.type === "draftSaveSucceeded")).toMatchObject({ documentId: "j1", revision: 4, status: "draft" });
  });

  it("a read-only user (no create right) opens the same entry with editable false", async () => {
    mountApp(journalClient({}, { existing: savedEntry(3), can: { create: false, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false } }));
    await openExisting();
    expect(assistantDocuments.current()!.projection().editable).toBe(false);
  });

  it("with nobody listening NOTHING is built: every publish returns before its factory runs", async () => {
    const real = assistantBus.publish.bind(assistantBus);
    let built = 0;
    const spy = vi.spyOn(assistantBus, "publish").mockImplementation((build, scope) => real(() => { built++; return build(); }, scope));
    mountApp(journalClient());
    await openNew();
    await fillDate(); await fillDescription("x"); await pickAccount(0, "Rent"); await typeAmount("debit", 0, "5"); await typeAmount("credit", 1, "5"); await clickSave();
    expect(spy.mock.calls.length).toBeGreaterThan(5);     // the form did publish...
    expect(built).toBe(0);                                // ...but no event was constructed
    expect(assistantBus.subscriberCount).toBe(0);
    spy.mockRestore();
  });
});

/** The same user flow under every combination of the four choices must send the byte-identical payload and show the same validation text; with guided assistance on the guide is STARTED and running. */
describe("identical behaviour with assistance on or off (all 16 combinations)", () => {
  let baseline: { payload: string; problem: string } | undefined;
  it.each(COMBOS.map((c) => [label(c), c] as const))("%s", async (_l, combo) => {
    const client = journalClient();
    mountApp(client, combo);
    await openNew();
    if (combo.guided || combo.mode || combo.fieldHelp) {
      await openPanel();
      if (combo.guided) await userEvent.click(await screen.findByTestId("guide-primary"));
    }
    if (combo.guided) expect(assistantBus.subscriberCount).toBe(1);
    else expect(assistantBus.subscriberCount).toBe(0);
    await fillDate();
    await fillDescription("Rent for March");
    await pickAccount(0, "Rent");
    await typeAmount("debit", 0, "18.750");
    const problem = screen.getByTestId("jrn-problems").textContent ?? "";               // the second line is still incomplete
    expect(screen.getByRole("button", { name: A("jrn.save_draft") })).toBeDisabled();
    await pickAccount(1, "Cash");
    await typeAmount("credit", 1, "18.750");
    await clickSave();
    await waitFor(() => expect(client.createJournalEntry).toHaveBeenCalledTimes(1));
    const payload = JSON.stringify((client.createJournalEntry as ReturnType<typeof vi.fn>).mock.calls[0]);
    // the save is refused client-side with an incomplete form: same text again after a fresh entry with a bad amount
    const now = { payload, problem };
    if (!baseline) baseline = now;
    expect(now.payload).toBe(baseline.payload);                                          // byte-identical request payload
    expect(now.problem).toBe(baseline.problem);                                          // same validation message
    expect(JSON.parse(payload)[0].lines.map((l: { debit: string | null }) => l.debit)).toEqual(["18.750", null]);
    expect(client.createJournalEntry).toHaveBeenCalledTimes(1);
  });
});
