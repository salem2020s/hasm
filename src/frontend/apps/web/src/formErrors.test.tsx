import { fireEvent, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useRef, useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { I18nProvider, Tabs, type TabItem } from "@hasm/ui";
import { ErrorSummary } from "./ErrorSummary";
import { createErrorRules, firstErrorTab, resolveErrors, tabsWithErrors } from "./formErrors";
import { Field } from "./components";
import { catalog } from "./messages";

/** Shared error-target resolution (R4-3): the resolver and the summary links, on a small editor built from the real Tabs and Field. */
type T = "main" | "lines" | "extra";
const rules = createErrorRules<T>({
  tabOrder: ["main", "lines", "extra"], fallbackTab: "main", lineTab: "lines",
  fields: { name: { tab: "main", id: "f-name", label: "Name" }, lines: { tab: "lines", id: null, label: "Lines" }, secret: { tab: "extra", id: "f-secret", label: "Secret" }, owner: { tab: null, id: "f-owner", label: "Owner" } },
  lineColumns: { qty: { id: (i) => `f-qty-${i}`, label: "Quantity" } },
  lineLabel: (n) => `Line ${n}`,
});

describe("error target resolver", () => {
  it("maps keys to tab, control id and label, and orders header, then tabs in display order, a group error before the numbered lines", () => {
    const out = resolveErrors({ "lines[1].qty": "b", secret: "s", name: "n", "lines[0].qty": "a", owner: "o", lines: "g" }, rules);
    expect(out.map((x) => x.key)).toEqual(["owner", "name", "lines", "lines[0].qty", "lines[1].qty", "secret"]);
    expect(out.find((x) => x.key === "lines[1].qty")).toMatchObject({ tab: "lines", id: "f-qty-1", label: "Line 2 — Quantity" });
    expect(out.find((x) => x.key === "owner")).toMatchObject({ tab: null, id: "f-owner" });
  });
  it("an unknown key falls back to the main tab; an unknown line column and a bare lines key stay on the lines tab (tab-level target, no control)", () => {
    expect(rules.resolve("serverOnly")).toEqual({ tab: "main", id: null, label: "" });
    expect(rules.resolve("lines[3].weird")).toEqual({ tab: "lines", id: null, label: "Line 4" });
    expect(rules.resolve("linesAll")).toMatchObject({ tab: "lines", id: null });
  });
  it("derives the tab error marks and the first tab to reveal; header-only errors mark and reveal no tab", () => {
    expect([...tabsWithErrors({ secret: "x", "lines[0].qty": "y", owner: "o" }, rules)].sort()).toEqual(["extra", "lines"]);
    expect(firstErrorTab({ secret: "x", "lines[0].qty": "y" }, rules)).toBe("lines");
    expect(firstErrorTab({ owner: "o" }, rules)).toBeNull();
    expect(firstErrorTab({}, rules)).toBeNull();
  });
});

function Editor({ errors, hideExtra = false, onSave = () => undefined, token = 0 }: { errors: Record<string, string>; hideExtra?: boolean; onSave?: () => void; token?: number }) {
  const [tab, setTab] = useState("main");
  const [name, setName] = useState("");
  const [qty, setQty] = useState("");
  const formRef = useRef<HTMLFormElement>(null);
  const tabs: TabItem[] = [
    { id: "main", label: "Main", invalid: !!errors.name, content: <Field id="f-name" label="Name" error={errors.name}>{(aria) => <input {...aria} value={name} onChange={(e) => setName(e.target.value)} />}</Field> },
    { id: "lines", label: "Lines", invalid: !!errors["lines[0].qty"], content: <Field id="f-qty-0" label="Quantity" error={errors["lines[0].qty"]}>{(aria) => <input {...aria} value={qty} onChange={(e) => setQty(e.target.value)} />}</Field> },
    ...(hideExtra ? [] : [{ id: "extra", label: "Extra", invalid: !!errors.secret, content: <Field id="f-secret" label="Secret" error={errors.secret}>{(aria) => <input {...aria} />}</Field> } as TabItem]),
  ];
  return (
    <form ref={formRef} onSubmit={(e) => { e.preventDefault(); onSave(); }}>
      <Field id="f-owner" label="Owner" error={errors.owner}>{(aria) => <input {...aria} />}</Field>
      <ErrorSummary errors={errors} rules={rules} availableTabs={new Set(tabs.map((x) => x.id))} reveal={setTab} rootRef={formRef} focusToken={token} />
      <Tabs label="Sections" tabs={tabs} value={tab} onChange={setTab} />
    </form>
  );
}

const mount = (locale: "ar" | "en", ui: React.ReactElement) => {
  localStorage.setItem("hasm.locale", locale);
  return render(<I18nProvider catalog={catalog}>{ui}</I18nProvider>);
};
beforeEach(() => localStorage.clear());

describe("error summary links", () => {
  const errs = { name: "Name is required.", "lines[0].qty": "Bad quantity.", secret: "Not allowed.", owner: "Owner missing." };

  it("each link reveals the owning tab when it is inactive, then focuses the invalid control (EN)", async () => {
    mount("en", <Editor errors={errs} />);
    const summary = screen.getByTestId("error-summary");
    expect(within(summary).getByText("Fields to correct: 4")).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: /^Main/ })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByLabelText("Quantity")).not.toBeVisible();   // inactive panel is hidden and inert

    await userEvent.click(within(summary).getByRole("button", { name: "Line 1 — Quantity: Bad quantity." }));
    expect(screen.getByRole("tab", { name: /^Lines/ })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByLabelText("Quantity")).toHaveFocus();

    await userEvent.click(within(summary).getByRole("button", { name: "Secret: Not allowed." }));
    expect(screen.getByRole("tab", { name: /^Extra/ })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByLabelText("Secret")).toHaveFocus();

    await userEvent.click(within(summary).getByRole("button", { name: "Name: Name is required." }));
    expect(screen.getByRole("tab", { name: /^Main/ })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByLabelText("Name")).toHaveFocus();

    await userEvent.click(within(summary).getByRole("button", { name: "Owner: Owner missing." }));   // header control: no tab is revealed or changed
    expect(screen.getByLabelText("Owner")).toHaveFocus();
    expect(screen.getByRole("tab", { name: /^Main/ })).toHaveAttribute("aria-selected", "true");
  });

  it("the focused control carries the error semantics the link points to (aria-invalid, described by its own message)", async () => {
    mount("en", <Editor errors={errs} />);
    await userEvent.click(screen.getByRole("button", { name: "Line 1 — Quantity: Bad quantity." }));
    const field = screen.getByLabelText("Quantity");
    expect(field).toHaveAttribute("aria-invalid", "true");
    expect(field).toHaveAccessibleDescription("Bad quantity.");
    expect(screen.getByRole("group", { name: "Fields to correct: 4" })).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: /^Lines.*contains errors/ })).toBeInTheDocument();   // the tab mark is unchanged
  });

  it("Arabic RTL: the same contract with Arabic labels, and the keyboard order stays mirrored after a reveal", async () => {
    mount("ar", <Editor errors={errs} />);
    expect(document.documentElement.dir).toBe("rtl");
    await userEvent.click(screen.getByRole("button", { name: "Line 1 — Quantity: Bad quantity." }));
    expect(screen.getByLabelText("Quantity")).toHaveFocus();
    expect(screen.getByRole("group", { name: "حقول تحتاج إلى تصحيح: 4" })).toBeInTheDocument();
    const lines = screen.getByRole("tab", { name: /^Lines/ });
    lines.focus();
    await userEvent.keyboard("{ArrowLeft}");   // RTL: Left is "next"
    expect(screen.getByRole("tab", { name: /^Extra/ })).toHaveAttribute("aria-selected", "true");
  });

  it("an error in a tab that is not offered is listed without a link and no tab is revealed (a section that is absent is never revealed)", async () => {
    mount("en", <Editor errors={errs} hideExtra />);
    const summary = screen.getByTestId("error-summary");
    expect(within(summary).queryByRole("button", { name: /Secret/ })).toBeNull();
    expect(within(summary).getByText(/Secret: Not allowed\. \(its section is not shown here\)/)).toBeInTheDocument();
    expect(screen.queryByRole("tab", { name: /^Extra/ })).toBeNull();
    expect(screen.getAllByRole("tab")).toHaveLength(2);
  });

  it("falls back to the tab button when the control is not available (group error)", async () => {
    mount("en", <Editor errors={{ lines: "Add a line." }} />);
    await userEvent.click(within(screen.getByTestId("error-summary")).getByRole("button", { name: "Lines: Add a line." }));
    expect(screen.getByRole("tab", { name: /^Lines/ })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("tab", { name: /^Lines/ })).toHaveFocus();
  });

  it("repeated switching and link use keep every typed value and every error; nothing is submitted", async () => {
    const save = vi.fn();
    mount("en", <Editor errors={errs} onSave={save} />);
    await userEvent.type(screen.getByLabelText("Name"), "Acme");
    await userEvent.click(screen.getByRole("tab", { name: /^Lines/ }));
    await userEvent.type(screen.getByLabelText("Quantity"), "7x");
    for (let i = 0; i < 3; i++) {
      await userEvent.click(screen.getByRole("button", { name: "Name: Name is required." }));
      await userEvent.click(screen.getByRole("button", { name: "Line 1 — Quantity: Bad quantity." }));
    }
    expect(screen.getByLabelText("Quantity")).toHaveValue("7x");
    await userEvent.click(screen.getByRole("tab", { name: /^Main/ }));
    expect(screen.getByLabelText("Name")).toHaveValue("Acme");
    expect(within(screen.getByTestId("error-summary")).getAllByRole("button")).toHaveLength(4);
    expect(save).not.toHaveBeenCalled();
  });

  it("takes the focus once when the editor asks for it (a failed Save), and not again on later renders", () => {
    const { rerender } = mount("en", <Editor errors={errs} token={0} />);
    expect(screen.getByTestId("error-summary")).not.toHaveFocus();
    rerender(<I18nProvider catalog={catalog}><Editor errors={errs} token={1} /></I18nProvider>);
    expect(screen.getByTestId("error-summary")).toHaveFocus();
    screen.getByLabelText("Name").focus();
    rerender(<I18nProvider catalog={catalog}><Editor errors={{ ...errs, name: "Changed." }} token={1} /></I18nProvider>);
    expect(screen.getByLabelText("Name")).toHaveFocus();
  });

  it("looks the control up inside the form, not document-wide: a same-id element elsewhere is not focused", async () => {
    mount("en", <><input id="f-name" aria-label="Elsewhere" /><Editor errors={errs} /></>);
    await userEvent.click(screen.getByRole("button", { name: "Name: Name is required." }));
    expect(screen.getByLabelText("Elsewhere")).not.toHaveFocus();
  });

  it("renders nothing without errors and does not move the focus while the user types", async () => {
    const { rerender } = mount("en", <Editor errors={{}} />);
    expect(screen.queryByTestId("error-summary")).toBeNull();
    rerender(<I18nProvider catalog={catalog}><Editor errors={errs} /></I18nProvider>);
    const name = screen.getByLabelText("Name");
    await userEvent.click(name);
    await userEvent.type(name, "abc");
    expect(name).toHaveFocus();
    fireEvent.change(name, { target: { value: "abcd" } });
    expect(name).toHaveFocus();
  });
});
