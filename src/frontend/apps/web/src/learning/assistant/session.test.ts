import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createEventBus, type AssistantAdapter, type AssistantEvent } from "./events";
import type { ProcedureDef } from "./procedure";
import { createSession, type Session } from "./session";

const DOC = { companyId: "c1", documentId: "d1" };
const PROC: ProcedureDef = {
  id: "p", pageId: "accounting.journal",
  steps: [
    { id: "date", target: "journal.date", accepts: { type: "fieldCommitted", target: "journal.date" }, statuses: ["draft"] },
    { id: "save", target: "journal.save-draft", accepts: { type: "draftSaveSucceeded" }, statuses: ["draft"], requiresRequestId: true },
  ],
};

function setup(opts: { enabled?: () => boolean } = {}) {
  const bus = createEventBus();
  const marks: (string | null)[] = [];
  const doc = { open: true, status: "draft", revision: 1, targets: new Set(["journal.date", "journal.save-draft"]) };
  const adapter: AssistantAdapter = {
    doc: DOC,
    snapshot: () => (doc.open ? { status: doc.status, revision: doc.revision, targetPresent: (t) => doc.targets.has(t) } : undefined),
    highlight: (t) => { marks.push(t); },
  };
  const states: unknown[] = [];
  const session = createSession({ bus, adapter, enabled: opts.enabled ?? (() => true), onChange: (s) => states.push(s) });
  const pub = (o: Partial<AssistantEvent>) => bus.publish(() => ({ ...DOC, type: "fieldCommitted", ...o }));
  return { bus, marks, doc, session, pub, states };
}
const tick = () => vi.advanceTimersByTimeAsync(1);

beforeEach(() => { vi.useFakeTimers(); });
afterEach(() => { vi.useRealTimers(); });

describe("assistant session (slice 7a-1)", () => {
  it("subscribes only after start, highlights the first target from a cancellable callback, verifies through the bus", async () => {
    const { bus, session, pub, marks } = setup();
    expect(bus.subscriberCount).toBe(0);
    session.start(PROC);
    expect(bus.subscriberCount).toBe(1);
    expect(marks).toEqual([]);
    await tick();
    expect(marks).toEqual(["journal.date"]);
    pub({ target: "journal.date" });
    expect(session.state?.cursor).toBe(1);
    await tick();
    expect(marks.at(-1)).toBe("journal.save-draft");
    pub({ type: "draftSaveSucceeded", requestId: "r1", revision: 2 });
    expect(session.state?.phase).toBe("completed");
    expect(bus.subscriberCount).toBe(0);
    expect(marks.at(-1)).toBeNull();
    expect(session.held).toBe(0);
  });
  it("disabled assistance: start refuses, nothing is subscribed or constructed", () => {
    const { bus, session } = setup({ enabled: () => false });
    expect(session.start(PROC)).toBeUndefined();
    expect(bus.subscriberCount).toBe(0);
    const build = vi.fn(() => ({ ...DOC, type: "fieldCommitted" as const }));
    bus.publish(build);
    expect(build).not.toHaveBeenCalled();
  });
  it("switching the choice off mid-flight tears everything down on the next event", async () => {
    let on = true;
    const { bus, session, pub, marks } = setup({ enabled: () => on });
    session.start(PROC);
    await tick();
    on = false;
    pub({ target: "journal.date" });
    expect(session.state?.endReason).toBe("assistance_disabled");
    expect(bus.subscriberCount).toBe(0);
    expect(marks.at(-1)).toBeNull();
    expect(session.held).toBe(0);
  });
  it("pause detaches the subscription, cancels the pending highlight and removes it; events while paused are never seen", async () => {
    const { bus, session, pub, marks } = setup();
    session.start(PROC);                    // highlight still pending
    session.pause();
    expect(bus.subscriberCount).toBe(0);
    expect(session.held).toBe(0);
    await tick();
    expect(marks).toEqual([]);              // the pending callback was cancelled
    pub({ target: "journal.date" });
    expect(session.state?.cursor).toBe(0);
    session.resume();
    expect(bus.subscriberCount).toBe(1);
    await tick();
    expect(marks.at(-1)).toBe("journal.date");
    pub({ target: "journal.date" });
    expect(session.state?.cursor).toBe(1);
  });
  it("resume revalidates the live document (status and target)", () => {
    const { session, doc } = setup();
    session.start(PROC);
    session.pause();
    doc.targets.delete("journal.date");
    session.resume();
    expect(session.state?.phase).toBe("paused");
    expect(session.state?.blocked).toBe("target_missing");
    doc.targets.add("journal.date"); doc.status = "posted";
    session.resume();
    expect(session.state?.endReason).toBe("status_not_applicable");
  });
  it("a closed document ends the procedure when an event arrives or on resume", () => {
    const a = setup();
    a.session.start(PROC);
    a.doc.open = false;
    a.pub({ target: "journal.date" });
    expect(a.session.state?.endReason).toBe("document_closed");
    const b = setup();
    b.session.start(PROC);
    b.session.pause();
    b.doc.open = false;
    b.session.resume();
    expect(b.session.state?.phase).toBe("ended");
  });
  it("skip, restart and dismiss; a dismissed document is never started again; restart after dismissal does nothing", async () => {
    const dismissed = new Set<string>();
    const bus = createEventBus();
    const adapter: AssistantAdapter = { doc: DOC, snapshot: () => ({ status: "draft", targetPresent: () => true }), highlight: () => undefined };
    const mk = () => createSession({ bus, adapter, enabled: () => true, dismissed });
    const s1 = mk();
    s1.start(PROC);
    s1.skip();
    expect(s1.state?.cursor).toBe(1);
    s1.restart();
    expect(s1.state?.cursor).toBe(0);
    s1.dismiss();
    expect(s1.state?.phase).toBe("dismissed");
    expect(bus.subscriberCount).toBe(0);
    s1.restart();
    expect(s1.state?.phase).toBe("dismissed");
    expect(mk().start(PROC)).toBeUndefined();
    await tick();
  });
  it("teardown (sign-out, company switch, document close) is idempotent and leaves nothing", async () => {
    const { bus, session, marks } = setup();
    session.start(PROC);
    await tick();
    session.scopeChanged("c1");
    expect(session.state?.phase).toBe("active");
    session.scopeChanged("c2");
    expect(session.state?.endReason).toBe("scope_changed");
    session.teardown("document_closed");
    expect(session.state?.endReason).toBe("scope_changed");
    expect(bus.subscriberCount).toBe(0);
    expect(marks.at(-1)).toBeNull();
    expect(vi.getTimerCount()).toBe(0);
    expect(session.start(PROC)).toBeUndefined();
  });
  it("a throwing highlight (visual layer) never breaks guidance", async () => {
    const bus = createEventBus();
    const adapter: AssistantAdapter = { doc: DOC, snapshot: () => ({ status: "draft", targetPresent: () => true }), highlight: () => { throw new Error("dom"); } };
    const s = createSession({ bus, adapter, enabled: () => true });
    s.start(PROC);
    await tick();
    bus.publish(() => ({ ...DOC, type: "fieldCommitted", target: "journal.date" }));
    expect(s.state?.cursor).toBe(1);
  });
  it("no resources grow after 2000 open/close cycles (subscriptions, timers, highlights)", async () => {
    const bus = createEventBus();
    let marked = 0;
    for (let i = 0; i < 2000; i++) {
      const d = { companyId: "c1", documentId: "doc" + i };
      const adapter: AssistantAdapter = { doc: d, snapshot: () => ({ status: "draft", targetPresent: () => true }), highlight: (t) => { marked += t ? 1 : -1; } };
      const s: Session = createSession({ bus, adapter, enabled: () => true });
      s.start(PROC);
      if (i % 3 === 0) s.pause();
      if (i % 5 === 0) await tick();
      s.teardown("document_closed");
      expect(s.held).toBe(0);
    }
    await tick();
    expect(bus.subscriberCount).toBe(0);
    expect(vi.getTimerCount()).toBe(0);
    expect(marked).toBe(0);
  });
});
