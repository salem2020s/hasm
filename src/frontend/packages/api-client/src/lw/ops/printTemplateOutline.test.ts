import { describe, expect, it } from "vitest";
import { addNode, countNodes, draftFromStandard, getNode, indentNode, isContainer, issueLocation, maxDepth, moveNode, nextVersion, outdentNode, parseBody, removeNode, serializeBody, shortHash, versionLabel, type OutlineNode } from "./printTemplateOutline";

const T = (text: string): OutlineNode => ({ t: "text", text });
const El = (tag: string, ...nodes: OutlineNode[]): OutlineNode => ({ t: "el", tag, ...(nodes.length ? { nodes } : {}) });
const tags = (l: readonly OutlineNode[]): string[] => l.map((n) => (n.t === "text" ? `"${n.text}"` : n.t === "each" ? `each(${tags(n.nodes).join(",")})` : `${n.tag}(${tags(n.nodes ?? []).join(",")})`));

describe("outline reducers", () => {
  const tree: readonly OutlineNode[] = [El("h1", T("a")), El("div", T("b"), El("p", T("c"))), El("br"), { t: "each", over: "lines", nodes: [El("p", T("d"))] }];
  it("addNode inserts at an index or at the end, into root or a container, and refuses text and void parents", () => {
    expect(tags(addNode(tree, [], T("x"), 1))).toEqual(['h1("a")', 'x', ...tags(tree).slice(1)].map((s) => (s === "x" ? '"x"' : s)));
    expect(tags(addNode(tree, [1], T("x")))[1]).toBe('div("b",p("c"),"x")');
    expect(tags(addNode(tree, [3], T("x")))[3]).toBe('each(p("d"),"x")');
    expect(addNode(tree, [2], T("x"))).toBe(tree);          // void
    expect(addNode(tree, [0, 0], T("x"))).toBe(tree);       // text parent
    expect(addNode(tree, [9], T("x"))).toBe(tree);          // missing
    expect(addNode(tree, [], T("x"), -1)).toBe(tree);
    expect(tags(addNode(tree, [], T("x"), 99)).at(-1)).toBe('"x"');
  });
  it("removeNode removes the subtree and ignores a missing or empty path", () => {
    expect(tags(removeNode(tree, [1]))).toEqual(['h1("a")', "br()", 'each(p("d"))']);
    expect(tags(removeNode(tree, [1, 1]))[1]).toBe('div("b")');
    expect(removeNode(tree, [7])).toBe(tree);
    expect(removeNode(tree, [])).toBe(tree);
  });
  it("moveNode swaps with a neighbour and is a no-op at the ends", () => {
    expect(tags(moveNode(tree, [0], 1))[1]).toBe('h1("a")');
    expect(tags(moveNode(tree, [1], -1))[0]).toBe('div("b",p("c"))');
    expect(moveNode(tree, [0], -1)).toBe(tree);
    expect(moveNode(tree, [3], 1)).toBe(tree);
    expect(tags(moveNode(tree, [1, 0], 1))[1]).toBe('div(p("c"),"b")');
  });
  it("indentNode makes the node the last child of the previous container sibling, never of text, void or the first node", () => {
    expect(tags(indentNode(tree, [2]))).toEqual(['h1("a")', 'div("b",p("c"),br())', 'each(p("d"))']);   // br follows div: it becomes div's last child
    expect(indentNode([El("br"), T("b")], [1])).toEqual([El("br"), T("b")]);
    expect(indentNode(tree, [0])).toBe(tree);
    expect(indentNode([T("a"), T("b")], [1])).toEqual([T("a"), T("b")]);
  });
  it("outdentNode makes the node the next sibling of its parent and is a no-op at the top level", () => {
    const r = outdentNode(tree, [1, 1]);
    expect(tags(r)).toEqual(['h1("a")', 'div("b")', 'p("c")', "br()", 'each(p("d"))']);
    expect(outdentNode(tree, [1])).toBe(tree);
    expect(tags(outdentNode(tree, [3, 0]))).toEqual(['h1("a")', 'div("b",p("c"))', "br()", "each()", 'p("d")']);
  });
  it("indent then outdent restores the tree; no node is ever lost or duplicated", () => {
    const base: readonly OutlineNode[] = [El("div", T("1")), El("p", T("2")), El("span", T("3"))];
    const there = indentNode(base, [1]);
    expect(countNodes(there)).toBe(countNodes(base));
    expect(tags(outdentNode(there, [0, 1]))).toEqual(tags(base));
    for (const op of [(t: readonly OutlineNode[]) => moveNode(t, [1], 1), (t: readonly OutlineNode[]) => indentNode(t, [2]), (t: readonly OutlineNode[]) => outdentNode(t, [0, 0])]) expect(countNodes(op(base))).toBe(countNodes(base));
  });
  it("never mutates its input", () => {
    const snap = JSON.stringify(tree);
    addNode(tree, [1], T("x")); removeNode(tree, [1]); moveNode(tree, [0], 1); indentNode(tree, [2]); outdentNode(tree, [1, 0]);
    expect(JSON.stringify(tree)).toBe(snap);
  });
  it("isContainer, getNode, countNodes, maxDepth", () => {
    expect(isContainer(El("div"))).toBe(true);
    expect(isContainer(El("br"))).toBe(false);
    expect(isContainer(El("hr"))).toBe(false);
    expect(isContainer(T("x"))).toBe(false);
    expect(isContainer({ t: "each", over: "lines", nodes: [] })).toBe(true);
    expect(getNode(tree, [1, 1, 0])).toEqual(T("c"));
    expect(getNode(tree, [1, 5])).toBeUndefined();
    expect(countNodes(tree)).toBe(10);
    expect(maxDepth(tree)).toBe(3);
    expect(maxDepth([])).toBe(0);
  });
});

describe("serializeBody and parseBody", () => {
  it("serializes {v:1,nodes} in the documented key order and drops empty attrs and empty child lists, keeping every value as typed", () => {
    const body = serializeBody([
      { t: "el", tag: "table", nodes: [{ t: "el", tag: "tr", attrs: { class: "num" }, nodes: [{ t: "text", text: "{{doc.total}}" }] }] },
      { t: "el", tag: "div", attrs: {}, nodes: [] },
      { t: "each", over: "lines", nodes: [{ t: "text", text: "barcode_code128.{{item.code}}" }] },
    ]);
    expect(JSON.stringify(body)).toBe('{"v":1,"nodes":[{"t":"el","tag":"table","nodes":[{"t":"el","tag":"tr","attrs":{"class":"num"},"nodes":[{"t":"text","text":"{{doc.total}}"}]}]},{"t":"el","tag":"div"},{"t":"each","over":"lines","nodes":[{"t":"text","text":"barcode_code128.{{item.code}}"}]}]}');
  });
  it("makes no validity decision: an unknown tag, a deep tree and odd attributes serialize as given", () => {
    expect(JSON.stringify(serializeBody([{ t: "el", tag: "script", attrs: { onclick: "x" } }]))).toBe('{"v":1,"nodes":[{"t":"el","tag":"script","attrs":{"onclick":"x"}}]}');
  });
  it("round-trips parse(serialize(x))", () => {
    const tree: OutlineNode[] = [El("h1", T("a {{doc.number}}")), { t: "each", over: "lines", nodes: [El("p", T("{{item.name}}"))] }];
    expect(parseBody(serializeBody(tree))).toEqual(tree);
  });
  it("parseBody refuses a wrong version, a non-array, an unknown node kind and a bad attrs value", () => {
    for (const bad of [null, 5, [], { v: 2, nodes: [] }, { v: 1 }, { v: 1, nodes: [{ t: "img" }] }, { v: 1, nodes: [{ t: "el", tag: 3 }] }, { v: 1, nodes: [{ t: "el", tag: "p", attrs: { a: 1 } }] }, { v: 1, nodes: [{ t: "each", over: "items", nodes: [] }] }, { v: 1, nodes: [{ t: "text" }] }]) expect(parseBody(bad), JSON.stringify(bad)).toBeNull();
  });
  it("draftFromStandard keeps the source and returns null for an unparseable body", () => {
    const std = { documentType: "journal_entry", paper: "a4", language: "ar", version: 2, body: { v: 1, nodes: [{ t: "text", text: "x" }] } };
    expect(draftFromStandard(std)).toEqual({ nodes: [T("x")], source: { documentType: "journal_entry", paper: "a4", language: "ar", version: 2 } });
    expect(draftFromStandard({ ...std, body: "nope" })).toBeNull();
  });
});

describe("issueLocation", () => {
  it("maps a server where to a node path and property", () => {
    expect(issueLocation("$.nodes[2]")).toEqual({ path: [2], property: null });
    expect(issueLocation("$.nodes[2].nodes[0]")).toEqual({ path: [2, 0], property: null });
    expect(issueLocation("$.nodes[1].nodes[3].tag")).toEqual({ path: [1, 3], property: "tag" });
    expect(issueLocation("$.nodes[0].attrs.class")).toEqual({ path: [0], property: "attrs.class" });
    expect(issueLocation("$.nodes[0].nodes")).toEqual({ path: [0], property: "nodes" });
  });
  it("returns null for issues no node owns and for anything unparseable (never evaluated)", () => {
    for (const w of ["", "$", "$.v", "$.nodes", "nodes[0]", "$.nodes[x]", "$.nodes[0]; drop", "$.nodes[-1]", "$..nodes[0]"]) expect(issueLocation(w), w).toBeNull();
  });
});

describe("version header helpers", () => {
  it("labels versions and shortens a sha256 only when it is one", () => {
    expect(versionLabel(3)).toBe("v3");
    expect(versionLabel(0)).toBe("");
    expect(versionLabel(1.5)).toBe("");
    const sha = "a".repeat(64);
    expect(shortHash(sha)).toBe("aaaaaaaa");
    expect(shortHash(sha, 12)).toBe("a".repeat(12));
    expect(shortHash("xyz")).toBe("");
    expect(shortHash(sha.toUpperCase())).toBe("");
    expect(nextVersion(0)).toBe(1);
    expect(nextVersion(4)).toBe(5);
    expect(nextVersion(-1)).toBe(1);
  });
});
