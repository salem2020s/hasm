import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createEventBus, type AssistantAdapter } from "./events";
import { ASSIST_TARGET_ATTRIBUTE, createDomHighlighter, targetPresent } from "./highlight";
import { reduce, start, type ProcedureDef } from "./procedure";
import { createSession } from "./session";

/** Runtime defense in depth (review 427-2): running a full procedure against a real DOM never clicks, submits, types into or dispatches an event on a host control. */
const DOC = { companyId: "c1", documentId: "d1" };
const PROC: ProcedureDef = {
  id: "p", pageId: "x",
  steps: [
    { id: "date", target: "journal.date", accepts: { type: "fieldCommitted", target: "journal.date" } },
    { id: "save", target: "journal.save-draft", accepts: { type: "draftSaveSucceeded" }, requiresRequestId: true },
  ],
};

beforeEach(() => { vi.useFakeTimers(); });
afterEach(() => { vi.useRealTimers(); document.body.innerHTML = ""; vi.restoreAllMocks(); });

describe("guidance never interacts with host controls", () => {
  it("a full procedure (start, verify, pause, resume, skip, restart, dismiss) leaves the form untouched", async () => {
    document.body.innerHTML = '<form data-testid="f"><input data-tour="journal.date" value="2026-01-01"/><button type="submit" data-tour="journal.save-draft">Save</button></form>';
    const input = document.querySelector("input") as HTMLInputElement;
    const button = document.querySelector("button") as HTMLButtonElement;
    input.focus();
    const click = vi.spyOn(HTMLElement.prototype, "click");
    const submit = vi.spyOn(HTMLFormElement.prototype, "submit").mockImplementation(() => undefined);
    const requestSubmit = vi.spyOn(HTMLFormElement.prototype, "requestSubmit").mockImplementation(() => undefined);
    const dispatch = vi.spyOn(EventTarget.prototype, "dispatchEvent");
    const seen: string[] = [];
    for (const t of ["click", "submit", "input", "change", "keydown", "keyup", "mousedown", "pointerdown", "focusin"]) document.addEventListener(t, (e) => seen.push(e.type), true);

    const bus = createEventBus();
    const highlight = createDomHighlighter();
    const adapter: AssistantAdapter = { doc: DOC, snapshot: () => ({ status: "draft", revision: 1, targetPresent: (id) => targetPresent(id) }), highlight };
    const session = createSession({ bus, adapter, enabled: () => true });
    session.start(PROC);
    await vi.advanceTimersByTimeAsync(1);
    expect(input.hasAttribute(ASSIST_TARGET_ATTRIBUTE)).toBe(true);        // marked, nothing more
    bus.publish(() => ({ ...DOC, type: "fieldCommitted", target: "journal.date" }));
    await vi.advanceTimersByTimeAsync(1);
    expect(button.hasAttribute(ASSIST_TARGET_ATTRIBUTE)).toBe(true);
    session.pause(); session.resume(); session.skip(); session.restart();
    await vi.advanceTimersByTimeAsync(1);
    bus.publish(() => ({ ...DOC, type: "fieldCommitted", target: "journal.date" }));
    bus.publish(() => ({ ...DOC, type: "draftSaveSucceeded", requestId: "r", revision: 2 }));
    expect(session.state?.phase).toBe("completed");
    session.restart(); session.dismiss(); session.teardown("document_closed");

    expect(click).not.toHaveBeenCalled();
    expect(submit).not.toHaveBeenCalled();
    expect(requestSubmit).not.toHaveBeenCalled();
    expect(dispatch).not.toHaveBeenCalled();
    expect(seen).toEqual([]);
    expect(input.value).toBe("2026-01-01");
    expect(document.activeElement).toBe(input);
    expect(document.querySelectorAll(`[${ASSIST_TARGET_ATTRIBUTE}]`)).toHaveLength(0);   // every mark removed
  });
  it("the highlighter ignores ids that are not registered-shape (no selector injection)", () => {
    document.body.innerHTML = '<div data-tour="a.b"></div>';
    const h = createDomHighlighter();
    h('a.b"], body, [x="');
    expect(document.querySelectorAll(`[${ASSIST_TARGET_ATTRIBUTE}]`)).toHaveLength(0);
    h("a.b");
    expect(document.querySelectorAll(`[${ASSIST_TARGET_ATTRIBUTE}]`)).toHaveLength(1);
    h(null);
    expect(document.querySelectorAll(`[${ASSIST_TARGET_ATTRIBUTE}]`)).toHaveLength(0);
  });
});

describe("restart revalidates the target (code and doc agree)", () => {
  const s0 = start(PROC, DOC, { status: "draft", revision: 1, targetPresent: true })!;
  it("a restart with the first target missing ENDS the procedure (target_missing), never active", () => {
    const n = reduce(s0, { type: "restart", snapshot: { status: "draft", revision: 1, targetPresent: false } });
    expect(n.phase).toBe("ended");
    expect(n.endReason).toBe("target_missing");
  });
  it("start refuses when the first target is absent", () => {
    expect(start(PROC, DOC, { status: "draft", targetPresent: false })).toBeUndefined();
  });
  it("the session ends and holds nothing when restarted without the target", () => {
    const bus = createEventBus();
    let present = true;
    const adapter: AssistantAdapter = { doc: DOC, snapshot: () => ({ status: "draft", revision: 1, targetPresent: () => present }), highlight: () => undefined };
    const s = createSession({ bus, adapter, enabled: () => true });
    s.start(PROC);
    present = false;
    s.restart();
    expect(s.state?.endReason).toBe("target_missing");
    expect(bus.subscriberCount).toBe(0);
    expect(s.held).toBe(0);
  });
});
