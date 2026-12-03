import { describe, expect, it } from "vitest";
import type { AssistantEvent } from "./events";
import { SEEN_LIMIT, currentStep, reduce, start, targetOf, type Action, type ProcedureDef, type Snapshot, type State } from "./procedure";

const DOC = { companyId: "c1", documentId: "d1" };
const SNAP: Snapshot = { status: "draft", revision: 1, targetPresent: true };
const PROC: ProcedureDef = {
  id: "journal.rent", pageId: "accounting.journal",
  steps: [
    { id: "date", target: "journal.date", accepts: { type: "fieldCommitted", target: "journal.date" }, statuses: ["draft"] },
    { id: "account", target: "journal.lines", accepts: { type: "fieldCommitted", target: "journal.account" }, statuses: ["draft"] },
    { id: "save", target: "journal.save-draft", accepts: { type: "draftSaveSucceeded" }, statuses: ["draft"], requiresRequestId: true },
  ],
};
const ev = (o: Partial<AssistantEvent>): Action => ({ type: "event", event: { ...DOC, type: "fieldCommitted", ...o } });
const date = ev({ target: "journal.date" });
const account = ev({ target: "journal.account" });
const save = (id = "r1", revision = 2): Action => ev({ type: "draftSaveSucceeded", requestId: id, revision, status: "draft" });
const begin = (): State => start(PROC, DOC, SNAP) as State;
const run = (s: State, ...a: Action[]) => a.reduce(reduce, s);

describe("procedure engine: start", () => {
  it("starts active at step 0 with the first target highlighted", () => {
    const s = begin();
    expect(s.phase).toBe("active");
    expect(s.cursor).toBe(0);
    expect(targetOf(s)).toBe("journal.date");
  });
  it("does not start without steps or when the first step does not apply to the status", () => {
    expect(start({ ...PROC, steps: [] }, DOC, SNAP)).toBeUndefined();
    expect(start(PROC, DOC, { ...SNAP, status: "posted" })).toBeUndefined();
  });
});

describe("procedure engine: verified completion", () => {
  it("advances only on the matching event in order and ends 'completed'", () => {
    let s = run(begin(), date);
    expect(s.cursor).toBe(1);
    s = run(s, account, save());
    expect(s.phase).toBe("completed");
    expect(s.outcomes).toEqual(["verified", "verified", "verified"]);
    expect(s.revision).toBe(2);
  });
  it("an unrelated or out-of-order event leaves the index unchanged (same object)", () => {
    const s = begin();
    expect(reduce(s, save())).toBe(s);
    expect(reduce(s, account)).toBe(s);
    expect(reduce(s, ev({ type: "fieldCommitted", target: "journal.description" }))).toBe(s);
    expect(reduce(s, ev({ type: "reportCompleted" }))).toBe(s);
  });
  it("a save without request identity never verifies a save step", () => {
    const s = run(begin(), date, account);
    expect(reduce(s, ev({ type: "draftSaveSucceeded", revision: 2 }))).toBe(s);
  });
  it("the verify predicate gates the step", () => {
    const p: ProcedureDef = { ...PROC, steps: [{ ...(PROC.steps[0] as object), verify: (e: { code?: string }) => e.code === "ok" } as never] };
    const s = start(p, DOC, SNAP) as State;
    expect(reduce(s, ev({ target: "journal.date", code: "no" }))).toBe(s);
    expect(reduce(s, ev({ target: "journal.date", code: "ok" })).phase).toBe("completed");
  });
  it("a success event carrying a status the step does not allow never verifies it", () => {
    const s = run(begin(), date, account);
    expect(reduce(s, ev({ type: "draftSaveSucceeded", requestId: "r", revision: 2, status: "posted" }))).toBe(s);
  });
});

describe("procedure engine: duplicate, stale, wrong-document events are inert", () => {
  it("wrong document or company", () => {
    const s = begin();
    expect(reduce(s, ev({ target: "journal.date", documentId: "d2" }))).toBe(s);
    expect(reduce(s, ev({ target: "journal.date", companyId: "c2" }))).toBe(s);
  });
  it("a duplicate request id is applied once, even when the next step accepts the same kind", () => {
    const p: ProcedureDef = { ...PROC, steps: [PROC.steps[0], PROC.steps[0]].map((x, i) => ({ ...x!, id: "d" + i })) };
    let s = start(p, DOC, SNAP) as State;
    const a = ev({ target: "journal.date", requestId: "same" });
    s = reduce(s, a);
    expect(s.cursor).toBe(1);
    expect(reduce(s, a)).toBe(s);
  });
  it("a stale (older revision) event is ignored; a newer one is accepted and updates the revision", () => {
    const s = begin();
    expect(reduce(s, ev({ target: "journal.date", revision: 0 }))).toBe(s);
    const n = reduce(s, ev({ target: "journal.date", revision: 5 }));
    expect(n.cursor).toBe(1);
    expect(n.revision).toBe(5);
  });
  it("a delayed older event after a newer one cannot advance", () => {
    const s = run(begin(), ev({ target: "journal.date", revision: 5 }));
    expect(reduce(s, ev({ target: "journal.account", revision: 3 }))).toBe(s);
  });
  it("revisionConflict ends the procedure; status change out of the allowed set ends it", () => {
    expect(run(begin(), ev({ type: "revisionConflict" })).endReason).toBe("revision_conflict");
    expect(run(begin(), ev({ type: "contextChanged", status: "posted" })).endReason).toBe("status_not_applicable");
    const same = begin();
    expect(reduce(same, ev({ type: "contextChanged", status: "draft", revision: 1 }))).toBe(same);
  });
  it("a validation rejection keeps the step, records the recovery code, and is cleared by progress", () => {
    let s = run(begin(), ev({ type: "validationRejected", target: "journal.date", code: "date_closed" }));
    expect(s.cursor).toBe(0);
    expect(s.rejection).toEqual({ target: "journal.date", code: "date_closed" });
    s = run(s, date);
    expect(s.rejection).toBeUndefined();
    const t = begin();
    expect(reduce(t, ev({ type: "validationRejected", target: "journal.description", code: "x" }))).toBe(t);
  });
  it("the seen list is bounded", () => {
    let s = begin();
    for (let i = 0; i < SEEN_LIMIT * 3; i++) s = reduce(s, ev({ type: "validationRejected", target: "journal.date", requestId: "q" + i }));
    expect(s.seen.length).toBeLessThanOrEqual(SEEN_LIMIT);
  });
});

describe("procedure engine: pause, resume, skip, restart, dismiss, end", () => {
  it("pause preserves the cursor; every event is inert while paused", () => {
    let s = run(begin(), date, { type: "pause" });
    expect(s.phase).toBe("paused");
    expect(s.cursor).toBe(1);
    expect(targetOf(s)).toBeNull();
    expect(reduce(s, account)).toBe(s);
    expect(reduce(s, save())).toBe(s);
    s = reduce(s, { type: "resume", snapshot: SNAP });
    expect(s.phase).toBe("active");
    expect(s.cursor).toBe(1);
    expect(currentStep(s)?.id).toBe("account");
  });
  it("pause and resume are idempotent", () => {
    const s = begin();
    const p = reduce(s, { type: "pause" });
    expect(reduce(p, { type: "pause" })).toBe(p);
    expect(reduce(s, { type: "resume", snapshot: SNAP })).toBe(s);
  });
  it("resume revalidates the document status: a posted document ends the procedure", () => {
    const s = run(begin(), { type: "pause" }, { type: "resume", snapshot: { ...SNAP, status: "posted" } });
    expect(s.phase).toBe("ended");
    expect(s.endReason).toBe("status_not_applicable");
  });
  it("resume with the target missing stays paused and blocked; a later resume with the target continues", () => {
    let s = run(begin(), { type: "pause" }, { type: "resume", snapshot: { ...SNAP, targetPresent: false } });
    expect(s.phase).toBe("paused");
    expect(s.blocked).toBe("target_missing");
    s = reduce(s, { type: "resume", snapshot: SNAP });
    expect(s.phase).toBe("active");
    expect(s.blocked).toBeUndefined();
  });
  it("resume with an older revision than the known one does not continue", () => {
    const s = run(begin(), ev({ target: "journal.date", revision: 5 }), { type: "pause" });
    expect(reduce(s, { type: "resume", snapshot: { ...SNAP, revision: 4 } })).toBe(s);
  });
  it("skip marks the step skipped; finishing with a skip is 'completedWithSkips' even if the rest is verified", () => {
    let s = run(begin(), { type: "skip" }, account, save());
    expect(s.outcomes).toEqual(["skipped", "verified", "verified"]);
    expect(s.phase).toBe("completedWithSkips");
    s = run(begin(), date, account, { type: "skip" });
    expect(s.phase).toBe("completedWithSkips");
    expect(run(begin(), date, account, save()).phase).toBe("completed");
  });
  it("skip does nothing when not active", () => {
    const p = reduce(begin(), { type: "pause" });
    expect(reduce(p, { type: "skip" })).toBe(p);
  });
  it("restart resets only the cursor, outcomes and seen ids, and revalidates", () => {
    let s = run(begin(), date, { type: "skip" }, save("r9"));
    s = reduce(s, { type: "restart", snapshot: SNAP });
    expect(s.phase).toBe("active");
    expect(s.cursor).toBe(0);
    expect(s.outcomes).toEqual(["pending", "pending", "pending"]);
    expect(s.seen).toEqual([]);
    expect(reduce(s, { type: "restart", snapshot: { ...SNAP, status: "posted" } }).endReason).toBe("status_not_applicable");
  });
  it("restart is possible after a conflict end but never after dismissal", () => {
    const ended = run(begin(), ev({ type: "revisionConflict" }));
    expect(reduce(ended, { type: "restart", snapshot: SNAP }).phase).toBe("active");
    const d = reduce(begin(), { type: "dismiss" });
    expect(d.phase).toBe("dismissed");
    expect(reduce(d, { type: "restart", snapshot: SNAP })).toBe(d);
    expect(reduce(d, { type: "resume", snapshot: SNAP })).toBe(d);
    expect(reduce(d, date)).toBe(d);
    expect(reduce(d, { type: "dismiss" })).toBe(d);
  });
  it("end is idempotent and does not overwrite a finished outcome", () => {
    const done = run(begin(), date, account, save());
    expect(reduce(done, { type: "end", reason: "assistance_disabled" })).toBe(done);
    const e = reduce(begin(), { type: "end", reason: "scope_changed" });
    expect(e.endReason).toBe("scope_changed");
    expect(reduce(e, { type: "end", reason: "document_closed" })).toBe(e);
  });
});

/** Property-style: seeded pseudo-random action sequences; the invariants must hold after every action. */
function rng(seed: number) { let x = seed >>> 0; return () => { x ^= x << 13; x >>>= 0; x ^= x >>> 17; x ^= x << 5; x >>>= 0; return x / 0x100000000; }; }
describe("procedure engine: invariants over random sequences", () => {
  const pool = (n: number): Action[] => [
    date, account, save("a" + n, n), save("dup", 2), ev({ target: "journal.description" }), ev({ target: "journal.date", documentId: "other" }),
    ev({ type: "validationRejected", target: "journal.date", code: "x" }), ev({ type: "contextChanged", status: "draft" }), ev({ target: "journal.date", revision: 0 }),
    { type: "pause" }, { type: "resume", snapshot: SNAP }, { type: "skip" }, { type: "restart", snapshot: SNAP }, { type: "dismiss" },
  ];
  it("holds for 400 sequences of 40 actions", () => {
    for (let seed = 1; seed <= 400; seed++) {
      const r = rng(seed);
      let s = begin();
      for (let i = 0; i < 40; i++) {
        const p = pool(i);
        const a = p[Math.floor(r() * p.length)] as Action;
        const before = s;
        const next = reduce(s, a);
        // Idempotent: applying the same action to the same state again gives an equal state (event duplicates carry a request id already recorded).
        if (a.type === "pause" || a.type === "dismiss" || a.type === "end") expect(reduce(next, a)).toBe(next);   // idempotent
        if (before.phase === "paused" && a.type === "event") expect(next).toBe(before);              // hidden activity never completes a step
        if (before.phase === "dismissed") expect(next).toBe(before);                                  // dismissal is final
        if (a.type === "event" && a.event.documentId !== DOC.documentId) expect(next).toBe(before);   // wrong document
        if (a.type !== "restart") expect(next.cursor).toBeGreaterThanOrEqual(before.cursor);          // monotone between restarts
        for (let k = 0; k < next.cursor; k++) expect(next.outcomes[k]).not.toBe("pending");           // everything before the cursor is decided
        for (let k = next.cursor; k < next.outcomes.length; k++) expect(next.outcomes[k]).toBe("pending");
        if (next.phase === "completed") { expect(next.cursor).toBe(PROC.steps.length); expect(next.outcomes.every((o) => o === "verified")).toBe(true); }
        if (next.phase === "completedWithSkips") expect(next.outcomes.includes("skipped")).toBe(true);
        if (next.phase === "active" || next.phase === "paused") expect(next.cursor).toBeLessThan(PROC.steps.length);
        if (next.phase === "active") expect(targetOf(next)).not.toBeNull(); else expect(targetOf(next)).toBeNull();
        s = next;
      }
    }
  });
});
