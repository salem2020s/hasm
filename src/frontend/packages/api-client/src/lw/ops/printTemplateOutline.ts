/**
 * C6 WP-C6-3 (docs/evidence/design/CLEARANCE-C6-*.md section 11; docs/api-contracts/print-templates.md "Template body format"): pure helpers of the print template outline editor.
 * Node outline reducers (add, remove, move, indent, outdent), the body serializer (`{v:1,nodes}`), the mapping of a server check issue (`where`) to a node, the standard-template
 * loader and the version header helpers. NO validity decision: whether a template is valid is decided ONLY by the server `check` (tags, attributes, limits, placeholders are not
 * judged here). The reducers keep the TREE structurally sound (every node stays reachable, nothing is lost, no void element or text node receives children); that is an editing
 * affordance, not validation. All functions are pure and immutable. Paths are arrays of child indexes from the root (`[]` is the root list, `[2,0]` the first child of node 2).
 */
export type PrintAttrs = Record<string, string>;
export interface TextNode { readonly t: "text"; readonly text: string }
export interface ElNode { readonly t: "el"; readonly tag: string; readonly attrs?: PrintAttrs; readonly nodes?: readonly OutlineNode[] }
export interface EachNode { readonly t: "each"; readonly over: "lines"; readonly nodes: readonly OutlineNode[] }
export type OutlineNode = TextNode | ElNode | EachNode;
export type NodePath = readonly number[];

/** Void elements of the vocabulary (`PrintTemplateVocabulary.VoidTags`): they never hold children. */
export const VOID_TAGS: ReadonlySet<string> = new Set(["br", "hr"]);

/** May this node hold children in the outline? `each` always; `el` unless void; `text` never. Editing affordance only. */
export function isContainer(n: OutlineNode): boolean {
  return n.t === "each" || (n.t === "el" && !VOID_TAGS.has(n.tag));
}
const kids = (n: OutlineNode): readonly OutlineNode[] => (n.t === "text" ? [] : n.nodes ?? []);
const withKids = (n: OutlineNode, nodes: readonly OutlineNode[]): OutlineNode => {
  if (n.t === "text") return n;
  if (n.t === "each") return { ...n, nodes };
  return { ...n, nodes };
};

export function getNode(root: readonly OutlineNode[], path: NodePath): OutlineNode | undefined {
  let list = root;
  let node: OutlineNode | undefined;
  for (const i of path) {
    node = list[i];
    if (node === undefined) return undefined;
    list = kids(node);
  }
  return node;
}

/** The sibling list at `parentPath` (`[]` = root list) rebuilt by `f`; `undefined` from `f` means "refuse" and the whole tree is returned unchanged. */
function editList(root: readonly OutlineNode[], parentPath: NodePath, f: (list: readonly OutlineNode[]) => readonly OutlineNode[] | undefined): readonly OutlineNode[] {
  if (parentPath.length === 0) return f(root) ?? root;
  const [head, ...rest] = parentPath;
  const node = root[head!];
  if (node === undefined || !isContainer(node)) return root;
  const changed = editList(kids(node), rest, f);
  if (changed === kids(node)) return root;
  return root.map((n, i) => (i === head ? withKids(n, changed) : n));
}

/** Inserts `node` at `index` (end when omitted or too large) into the container at `parentPath`. Refused (tree unchanged) when the parent is missing, is not a container, or `index` is negative. */
export function addNode(root: readonly OutlineNode[], parentPath: NodePath, node: OutlineNode, index?: number): readonly OutlineNode[] {
  if (index !== undefined && (!Number.isInteger(index) || index < 0)) return root;
  return editList(root, parentPath, (list) => { const at = index === undefined ? list.length : Math.min(index, list.length); return [...list.slice(0, at), node, ...list.slice(at)]; });
}

/** Removes the node (and its subtree) at `path`. Unchanged when the path does not exist. */
export function removeNode(root: readonly OutlineNode[], path: NodePath): readonly OutlineNode[] {
  if (path.length === 0 || getNode(root, path) === undefined) return root;
  const idx = path[path.length - 1]!;
  return editList(root, path.slice(0, -1), (list) => list.filter((_, i) => i !== idx));
}

/** Moves the node one place up (`-1`) or down (`+1`) among its siblings; unchanged at an end. */
export function moveNode(root: readonly OutlineNode[], path: NodePath, delta: -1 | 1): readonly OutlineNode[] {
  if (path.length === 0 || getNode(root, path) === undefined) return root;
  const idx = path[path.length - 1]!;
  const to = idx + delta;
  return editList(root, path.slice(0, -1), (list) => {
    if (to < 0 || to >= list.length) return undefined;
    const next = [...list];
    [next[idx], next[to]] = [next[to]!, next[idx]!];
    return next;
  });
}

/** Indent: the node becomes the LAST child of its previous sibling, when that sibling is a container. Unchanged for the first sibling or a non-container neighbour. */
export function indentNode(root: readonly OutlineNode[], path: NodePath): readonly OutlineNode[] {
  if (path.length === 0) return root;
  const idx = path[path.length - 1]!;
  const node = getNode(root, path);
  if (node === undefined || idx === 0) return root;
  const prevPath = [...path.slice(0, -1), idx - 1];
  const prev = getNode(root, prevPath);
  if (prev === undefined || !isContainer(prev)) return root;
  const removed = removeNode(root, path);
  return addNode(removed, prevPath, node);
}

/** Outdent: the node becomes the next sibling of its parent. Unchanged at the top level. */
export function outdentNode(root: readonly OutlineNode[], path: NodePath): readonly OutlineNode[] {
  if (path.length < 2) return root;
  const node = getNode(root, path);
  if (node === undefined) return root;
  const parentPath = path.slice(0, -1);
  const grandPath = parentPath.slice(0, -1);
  const parentIdx = parentPath[parentPath.length - 1]!;
  const removed = removeNode(root, path);
  return addNode(removed, grandPath, node, parentIdx + 1);
}

/** Number of nodes in the tree (the server limit of 5000 nodes is its own decision; this is for the counter). */
export function countNodes(root: readonly OutlineNode[]): number {
  return root.reduce((n, node) => n + 1 + countNodes(kids(node)), 0);
}
/** Greatest nesting depth (a root node is depth 1). */
export function maxDepth(root: readonly OutlineNode[]): number {
  return root.reduce((d, node) => Math.max(d, 1 + maxDepth(kids(node))), 0);
}

// ---- serializer -------------------------------------------------------------------------------------------------------------------------------------------------
export interface TemplateBody { v: 1; nodes: unknown[] }
function ser(n: OutlineNode): Record<string, unknown> {
  if (n.t === "text") return { t: "text", text: n.text };
  if (n.t === "each") return { t: "each", over: n.over, nodes: n.nodes.map(ser) };
  const out: Record<string, unknown> = { t: "el", tag: n.tag };
  if (n.attrs !== undefined && Object.keys(n.attrs).length > 0) out.attrs = { ...n.attrs };
  if (n.nodes !== undefined && n.nodes.length > 0) out.nodes = n.nodes.map(ser);
  return out;
}
/** `{v:1,nodes}`: keys in the documented order, empty `attrs` and empty child lists of `el` omitted, every text and attribute value exactly as typed (placeholders and barcode text included). No validity decision. */
export function serializeBody(root: readonly OutlineNode[]): TemplateBody {
  return { v: 1, nodes: root.map(ser) };
}

// ---- parser (standard template to draft) ---------------------------------------------------------------------------------------------------------------------
const isObj = (v: unknown): v is Record<string, unknown> => typeof v === "object" && v !== null && !Array.isArray(v);
function parseNode(v: unknown): OutlineNode | null {
  if (!isObj(v)) return null;
  if (v.t === "text") return typeof v.text === "string" ? { t: "text", text: v.text } : null;
  const children = (): OutlineNode[] | null => {
    if (v.nodes === undefined) return [];
    if (!Array.isArray(v.nodes)) return null;
    const out: OutlineNode[] = [];
    for (const c of v.nodes) { const p = parseNode(c); if (p === null) return null; out.push(p); }
    return out;
  };
  if (v.t === "each") { const c = children(); return v.over === "lines" && c !== null ? { t: "each", over: "lines", nodes: c } : null; }
  if (v.t === "el") {
    if (typeof v.tag !== "string") return null;
    const c = children();
    if (c === null) return null;
    let attrs: PrintAttrs | undefined;
    if (v.attrs !== undefined) {
      if (!isObj(v.attrs) || Object.values(v.attrs).some((x) => typeof x !== "string")) return null;
      attrs = { ...(v.attrs as PrintAttrs) };
    }
    return { t: "el", tag: v.tag, ...(attrs ? { attrs } : {}), ...(c.length > 0 ? { nodes: c } : {}) };
  }
  return null;
}
/** Structural parse of a served body into the outline (null when the shape is not `{v:1,nodes:[...]}` of known node kinds). Content is not judged. */
export function parseBody(body: unknown): OutlineNode[] | null {
  if (!isObj(body) || body.v !== 1 || !Array.isArray(body.nodes)) return null;
  const out: OutlineNode[] = [];
  for (const n of body.nodes) { const p = parseNode(n); if (p === null) return null; out.push(p); }
  return out;
}
/** The draft a standard template (`GET /standard-templates/{type}/{paper}/{language}`) gives: its parsed body plus where it came from. */
export function draftFromStandard(std: { documentType: string; paper: string; language: string; version: number; body: unknown }): { nodes: OutlineNode[]; source: { documentType: string; paper: string; language: string; version: number } } | null {
  const nodes = parseBody(std.body);
  return nodes === null ? null : { nodes, source: { documentType: std.documentType, paper: std.paper, language: std.language, version: std.version } };
}

// ---- check issues ------------------------------------------------------------------------------------------------------------------------------------------------
export interface IssueLocation { readonly path: NodePath; /** The property named after the node (`tag`, `attrs`, ...), null when the issue is on the node itself. */ readonly property: string | null }
/**
 * Maps the server's `where` (`$`, `$.v`, `$.nodes[2].nodes[0]`, `$.nodes[2].tag`) to a node path. Null for an empty `where` or an issue on the body root (`$`, `$.v`, `$.nodes`), which no
 * node owns. The text is only parsed for its index steps; it is never evaluated.
 */
export function issueLocation(where: string): IssueLocation | null {
  const m = /^\$\.nodes((?:\[\d+\](?:\.nodes(?=\[))?)+)(?:\.([A-Za-z_][A-Za-z0-9_]*(?:\[\d+\])?(?:\.[A-Za-z_][A-Za-z0-9_]*)*))?$/.exec(where);
  if (m === null) return null;
  const path = [...m[1]!.matchAll(/\[(\d+)\]/g)].map((x) => Number(x[1]));
  if (path.some((i) => !Number.isSafeInteger(i))) return null;
  return { path, property: m[2] ?? null };
}

// ---- version header ----------------------------------------------------------------------------------------------------------------------------------------------
/** `v3` for version 3; empty for an invalid number (never invents one). */
export const versionLabel = (version: number): string => (Number.isSafeInteger(version) && version >= 1 ? `v${version}` : "");
/** First `n` (default 8) characters of a lowercase hex SHA-256, or empty when the text is not 64 hex digits. */
export function shortHash(sha256: string, n = 8): string {
  return /^[0-9a-f]{64}$/.test(sha256) && Number.isInteger(n) && n > 0 && n <= 64 ? sha256.slice(0, n) : "";
}
/** The newest version number the screen may offer for "Publish": the served `latestVersion` + 1 (a hint; the server assigns the number). */
export const nextVersion = (latestVersion: number): number => (Number.isSafeInteger(latestVersion) && latestVersion >= 0 ? latestVersion + 1 : 1);
