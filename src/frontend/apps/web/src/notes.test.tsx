import type { PersonalNote, PersonalNoteSummary } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { apiError, renderApp, signedIn } from "./test-utils";
import { chooseAccountItem } from "./accountMenu";

/** W2-S8: personal notes screen against a stateful mock of /api/v1/me/notes with the revision rules. Arabic is the default language of the test shell. */
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
const NO_COMPANY_PERMISSIONS: string[] = [];   // notes need no company permission

function notesApi(seed: PersonalNote[] = []) {
  const rows = new Map(seed.map((n) => [n.id, n]));
  let counter = 100;
  const summary = (n: PersonalNote): PersonalNoteSummary => ({ id: n.id, title: n.title, companyId: n.companyId, bodyLength: n.body.length, revision: n.revision, createdAtUtc: n.createdAtUtc, updatedAtUtc: n.updatedAtUtc });
  return {
    rows,
    listNotes: vi.fn(async (scope: "all" | "personal" | { companyId: string } = "all") =>
      [...rows.values()].filter((n) => scope === "all" || (scope === "personal" ? n.companyId === null : n.companyId === scope.companyId)).map(summary)),
    getNote: vi.fn(async (id: string) => { const n = rows.get(id); if (!n) throw apiError(404, "note_not_found"); return n; }),
    createNote: vi.fn(async (input: { title: string; body: string; companyId?: string | null }) => {
      const n: PersonalNote = { id: `n${++counter}`, title: input.title, body: input.body, companyId: input.companyId ?? null, revision: 1, createdAtUtc: "2026-11-30T10:00:00Z", updatedAtUtc: "2026-11-30T10:00:00Z" };
      rows.set(n.id, n); return n;
    }),
    updateNote: vi.fn(async (id: string, input: { title: string; body: string }, revision: number) => {
      const cur = rows.get(id);
      if (!cur) throw apiError(404, "note_not_found");
      if (cur.revision !== revision) throw apiError(412, "revision_conflict", { currentRevision: cur.revision });
      const n = { ...cur, ...input, revision: revision + 1 }; rows.set(id, n); return n;
    }),
    deleteNote: vi.fn(async (id: string, revision: number) => {
      const cur = rows.get(id);
      if (!cur) throw apiError(404, "note_not_found");
      if (cur.revision !== revision) throw apiError(412, "revision_conflict", { currentRevision: cur.revision });
      rows.delete(id);
    }),
  };
}
const note = (over: Partial<PersonalNote> = {}): PersonalNote => ({ id: "n1", title: "اتصال بالمورد", body: "سطر أول\nسطر ثان", companyId: null, revision: 1, createdAtUtc: "2026-11-01T08:00:00Z", updatedAtUtc: "2026-11-02T08:00:00Z", ...over });

async function open(api: ReturnType<typeof notesApi>) {
  renderApp(signedIn({ ...api }, NO_COMPANY_PERMISSIONS));
  await go("#/account/notes");
  await screen.findByTestId("notes-filter");
}

beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

describe("personal notes screen", () => {
  it("is reachable from the header by every signed-in user (no company permission) and states that the notes are private", async () => {
    const api = notesApi();
    renderApp(signedIn({ ...api }, NO_COMPANY_PERMISSIONS));
    await screen.findByTestId("company-name");
    await chooseAccountItem("nav-notes");
    expect(await screen.findByRole("heading", { name: "ملاحظاتي الشخصية", level: 1 })).toBeInTheDocument();
    expect(screen.getByText(/لا يراها مستخدم آخر ولا مسؤول التطبيق/)).toBeInTheDocument();
    expect(screen.getByTestId("notes-empty")).toBeInTheDocument();
    expect(screen.getByTestId("notes-pick")).toBeInTheDocument();
  });

  it("creates a personal note, lists it, then opens and changes it with the revision (If-Match)", async () => {
    const api = notesApi();
    await open(api);
    await userEvent.click(screen.getByTestId("notes-new"));
    await userEvent.type(screen.getByTestId("note-title"), "  عنوان جديد ");
    await userEvent.type(screen.getByTestId("note-body"), "نص الملاحظة");
    await userEvent.click(screen.getByTestId("note-save"));
    await waitFor(() => expect(api.createNote).toHaveBeenCalledWith({ title: "عنوان جديد", body: "نص الملاحظة", companyId: null }));
    expect(await screen.findByTestId("notes-notice")).toHaveTextContent("تم حفظ الملاحظة.");
    const item = await screen.findByTestId("note-n101");
    expect(item).toHaveTextContent("عنوان جديد");
    await userEvent.type(screen.getByTestId("note-body"), " تعديل");
    await userEvent.click(screen.getByTestId("note-save"));
    await waitFor(() => expect(api.updateNote).toHaveBeenCalledWith("n101", { title: "عنوان جديد", body: "نص الملاحظة تعديل" }, 1));
    expect(api.rows.get("n101")!.revision).toBe(2);
  });

  it("ties a new note to the current company only when chosen", async () => {
    const api = notesApi();
    await open(api);
    await userEvent.click(screen.getByTestId("notes-new"));
    await userEvent.type(screen.getByTestId("note-title"), "ملاحظة شركة");
    await userEvent.selectOptions(screen.getByTestId("note-scope"), "company");
    await userEvent.click(screen.getByTestId("note-save"));
    await waitFor(() => expect(api.createNote).toHaveBeenCalledWith({ title: "ملاحظة شركة", body: "", companyId: "c1" }));
    expect(screen.queryByTestId("note-scope")).toBeNull();                              // the link cannot be changed after creation
    expect(screen.getByTestId("note-scope-text")).toHaveTextContent("مرتبطة بالشركة الحالية");
  });

  it("filters the list through the server scope (all, personal, current company)", async () => {
    const api = notesApi([note(), note({ id: "n2", title: "ملاحظة الشركة", companyId: "c1" }), note({ id: "n3", title: "شركة أخرى", companyId: "c9" })]);
    await open(api);
    expect(await screen.findByTestId("note-n3")).toHaveTextContent("مرتبطة بشركة أخرى");
    await userEvent.selectOptions(screen.getByTestId("notes-filter"), "personal");
    await waitFor(() => expect(screen.queryByTestId("note-n2")).toBeNull());
    expect(screen.getByTestId("note-n1")).toBeInTheDocument();
    expect(api.listNotes).toHaveBeenLastCalledWith("personal");
    await userEvent.selectOptions(screen.getByTestId("notes-filter"), "company");
    await waitFor(() => expect(api.listNotes).toHaveBeenLastCalledWith({ companyId: "c1" }));
    expect(await screen.findByTestId("note-n2")).toBeInTheDocument();
    expect(screen.queryByTestId("note-n1")).toBeNull();
  });

  it("requires a title and mirrors the length limits before calling the server", async () => {
    const api = notesApi();
    await open(api);
    await userEvent.click(screen.getByTestId("notes-new"));
    await userEvent.type(screen.getByTestId("note-body"), "نص بلا عنوان");
    await userEvent.click(screen.getByTestId("note-save"));
    expect(await screen.findByText("العنوان مطلوب.")).toBeInTheDocument();
    expect(screen.getByTestId("note-title")).toHaveAttribute("aria-invalid", "true");
    expect(api.createNote).not.toHaveBeenCalled();
    expect(screen.getByTestId("note-title")).toHaveAttribute("maxlength", "200");
    expect(screen.getByTestId("note-body")).toHaveAttribute("maxlength", "15000");
  });

  it("shows a translated refusal and keeps the text when the server refuses (cap reached)", async () => {
    const api = notesApi();
    api.createNote.mockRejectedValueOnce(apiError(409, "note_limit"));
    await open(api);
    await userEvent.click(screen.getByTestId("notes-new"));
    await userEvent.type(screen.getByTestId("note-title"), "عنوان");
    await userEvent.type(screen.getByTestId("note-body"), "نص مهم");
    await userEvent.click(screen.getByTestId("note-save"));
    expect(await screen.findByTestId("notes-error")).toHaveTextContent("بلغت الحد الأقصى لعدد الملاحظات");
    expect(screen.getByTestId("note-body")).toHaveValue("نص مهم");
  });

  it("a stale save is a conflict: nothing is overwritten, the text stays, and Reload fetches the current note", async () => {
    const api = notesApi([note()]);
    await open(api);
    await userEvent.click(await screen.findByTestId("note-n1"));
    await userEvent.type(await screen.findByTestId("note-body"), " إضافة");
    api.rows.set("n1", { ...note(), body: "تغيّر في مكان آخر", revision: 2 });
    await userEvent.click(screen.getByTestId("note-save"));
    expect(await screen.findByTestId("notes-conflict")).toBeInTheDocument();
    expect(api.rows.get("n1")!.body).toBe("تغيّر في مكان آخر");
    expect(screen.getByTestId("note-body")).toHaveValue("سطر أول\nسطر ثان إضافة");
    await userEvent.click(screen.getByTestId("notes-reload"));
    await waitFor(() => expect(screen.getByTestId("note-body")).toHaveValue("تغيّر في مكان آخر"));
    expect(screen.queryByTestId("notes-conflict")).toBeNull();
  });

  it("deletes only after confirmation, with the revision", async () => {
    const api = notesApi([note({ revision: 3 })]);
    await open(api);
    await userEvent.click(await screen.findByTestId("note-n1"));
    await userEvent.click(await screen.findByTestId("note-delete"));
    const dialog = await screen.findByRole("dialog");
    expect(api.deleteNote).not.toHaveBeenCalled();
    await userEvent.click(within(dialog).getByRole("button", { name: "إلغاء" }));
    expect(api.deleteNote).not.toHaveBeenCalled();
    await userEvent.click(screen.getByTestId("note-delete"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "حذف نهائياً" }));
    await waitFor(() => expect(api.deleteNote).toHaveBeenCalledWith("n1", 3));
    expect(await screen.findByTestId("notes-notice")).toHaveTextContent("تم حذف الملاحظة.");
    expect(screen.queryByTestId("note-n1")).toBeNull();
  });

  it("asks before switching notes with unsaved text, and Stay keeps it; Discard restores", async () => {
    const api = notesApi([note(), note({ id: "n2", title: "ثانية", body: "ب" })]);
    await open(api);
    await userEvent.click(await screen.findByTestId("note-n1"));
    await userEvent.type(await screen.findByTestId("note-body"), " غير محفوظ");
    await userEvent.click(screen.getByTestId("note-n2"));
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(within(dialog).getByRole("button", { name: "البقاء في الصفحة" }));
    expect(screen.getByTestId("note-body")).toHaveValue("سطر أول\nسطر ثان غير محفوظ");
    await userEvent.click(screen.getByTestId("note-n2"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "تجاهل التغييرات" }));
    await waitFor(() => expect(screen.getByTestId("note-body")).toHaveValue("ب"));
  });

  it("QA-008: Back returns from the editor to the list; with unsaved text it asks first and never discards silently", async () => {
    const api = notesApi([note()]);
    await open(api);
    await userEvent.click(await screen.findByTestId("note-n1"));
    await userEvent.type(await screen.findByTestId("note-body"), " x");
    await userEvent.click(screen.getByTestId("note-back"));
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(within(dialog).getByRole("button", { name: "البقاء في الصفحة" }));
    expect(screen.getByTestId("note-body")).toHaveValue("سطر أول\nسطر ثان x");
    await userEvent.click(screen.getByTestId("note-back"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "تجاهل التغييرات" }));
    await waitFor(() => expect(screen.getByTestId("notes-pick")).toBeInTheDocument());
    // unchanged text: Back is immediate
    await userEvent.click(screen.getByTestId("note-n1"));
    await userEvent.click(await screen.findByTestId("note-back"));
    expect(await screen.findByTestId("notes-pick")).toBeInTheDocument();
  });

  it("leaving the page with unsaved text goes through the shell's Stay / Discard guard", async () => {
    const api = notesApi();
    await open(api);
    await userEvent.click(screen.getByTestId("notes-new"));
    await userEvent.type(screen.getByTestId("note-title"), "x");
    await chooseAccountItem("nav-security");
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent("الملاحظات");
    expect(dialog).not.toHaveTextContent("x");                                          // the dialog names the section, never the text
  });

  it("works in English (LTR) with the same controls and shows the privacy statement", async () => {
    const api = notesApi([note({ title: "Call supplier", body: "Body" })]);
    renderApp(signedIn({ ...api }, NO_COMPANY_PERMISSIONS));
    await screen.findByTestId("company-name");
    await userEvent.click(screen.getByRole("button", { name: "English" }));
    await chooseAccountItem("nav-notes");
    expect(await screen.findByRole("heading", { name: "My personal notes", level: 1 })).toBeInTheDocument();
    expect(screen.getByText(/no application administrator can read them/)).toBeInTheDocument();
    await userEvent.click(await screen.findByTestId("note-n1"));
    expect(await screen.findByTestId("note-title")).toHaveValue("Call supplier");
    expect(document.documentElement.dir).toBe("ltr");
  });

  it("a note that is gone (404) shows the translated message", async () => {
    const api = notesApi([note()]);
    await open(api);
    api.rows.clear();
    await userEvent.click(await screen.findByTestId("note-n1"));
    expect(await screen.findByTestId("notes-error")).toHaveTextContent("الملاحظة غير موجودة");
  });
});

describe("note field sizing (RM-7c-5)", () => {
  it.each(["ar", "en"])("keeps the title bounded and the body fluid in %s", async (locale) => {
    localStorage.setItem("hasm.locale", locale);
    await open(notesApi());
    await userEvent.click(screen.getByTestId("notes-new"));
    for (const [id, size] of Object.entries({ "notes-filter": "m", "note-title": "l", "note-body": "fluid", "note-scope": "m" })) {
      expect(screen.getByTestId(id).closest(".field"), id).toHaveAttribute("data-field-size", size);
    }
  });
});
