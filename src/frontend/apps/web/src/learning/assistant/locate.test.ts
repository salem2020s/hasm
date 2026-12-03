import { readFileSync } from "node:fs";
import { join } from "node:path";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { LocateSupport } from "./events";
import { locateTarget } from "./highlight";
import { CROSS_TAB_TARGETS } from "../tours/targets";

/** R4-4: the pure order of an explicit Locate (permission, availability, modal ownership, reveal, focus) and the guarantee that it only reveals and focuses. */
afterEach(() => { document.body.innerHTML = ""; vi.restoreAllMocks(); });

function mount() {
  document.body.innerHTML = `<div id="p1" role="tabpanel"><input id="a" data-tour="x.first"/></div><div id="p2" role="tabpanel" hidden inert><section id="more" hidden><input id="deep" data-tour="x.deep"/></section><input id="b" data-tour="x.bank"/></div>`;
  const show = (id: string) => { const p = document.getElementById(id)!; p.removeAttribute("hidden"); p.removeAttribute("inert"); };
  const calls: string[] = [];
  const locate: LocateSupport = {
    routes: {
      "x.bank": { tab: "two" },
      "x.deep": { tab: "two", disclosure: ["more"] },
      "x.denied": { tab: "two", permitted: () => false },
      "x.absent": { tab: "two", available: () => false },
    },
    reveal(tab, disclosure) { calls.push(`${tab}|${disclosure.join(">")}`); if (tab === "two") show("p2"); for (const d of disclosure) document.getElementById(d)!.removeAttribute("hidden"); },
  };
  return { locate, calls };
}

describe("locateTarget", () => {
  it("reveals the owning tab, then focuses the control", () => {
    const { locate, calls } = mount();
    expect(locateTarget("x.bank", { locate })).toBe("located");
    expect(calls).toEqual(["two|"]);
    expect(document.activeElement).toBe(document.getElementById("b"));
  });
  it("opens the disclosure path with the tab before focusing", () => {
    const { locate, calls } = mount();
    expect(locateTarget("x.deep", { locate })).toBe("located");
    expect(calls).toEqual(["two|more"]);
    expect(document.activeElement).toBe(document.getElementById("deep"));
  });
  it("an unauthorized or unavailable target reveals nothing and focuses nothing", () => {
    const { locate, calls } = mount();
    document.body.insertAdjacentHTML("beforeend", `<input data-tour="x.denied"/><input data-tour="x.absent"/>`);
    (document.getElementById("a") as HTMLElement).focus();
    expect(locateTarget("x.denied", { locate })).toBe("unauthorized");
    expect(locateTarget("x.absent", { locate })).toBe("unavailable");
    expect(calls).toEqual([]);
    expect(document.activeElement).toBe(document.getElementById("a"));
  });
  it("a missing element is unavailable, and so is a hidden one when the editor declares no route", () => {
    const { locate } = mount();
    expect(locateTarget("x.nothing", { locate })).toBe("unavailable");
    expect(locateTarget("x.bank", undefined)).toBe("unavailable");        // inside a hidden, inert panel and nobody can reveal it
    expect(document.activeElement).toBe(document.body);
  });
  it("without a route a visible target is focused as before", () => {
    const { locate } = mount();
    expect(locateTarget("x.first", { locate })).toBe("located");
    expect(document.activeElement).toBe(document.getElementById("a"));
  });
  it("modal ownership: with a dialog open the tab is not switched and focus does not leave the dialog", () => {
    const { locate, calls } = mount();
    document.body.insertAdjacentHTML("beforeend", `<div aria-modal="true"><button id="ok">ok</button></div>`);
    document.getElementById("ok")!.focus();
    expect(locateTarget("x.bank", { locate })).toBe("located");
    expect(calls).toEqual([]);
    expect(document.activeElement).toBe(document.getElementById("ok"));
  });
  it("only reveals and focuses: no click, submit, input event or value change", () => {
    const { locate } = mount();
    const click = vi.spyOn(HTMLElement.prototype, "click");
    const dispatch = vi.spyOn(EventTarget.prototype, "dispatchEvent");
    (document.getElementById("b") as HTMLInputElement).value = "typed";
    locateTarget("x.bank", { locate });
    expect(click).not.toHaveBeenCalled();
    expect(dispatch).not.toHaveBeenCalled();
    expect((document.getElementById("b") as HTMLInputElement).value).toBe("typed");
  });
  it("a throwing reveal is isolated: the target stays unavailable and nothing breaks", () => {
    const { locate } = mount();
    const bad: LocateSupport = { routes: locate.routes, reveal() { throw new Error("boom"); } };
    expect(locateTarget("x.bank", { locate: bad })).toBe("unavailable");
  });
});

describe("cross-tab anchors", () => {
  it("the cash accounts screen carries every cross-tab anchor", () => {
    const src = readFileSync(join(process.cwd(), "src/pages/CashAccounts.tsx"), "utf8");
    for (const id of CROSS_TAB_TARGETS) { expect(src).toContain(`tour: "${id}"`); expect(src).toMatch(new RegExp(`"${id}": \\{ tab: "bank"`)); }
  });
});
