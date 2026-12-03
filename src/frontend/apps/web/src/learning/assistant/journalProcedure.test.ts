import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { catalog } from "../../messages";
import { failureBody, problemCode } from "../../journalAssist";
import { apiError } from "../../test-utils";
import { ASSISTANCE, FEATURES, GLOSSARY, resolveTerms } from "../index";
import { FIELD_HELP, FIELD_HELP_VERSION } from "../fieldHelp";
import { FIELD_HELP_PAGE_IDS } from "../registry";
import { ASSIST_TARGETS, TOUR_TARGETS } from "../tours/targets";
import type { AssistantEvent } from "./events";
import { END_TEXT, JOURNAL_EXPLANATIONS, JOURNAL_GUIDE, JOURNAL_GUIDE_VERSION } from "./guideContent";
import { JOURNAL_PROCEDURE_ID, journalProcedure } from "./journalProcedure";
import { reduce, start, type Action, type State } from "./procedure";
import { PROCEDURES } from "./procedures";

/** UI slice 7b: the journal procedure as DATA for the 7a-1 engine, its bilingual content and its content-status metadata. */
const DOC = { companyId: "c1", documentId: "j1" };
const ev = (o: Partial<AssistantEvent>): Action => ({ type: "event", event: { ...DOC, type: "fieldCommitted", status: "draft", revision: 1, ...o } });
const begin = () => start(journalProcedure, DOC, { status: "draft", revision: 1, targetPresent: true }) as State;
const SRC = join(process.cwd(), "src");
const read = (f: string) => readFileSync(join(SRC, f), "utf8");

const happy: Action[] = [
  ev({ target: "journal.date" }),
  ev({ target: "journal.description", code: "empty" }),
  ev({ target: "journal.line-account" }),
  ev({ target: "journal.line-amount", code: "credit" }),
  ev({ target: "journal.difference", code: "balanced" }),
  ev({ type: "draftSaveSucceeded", requestId: "r1", revision: 2 }),
];

describe("the journal procedure data", () => {
  it("is registered once, for the journal page, with six draft-only steps whose targets are registered anchors", () => {
    expect(PROCEDURES.map((p) => p.id)).toEqual([JOURNAL_PROCEDURE_ID]);
    expect(journalProcedure.pageId).toBe("accounting.journal");
    expect(journalProcedure.steps.map((s) => s.id)).toEqual(["date", "description", "account", "amount", "balance", "save"]);
    const known = new Set<string>([...TOUR_TARGETS, ...ASSIST_TARGETS]);
    for (const s of journalProcedure.steps) { expect(known.has(s.target), s.id).toBe(true); expect(s.statuses, s.id).toEqual(["draft"]); }
    expect(new Set(journalProcedure.steps.map((s) => s.id)).size).toBe(6);
  });
  it("has bilingual text for every step, no more and no fewer", () => {
    expect(Object.keys(JOURNAL_GUIDE.steps).sort()).toEqual(journalProcedure.steps.map((s) => s.id).sort());
    for (const s of Object.values(JOURNAL_GUIDE.steps)) for (const part of [s.title, s.body]) { expect(part.ar.trim().length).toBeGreaterThan(0); expect(part.en.trim().length).toBeGreaterThan(0); }
  });
});

describe("verified completion (the real procedure through the reducer)", () => {
  it("completes only after every matching event, in order, and ends as completed", () => {
    let s = begin();
    happy.forEach((a, i) => { s = reduce(s, a); expect(s.cursor, `after ${i}`).toBe(i + 1); });
    expect(s.phase).toBe("completed");
    expect(s.outcomes.every((o) => o === "verified")).toBe(true);
  });
  it("an event for a later step, a wrong code, or an unrelated kind never advances", () => {
    const s = begin();
    for (const a of [happy[2]!, happy[5]!, ev({ target: "journal.difference", code: "balanced" }), ev({ type: "recordOpened" }), ev({ target: "journal.description" })]) expect(reduce(s, a)).toBe(s);
    const atAmount = [0, 1, 2].reduce((acc, i) => reduce(acc, happy[i]!), s);
    expect(reduce(atAmount, ev({ target: "journal.line-amount", code: "other" }))).toBe(atAmount);       // only a debit or credit commit counts
    const atBalance = reduce(atAmount, happy[3]!);
    expect(reduce(atBalance, ev({ target: "journal.difference", code: "unbalanced" }))).toBe(atBalance);  // only a balanced verdict counts
  });
  it("a rejected save keeps the step, keeps the code for the explanation, and a save without request identity cannot complete it", () => {
    const atSave = happy.slice(0, 5).reduce((acc, a) => reduce(acc, a), begin());
    const rejected = reduce(atSave, ev({ type: "validationRejected", target: "journal.save-draft", code: "account_not_postable", requestId: "r1" }));
    expect(rejected.cursor).toBe(5);
    expect(rejected.rejection).toEqual({ target: "journal.save-draft", code: "account_not_postable" });
    expect(reduce(rejected, ev({ type: "draftSaveSucceeded" })).cursor).toBe(5);                     // no requestId
    expect(reduce(rejected, ev({ type: "draftSaveSucceeded", requestId: "r1", revision: 2 })).phase).toBe("completed");   // the same id on another kind is not a duplicate
  });
  it("a duplicate or stale save is ignored; a revision conflict ends the procedure", () => {
    const atSave = happy.slice(0, 5).reduce((acc, a) => reduce(acc, a), begin());
    expect(reduce(atSave, ev({ type: "draftSaveSucceeded", requestId: "r1", revision: 0 }))).toBe(atSave);   // stale (older than the known revision 1)
    const conflict = reduce(atSave, ev({ type: "revisionConflict", requestId: "r2" }));
    expect(conflict.phase).toBe("ended");
    expect(conflict.endReason).toBe("revision_conflict");
    expect(END_TEXT.revision_conflict).toBeDefined();
  });
  it("a status other than draft ends the procedure; another document's events are inert", () => {
    const s = begin();
    expect(reduce(s, ev({ type: "contextChanged", status: "pending_approval" })).endReason).toBe("status_not_applicable");
    expect(reduce(s, { type: "event", event: { companyId: "c2", documentId: "j1", type: "fieldCommitted", target: "journal.date" } })).toBe(s);
    expect(reduce(s, { type: "event", event: { companyId: "c1", documentId: "j2", type: "fieldCommitted", target: "journal.date" } })).toBe(s);
    expect(start(journalProcedure, DOC, { status: "posted", targetPresent: true })).toBeUndefined();
  });
  it("completed-with-skips differs from verified completion, even if the last step is verified", () => {
    let s = reduce(begin(), { type: "skip" });
    for (const a of happy.slice(1)) s = reduce(s, a);
    expect(s.phase).toBe("completedWithSkips");
    expect(s.outcomes[0]).toBe("skipped");
  });
});

describe("known validation explanations", () => {
  const CLIENT = ["date_missing", "branch_missing", "lines_min_two", "line_account_missing", "line_side_invalid", "amount_not_positive", "amount_negative", "amount_grouping", "amount_too_precise", "amount_too_large", "amount_invalid"];
  const SERVER = Object.keys(JOURNAL_EXPLANATIONS).filter((k) => !CLIENT.includes(k));
  it("every code the form publishes by itself has an explanation", () => {
    for (const k of ["jrn.problem_account", "jrn.problem_side", "jrn.problem_amount", "amt.err.empty", "amt.err.negative", "amt.err.grouping", "amt.err.precision", "amt.err.too_large", "amt.err.invalid"]) expect(JOURNAL_EXPLANATIONS[problemCode(k)], k).toBeDefined();
    for (const c of CLIENT) expect(JOURNAL_EXPLANATIONS[c], c).toBeDefined();
  });
  // The REAL shapes of a refused draft save (JournalService.PrepareHeaderAsync / ComputeLinesAsync): HTTP 400 `validation_failed` with `fields: [{ field: "lines[0].accountId", code }]`; a few top-level 403/409 codes.
  const real = (field: string, code: string) => failureBody(apiError(400, "validation_failed", { fields: [{ field, code }] }));
  it("maps the field code inside a real 400 validation_failed body to the event code, with the line index removed for field-dependent codes", () => {
    expect(real("lines[3].accountId", "account_not_postable")).toEqual({ type: "validationRejected", target: "journal.save-draft", code: "account_not_postable" });
    expect(real("lines[0].accountId", "required")?.code).toBe("lines.accountId.required");
    expect(real("entryDate", "required")?.code).toBe("entryDate.required");
    expect(real("branchId", "required")?.code).toBe("branchId.required");
    expect(real("lines", "too_many")?.code).toBe("lines.too_many");
    expect(real("lines[12].debit", "too_many_decimals")?.code).toBe("lines.debit.too_many_decimals");
    expect(failureBody(apiError(400, "validation_failed", { fields: [{ field: "x y", code: "required" }, { field: "branchId", code: "branch_inactive" }] }))?.code).toBe("branch_inactive");   // an unsafe field is skipped
    expect(failureBody(apiError(400, "validation_failed"))?.code).toBe("validation_failed");                      // no field: only the top-level code
    expect(failureBody(apiError(403, "rate_override_forbidden"))?.code).toBe("rate_override_forbidden");
    expect(failureBody(apiError(409, "entry_not_draft"))?.code).toBe("entry_not_draft");
    expect(failureBody(apiError(412, "revision_conflict"))?.type).toBe("revisionConflict");
    expect(failureBody(apiError(401, "unauthorized"))).toBeNull();
    expect(failureBody(apiError(500, "boom"))).toBeNull();
    expect(failureBody(new Error("network"))).toBeNull();
  });
  it("every code family the draft save can answer has an explanation: header, line account, currency, branch, amount, cost center, and the top-level 403/409", () => {
    const answered: [string, string][] = [
      ["entryDate", "required"], ["entryDate", "out_of_range"], ["branchId", "required"], ["lines", "required"], ["lines", "too_many"],                      // header
      ["lines[0].accountId", "required"], ["lines[0].accountId", "account_not_found"], ["lines[0].accountId", "account_not_postable"],                    // account
      ["lines[0].currency", "currency_not_enabled"], ["lines[0].currency", "currency_policy_violation"],                                                  // currency
      ["branchId", "branch_not_found"], ["branchId", "branch_inactive"], ["lines[0].branchId", "branch_inactive"],                                         // branch
      ["lines[0].debit", "must_not_be_negative"], ["lines[0].credit", "debit_and_credit"], ["lines[0].debit", "amount_required"], ["lines[0].debit", "too_many_decimals"], ["lines[0].credit", "too_many_decimals"], ["lines[0].debit", "out_of_range"], ["lines[0].credit", "out_of_range"],   // amount
      ["lines[0].allocations[0].costCenterId", "cost_center_not_allocatable"], ["lines[0].allocations[0].costCenterId", "cost_center_not_found"], ["lines[0].allocations", "duplicate_cost_center"], ["lines[0].allocations", "allocation_sum_mismatch"],   // cost center
    ];
    for (const [f, c] of answered) { const code = real(f, c)?.code as string; expect(JOURNAL_EXPLANATIONS[code], `${f} ${c} -> ${code}`).toBeDefined(); }
    for (const c of ["rate_override_forbidden", "entry_not_draft"]) expect(JOURNAL_EXPLANATIONS[failureBody(apiError(c === "entry_not_draft" ? 409 : 403, c))!.code as string], c).toBeDefined();
  });
  it("carries no entry for a code that cannot reach the user on a draft save (the status-transition trigger codes arrive on submit, approve or post only)", () => {
    for (const c of ["entry_needs_two_lines", "base_currency_mismatch", "cost_center_required", "cost_center_not_eligible", "validation_failed"]) expect(JOURNAL_EXPLANATIONS[c], c).toBeUndefined();
  });
  it("every explained field code has the form's own field message, and every top-level one its operational message (the explanation is in ADDITION to them)", () => {
    expect(SERVER.length).toBeGreaterThanOrEqual(20);
    for (const c of SERVER) {
      const base = c.split(".").pop() as string;
      const topLevel = c === "rate_override_forbidden" || c === "entry_not_draft";
      const key = topLevel ? `jrn.error.${c}` : `field.${base}`;
      expect(catalog.ar[key], `ar ${c}`).toBeTruthy(); expect(catalog.en[key], `en ${c}`).toBeTruthy();
    }
  });
  it("the foreign-currency limit is stated in the balance step in both languages", () => {
    expect(JOURNAL_GUIDE.steps.balance!.body.en).toContain("base currency");
    expect(JOURNAL_GUIDE.steps.balance!.body.en).toContain("To save the draft before it balances, skip this step.");
    expect(JOURNAL_GUIDE.steps.balance!.body.ar).toContain("لحفظ المسودة قبل توازنها، تخطَّ هذه الخطوة.");
    expect(JOURNAL_GUIDE.steps.balance!.body.ar).toContain("العملة الأساسية");
  });
  it("is complete in both languages, in the right script, with a meaning and a correction", () => {
    for (const [code, e] of Object.entries(JOURNAL_EXPLANATIONS)) for (const part of [e.meaning, e.fix]) {
      expect(/[؀-ۿ]/.test(part.ar), `${code} ar`).toBe(true);
      expect(/[A-Za-z]/.test(part.en) && !/[؀-ۿ]/.test(part.en), `${code} en`).toBe(true);
      expect(part.ar.length).toBeLessThanOrEqual(220); expect(part.en.length).toBeLessThanOrEqual(220);
    }
  });
});

describe("content hygiene and terminology (slice 1b: البيان, سطور القيد)", () => {
  const all = (): string[] => [
    ...Object.values(JOURNAL_GUIDE.steps).flatMap((s) => [s.title.ar, s.title.en, s.body.ar, s.body.en]), JOURNAL_GUIDE.title.ar, JOURNAL_GUIDE.title.en, JOURNAL_GUIDE.intro.ar, JOURNAL_GUIDE.intro.en,
    ...Object.values(JOURNAL_EXPLANATIONS).flatMap((e) => [e.meaning.ar, e.meaning.en, e.fix.ar, e.fix.en]), ...Object.values(END_TEXT).flatMap((e) => [e.ar, e.en]),
    ...Object.values(FIELD_HELP["accounting.journal"] ?? {}).flatMap((e) => [e.title.ar, e.title.en, e.text.ar, e.text.en]),
  ];
  it("contains no markup, no network and none of the permanently excluded education vocabulary (D-285)", () => {
    for (const s of all()) {
      expect(s).not.toMatch(/<\/?[a-z][^>]*>|&[a-z]+;|javascript:|https?:\/\//i);
      expect(s).not.toMatch(/\b(?:academy|exams?|quiz(?:zes)?|students?|instructors?|courses|sandbox|simulation|progress tracking)\b/i);
      expect(s).not.toMatch(/أكاديمية|امتحان|طالب|طلاب|محاكاة|دورة تدريبية|تتبع التقدم/);
    }
  });
  it("uses البيان for the description and سطور القيد for the lines, and never the invoice or older captions", () => {
    const ar = [...Object.values(JOURNAL_GUIDE.steps).flatMap((s) => [s.title.ar, s.body.ar]), ...Object.values(FIELD_HELP["accounting.journal"] ?? {}).flatMap((e) => [e.title.ar, e.text.ar])].join(" ");
    expect(ar).toContain("البيان");
    expect(ar).toContain("سطور القيد");
    expect(ar).not.toMatch(/الوصف|البنود|بنود الفاتورة/);
    expect(JOURNAL_GUIDE.steps.description!.body.ar).toContain("«البيان»");
    expect(JOURNAL_GUIDE.steps.account!.body.ar).toContain("«سطور القيد»");
    expect(catalog.ar["jrn.description"]).toBe("البيان");
    expect(catalog.ar["jrn.lines"]).toBe("سطور القيد");
  });
  it("keeps submission, approval and posting apart: the save step says a draft is none of them", () => {
    expect(JOURNAL_GUIDE.steps.save!.body.en).toMatch(/not submission, approval or posting/);
    expect(JOURNAL_GUIDE.steps.save!.body.ar).toMatch(/ليس تقديماً ولا اعتماداً ولا ترحيلاً/);
  });
});

describe("content status: UNREVIEWED, no sign-off claimed", () => {
  it("version metadata exists and every reviewer field is an EMPTY placeholder", () => {
    for (const m of [JOURNAL_GUIDE_VERSION, FIELD_HELP_VERSION]) {
      expect(m.status).toBe("UNREVIEWED");
      expect([m.accountingReviewer, m.editorialReviewer, m.reviewedOn]).toEqual(["", "", ""]);
      expect(m.version).toBeGreaterThanOrEqual(1);
      expect(m.appliesFrom).toMatch(/^\d+\.\d+\.\d+$/);
      expect(m.sources.length).toBeGreaterThan(0);
    }
  });
  it("the journal lesson carries version 3 and the same empty review record", () => {
    const j = ASSISTANCE.find((a) => a.pageId === "accounting.journal")!;
    expect(j.contentVersion).toBe(3);
    expect(j.review).toEqual({ status: "UNREVIEWED", accountingReviewer: "", editorialReviewer: "", reviewedOn: "" });
    expect(j.sources).toContain("D-371");
    expect(ASSISTANCE.filter((a) => a.review).map((a) => a.pageId)).toEqual(["accounting.journal"]);
  });
});

describe("accounting examples are exact (BigInt thousandths, no floating point)", () => {
  const t = (v: string): bigint => { const [i = "0", f = ""] = v.split("."); return BigInt(i) * 1000n + BigInt((f + "000").slice(0, 3)); };
  const fmt = (n: bigint) => `${(n / 1000n).toString().replace(/\B(?=(\d{3})+(?!\d))/g, ",")}.${(n % 1000n).toString().padStart(3, "0")}`;
  const lesson = ASSISTANCE.find((a) => a.pageId === "accounting.journal")!;
  it("the rent entry balances in JOD with three decimals and the cash movement is exact", () => {
    expect(lesson.example.currency).toBe("JOD");
    const lines = lesson.example.lines!;
    const d = lines.reduce((s, l) => s + (l.debit ? t(l.debit) : 0n), 0n), c = lines.reduce((s, l) => s + (l.credit ? t(l.credit) : 0n), 0n);
    expect(d).toBe(c);
    expect(d).toBe(500000n);
    expect(fmt(t("2000.000") - d)).toBe("1,500.000");
    expect(lesson.example.effect!.en).toContain("from 2,000.000 to 1,500.000 JOD");
    expect(lesson.example.effect!.ar).toContain("من 2,000.000 إلى 1,500.000");
  });
  it("the 0.125 JOD variant leaves exactly 1,999.875 JOD in cash", () => {
    expect(fmt(t("2000.000") - t("0.125"))).toBe("1,999.875");
    const details = lesson.details!;
    expect(details.en.join(" ")).toContain("0.125 JOD");
    expect(details.en.join(" ")).toContain("1,999.875 JOD");
    expect(details.ar.join(" ")).toContain("1,999.875");
    expect(details.ar.join(" ")).toContain("0.125");
  });
  it("the lesson terms still resolve and the journal feature exists", () => {
    expect(resolveTerms(lesson).length).toBe(lesson.terms.length);
    expect(GLOSSARY.length).toBeGreaterThan(0);
    expect(FEATURES.find((f) => f.id === lesson.featureId)?.implemented).toBe(true);
  });
});

describe("field help is bound to real fields of the journal screen", () => {
  const screen = read("pages/Journal.tsx");
  const ids = [...new Set([...screen.matchAll(/(?:data-field-help|fieldHelp)=(?:"([^"]+)"|\{[^}]*"(journal\.[a-z-]+)"[^}]*\})/g)].map((m) => (m[1] ?? m[2]) as string))];
  it("every field id carried by the screen has help in both languages, and every help entry is carried by the screen", () => {
    expect(ids.sort()).toEqual(Object.keys(FIELD_HELP["accounting.journal"]!).sort());
    for (const e of Object.values(FIELD_HELP["accounting.journal"]!)) for (const lang of ["ar", "en"] as const) { expect(e.title[lang].trim().length).toBeGreaterThan(0); expect(e.text[lang].length).toBeGreaterThan(20); expect(e.text[lang].length).toBeLessThanOrEqual(400); }
    expect([...FIELD_HELP_PAGE_IDS]).toEqual(Object.keys(FIELD_HELP));
  });
  it("the guided-procedure anchors and every published target are carried or known", () => {
    for (const id of ASSIST_TARGETS) expect(screen, id).toContain(`"${id}"`);
    const published = new Set([...(screen + read("journalAssist.ts")).matchAll(/target: "(journal\.[a-z-]+)"/g)].map((m) => m[1]));
    expect([...published].sort()).toEqual(["journal.date", "journal.description", "journal.difference", "journal.line-account", "journal.line-amount", "journal.save-draft"]);
  });
  it("the form imports only the event bus module of the assistant (publish side)", () => {
    for (const f of ["pages/Journal.tsx", "journalAssist.ts"]) for (const m of read(f).matchAll(/from\s+"([^"]*learning\/[^"]*)"/g)) expect(m[1], f).toMatch(/learning\/assistant\/events$/);
  });
});
