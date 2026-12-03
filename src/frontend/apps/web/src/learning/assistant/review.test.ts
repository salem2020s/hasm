import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createEventBus, type AssistantAdapter, type AssistantEvent } from "./events";
import { reduce, start, type Action, type ProcedureDef, type State } from "./procedure";
import { createSession } from "./session";

/** Review 427-1 regression tests (M2, M3 and the Lows). */
const DOC = { companyId: "c1", documentId: "d1" };
const PROC: ProcedureDef = {
  id: "p", pageId: "x",
  steps: [
    { id: "date", target: "journal.date", accepts: { type: "fieldCommitted", target: "journal.date" } },   // no status list: closed-document handling must not depend on it
    { id: "save", target: "journal.save-draft", accepts: { type: "draftSaveSucceeded" }, requiresRequestId: true },
  ],
};
const ev = (o: Partial<AssistantEvent>): Action => ({ type: "event", event: { ...DOC, type: "fieldCommitted", ...o } });
const begin = () => start(PROC, DOC, { status: "draft", revision: 1, targetPresent: true }) as State;

describe("M2: duplicates are keyed by (kind, request id)", () => {
  it("a rejection or context change with the same request id does not swallow the real save success", () => {
    const atSave = reduce(begin(), ev({ target: "journal.date" }));
    for (const first of [ev({ type: "validationRejected", target: "journal.save-draft", requestId: "R", code: "x" }), ev({ type: "contextChanged", status: "draft", requestId: "R", revision: 2 })]) {
      const s = reduce(atSave, first);
      expect(reduce(s, ev({ type: "draftSaveSucceeded", requestId: "R", revision: 3 })).phase).toBe("completed");
    }
  });
  it("the same kind and request id is still a duplicate", () => {
    const s = reduce(begin(), ev({ target: "journal.date", requestId: "R" }));
    expect(reduce(s, ev({ target: "journal.date", requestId: "R" }))).toBe(s);
  });
  it("events without a revision are not stale-checked and leave the known revision unchanged", () => {
    const s = reduce(begin(), ev({ type: "contextChanged", status: "draft", revision: 7 }));
    const n = reduce(s, ev({ target: "journal.date" }));
    expect(n.cursor).toBe(1);
    expect(n.revision).toBe(7);
  });
});

describe("M3: resume and restart revalidate a closed document", () => {
  const closed = { status: "", targetPresent: false, closed: true } as const;
  it("resume on a closed document ENDS the procedure (steps without a status list too)", () => {
    const s = reduce(reduce(begin(), { type: "pause" }), { type: "resume", snapshot: closed });
    expect(s.phase).toBe("ended");
    expect(s.endReason).toBe("document_closed");
  });
  it("restart on a closed document ENDS instead of becoming active", () => {
    const s = reduce(begin(), { type: "restart", snapshot: closed });
    expect(s.phase).toBe("ended");
    expect(s.endReason).toBe("document_closed");
  });
});

describe("Lows", () => {
  it("dismiss never overwrites a finished outcome", () => {
    const done = reduce(reduce(reduce(begin(), ev({ target: "journal.date" })), ev({ type: "draftSaveSucceeded", requestId: "a" })), { type: "dismiss" });
    expect(done.phase).toBe("completed");
    const skipped = reduce(reduce(reduce(begin(), { type: "skip" }), { type: "skip" }), { type: "dismiss" });
    expect(skipped.phase).toBe("completedWithSkips");
    const ended = reduce(begin(), { type: "end", reason: "scope_changed" });
    expect(reduce(ended, { type: "dismiss" })).toBe(ended);
  });
  it("event copies are deep-frozen and independent of the publisher's object", () => {
    const bus = createEventBus();
    let got: Record<string, unknown> | undefined;
    bus.subscribe(DOC, (e) => { got = e as unknown as Record<string, unknown>; });
    const nested = { deep: { a: 1 } };
    bus.publish(() => ({ ...DOC, type: "fieldCommitted", extra: nested } as unknown as AssistantEvent));
    const copy = got as { extra: { deep: { a: number } } };
    expect(Object.isFrozen(copy.extra.deep)).toBe(true);
    expect(copy.extra).not.toBe(nested);
    nested.deep.a = 2;
    expect(copy.extra.deep.a).toBe(1);
  });
});

describe("session: closed document and bus clear", () => {
  beforeEach(() => { vi.useFakeTimers(); });
  afterEach(() => { vi.useRealTimers(); });
  const make = () => {
    const bus = createEventBus();
    const doc = { open: true };
    const adapter: AssistantAdapter = { doc: DOC, snapshot: () => (doc.open ? { status: "draft", revision: 1, targetPresent: () => true } : undefined), highlight: () => undefined };
    return { bus, doc, session: createSession({ bus, adapter, enabled: () => true }) };
  };
  it("restart after the document closed does not reattach a subscription", () => {
    const { bus, doc, session } = make();
    session.start(PROC);
    doc.open = false;
    session.restart();
    expect(session.state?.endReason).toBe("document_closed");
    expect(bus.subscriberCount).toBe(0);
    expect(session.held).toBe(0);
  });
  it("resume on a closed document ends (does not stay paused)", () => {
    const { doc, session } = make();
    session.start(PROC);
    session.pause();
    doc.open = false;
    session.resume();
    expect(session.state?.phase).toBe("ended");
    expect(vi.getTimerCount()).toBe(0);
  });
  it("a global bus clear tells the session, which ends and releases everything (never left deaf)", () => {
    const { bus, session } = make();
    session.start(PROC);
    bus.clear();
    expect(session.state?.phase).toBe("ended");
    expect(session.held).toBe(0);
    expect(vi.getTimerCount()).toBe(0);
  });
});
