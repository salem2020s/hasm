import { describe, expect, it, vi } from "vitest";
import { createEventBus, type AssistantEvent } from "./events";

const A = { companyId: "c1", documentId: "d1" };
const B = { companyId: "c1", documentId: "d2" };
const ev = (o: Partial<AssistantEvent> = {}): AssistantEvent => ({ ...A, type: "fieldCommitted", target: "journal.date", ...o });

describe("assistant event bus (slice 7a-1)", () => {
  it("never constructs an event when nobody subscribes (disabled assistance)", () => {
    const bus = createEventBus();
    const build = vi.fn(ev);
    bus.publish(build, A);
    bus.publish(build);
    expect(build).not.toHaveBeenCalled();
    expect(bus.active).toBe(false);
  });
  it("skips the factory when only OTHER documents are watched", () => {
    const bus = createEventBus();
    bus.subscribe(B, () => undefined);
    const build = vi.fn(ev);
    bus.publish(build, A);
    expect(build).not.toHaveBeenCalled();
  });
  it("delivers only to the subscriber of the same company and document", () => {
    const bus = createEventBus();
    const a = vi.fn(), b = vi.fn(), other = vi.fn();
    bus.subscribe(A, a); bus.subscribe(B, b); bus.subscribe({ companyId: "c2", documentId: "d1" }, other);
    bus.publish(() => ev());
    expect(a).toHaveBeenCalledTimes(1);
    expect(b).not.toHaveBeenCalled();
    expect(other).not.toHaveBeenCalled();
  });
  it("delivers a frozen copy; a mutation attempt cannot reach the publisher", () => {
    const bus = createEventBus();
    let got: Readonly<AssistantEvent> | undefined;
    bus.subscribe(A, (e) => { got = e; });
    const src = ev();
    bus.publish(() => src);
    expect(Object.isFrozen(got)).toBe(true);
    expect(got).not.toBe(src);
  });
  it("unsubscribe detaches; a throwing subscriber and a throwing factory are isolated", () => {
    const bus = createEventBus();
    const good = vi.fn();
    bus.subscribe(A, () => { throw new Error("x"); });
    const off = bus.subscribe(A, good);
    expect(() => bus.publish(() => ev())).not.toThrow();
    expect(good).toHaveBeenCalledTimes(1);
    expect(() => bus.publish(() => { throw new Error("y"); })).not.toThrow();
    off();
    bus.publish(() => ev());
    expect(good).toHaveBeenCalledTimes(1);
    expect(bus.subscriberCount).toBe(1);
  });
  it("delivers re-entrant publishes after the current event, in publish order", () => {
    const bus = createEventBus();
    const seen: string[] = [];
    bus.subscribe(A, (e) => { seen.push(e.target ?? ""); if (e.target === "one") bus.publish(() => ev({ target: "nested" })); });
    bus.publish(() => ev({ target: "one" }));
    bus.publish(() => ev({ target: "two" }));
    expect(seen).toEqual(["one", "nested", "two"]);
  });
  it("clear drops every subscriber", () => {
    const bus = createEventBus();
    const h = vi.fn();
    bus.subscribe(A, h);
    bus.clear();
    bus.publish(() => ev());
    expect(h).not.toHaveBeenCalled();
    expect(bus.active).toBe(false);
  });
});
