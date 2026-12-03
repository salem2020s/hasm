import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createEventBus, type AssistantAdapter } from "./events";
import { ASSIST_TARGET_ATTRIBUTE, createDomHighlighter, focusTarget, targetPresent } from "./highlight";
import { journalProcedure } from "./journalProcedure";
import { createSession } from "./session";

/** Runtime defense in depth for the REAL journal procedure (slice 7b): a complete run against a real DOM never clicks, submits, types into or dispatches an event on a host control, and releases everything. */
const DOC = { companyId: "c1", documentId: "j1" };
beforeEach(() => { vi.useFakeTimers(); });
afterEach(() => { vi.useRealTimers(); document.body.innerHTML = ""; vi.restoreAllMocks(); });

const FORM = `<form><input data-tour="journal.date" value="2026-03-10"/><input data-tour="journal.description" value="x"/>
<table><tr><td data-tour="journal.line-account"><input id="acc" value="1101"/></td><td data-tour="journal.line-debit"><input value="5"/></td></tr></table>
<div data-tour="journal.difference">0</div><button type="submit" data-tour="journal.save-draft">Save</button></form>`;

describe("the journal procedure never interacts with the form", () => {
  it("start, every verified step, pause, resume, restart, locate, dismiss: values, focus and listeners are untouched", async () => {
    document.body.innerHTML = FORM;
    const desc = document.querySelector('[data-tour="journal.description"]') as HTMLInputElement;
    desc.focus();
    const click = vi.spyOn(HTMLElement.prototype, "click");
    const submit = vi.spyOn(HTMLFormElement.prototype, "submit").mockImplementation(() => undefined);
    const requestSubmit = vi.spyOn(HTMLFormElement.prototype, "requestSubmit").mockImplementation(() => undefined);
    const dispatch = vi.spyOn(EventTarget.prototype, "dispatchEvent");
    const seen: string[] = [];
    for (const t of ["click", "submit", "input", "change", "keydown", "mousedown"]) document.addEventListener(t, (e) => seen.push(e.type), true);

    const bus = createEventBus();
    const adapter: AssistantAdapter = { doc: DOC, snapshot: () => ({ status: "draft", revision: 3, targetPresent: (id) => targetPresent(id) }), highlight: createDomHighlighter() };
    const session = createSession({ bus, adapter, enabled: () => true });
    session.start(journalProcedure);
    await vi.advanceTimersByTimeAsync(1);
    expect(document.querySelector(`[${ASSIST_TARGET_ATTRIBUTE}]`)?.getAttribute("data-tour")).toBe("journal.date");
    const pub = (o: Parameters<typeof bus.publish>[0]) => bus.publish(o);
    const e = (type: "fieldCommitted" | "draftSaveSucceeded", target?: string, code?: string, extra: object = {}) => () => ({ ...DOC, type, status: "draft", revision: 3, target, code, ...extra });
    pub(e("fieldCommitted", "journal.date"));
    session.pause(); session.resume();
    pub(e("fieldCommitted", "journal.description", "filled"));
    pub(e("fieldCommitted", "journal.line-account"));
    pub(e("fieldCommitted", "journal.line-amount", "debit"));
    await vi.advanceTimersByTimeAsync(1);
    expect(focusTarget("journal.line-debit")).toBe(true);                        // an explicit Locate moves focus, nothing else
    expect(document.activeElement).toBe(document.querySelector('[data-tour="journal.line-debit"] input'));
    desc.focus();
    pub(e("fieldCommitted", "journal.difference", "balanced"));
    session.restart();
    pub(e("fieldCommitted", "journal.date"));
    session.dismiss();
    session.teardown("document_closed");

    expect(click).not.toHaveBeenCalled();
    expect(submit).not.toHaveBeenCalled();
    expect(requestSubmit).not.toHaveBeenCalled();
    expect(dispatch).not.toHaveBeenCalled();
    expect(seen).toEqual([]);
    expect((document.querySelector('[data-tour="journal.date"]') as HTMLInputElement).value).toBe("2026-03-10");
    expect(desc.value).toBe("x");
    expect(document.activeElement).toBe(desc);
    expect(document.querySelectorAll(`[${ASSIST_TARGET_ATTRIBUTE}]`)).toHaveLength(0);
    expect(session.held).toBe(0);
    expect(bus.subscriberCount).toBe(0);
  });

  it("Locate respects modal ownership: with a modal dialog open it never moves focus out of it", () => {
    document.body.innerHTML = FORM + '<div role="dialog" aria-modal="true"><input id="inside"/></div>';
    const inside = document.getElementById("inside") as HTMLInputElement;
    inside.focus();
    expect(focusTarget("journal.date")).toBe(true);
    expect(document.activeElement).toBe(inside);
  });
});
