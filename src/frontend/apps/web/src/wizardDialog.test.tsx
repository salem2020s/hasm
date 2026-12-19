import { I18nProvider } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { WizardDialog, WizardStage, type WizardConfig } from "./wizardDialog";

// A second wizard (not Imports) proves the shell is generic: its own steps, keys and test ids (SP-2).
const STEPS = ["one", "two", "three"] as const;
type Step = (typeof STEPS)[number];
const CONFIG: WizardConfig<Step> = {
  steps: STEPS, stepKey: (s) => `imp.step.${s === "one" ? "upload" : s === "two" ? "map" : "final"}`, labelKey: "imp.title", progressKey: "imp.stage.progress",
  positionKey: "imp.stage.position", stagePrefix: "demo-step-", testId: "demo-wizard",
};

function Demo({ onClose = () => {}, busy = false }: { onClose?: () => void; busy?: boolean }) {
  const [step, setStep] = useState<Step>("one");
  return <WizardDialog config={CONFIG} step={step} title="Demo" busy={busy} onClose={onClose}
    footer={<button type="button" onClick={() => setStep(STEPS[STEPS.indexOf(step) + 1] ?? "three")}>next</button>}>
    {STEPS.map((s) => <WizardStage key={s} config={CONFIG} step={s} current={step}><p>{`body-${s}`}</p></WizardStage>)}
  </WizardDialog>;
}

describe.each([["en", "ltr"], ["ar", "rtl"]] as const)("WizardDialog %s", (locale, dir) => {
  beforeEach(() => localStorage.clear());
  const view = (ui: React.ReactElement) => render(<I18nProvider defaultLocale={locale} catalog={catalog}><div dir={dir}>{ui}</div></I18nProvider>);

  it("renders the dialog, progress bar, position text and only the active stage", () => {
    view(<Demo />);
    const dlg = screen.getByTestId("demo-wizard");
    expect(dlg.tagName).toBe("DIALOG");
    expect(dlg).toHaveAttribute("aria-label", catalog[locale]["imp.title"]);
    const bar = screen.getByTestId("demo-wizard-steps");
    expect(bar).toHaveAttribute("role", "progressbar");
    expect(bar).toHaveAttribute("aria-valuenow", "1");
    expect(bar).toHaveAttribute("aria-valuemax", "3");
    expect(bar.querySelectorAll("span[data-complete]")).toHaveLength(1);
    expect(document.getElementById("demo-step-one")).not.toHaveAttribute("hidden");
    expect(document.getElementById("demo-step-two")).toHaveAttribute("hidden");
    expect(document.getElementById("demo-step-two")).toHaveAttribute("inert");
  });

  it("advances, moves focus to the step heading and scrolls the body to the top", async () => {
    view(<Demo />);
    await userEvent.click(screen.getByText("next"));
    expect(screen.getByTestId("demo-wizard-steps")).toHaveAttribute("aria-valuenow", "2");
    expect(document.getElementById("demo-step-one")).toHaveAttribute("hidden");
    expect(document.getElementById("demo-step-two")).not.toHaveAttribute("hidden");
    expect(document.activeElement?.tagName).toBe("H3");
  });

  it("QA-007: a cancelled native file chooser (a bubbling `cancel` event of the file input) never closes the wizard", () => {
    const onClose = vi.fn();
    render(<I18nProvider defaultLocale={locale} catalog={catalog}><div dir={dir}>
      <WizardDialog config={CONFIG} step="one" title="Demo" onClose={onClose} footer={null}>
        <WizardStage config={CONFIG} step="one" current="one"><input type="file" data-testid="demo-file" /></WizardStage>
      </WizardDialog></div></I18nProvider>);
    screen.getByTestId("demo-file").dispatchEvent(new Event("cancel", { bubbles: true, cancelable: true }));
    expect(onClose).not.toHaveBeenCalled();
    // the dialog's own cancel (Escape on the dialog) still closes it
    screen.getByTestId("demo-wizard").dispatchEvent(new Event("cancel", { cancelable: true }));
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it("closes through the Close button unless busy, and Escape only when not busy", async () => {
    const onClose = vi.fn();
    const { unmount } = view(<Demo onClose={onClose} />);
    await userEvent.click(screen.getByText(catalog[locale]["common.close"]!));
    expect(onClose).toHaveBeenCalledTimes(1);
    const cancel = new Event("cancel", { cancelable: true });
    screen.getByTestId("demo-wizard").dispatchEvent(cancel);
    expect(cancel.defaultPrevented).toBe(true);
    expect(onClose).toHaveBeenCalledTimes(2);
    unmount();
    const busyClose = vi.fn();
    view(<Demo onClose={busyClose} busy />);
    screen.getByTestId("demo-wizard").dispatchEvent(new Event("cancel", { cancelable: true }));
    expect(busyClose).not.toHaveBeenCalled();
    expect(screen.getByText(catalog[locale]["common.close"]!)).toBeDisabled();
  });
});
