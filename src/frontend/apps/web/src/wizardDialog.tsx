import { useEffect, useRef, type ReactNode } from "react";
import { useI18n } from "@hasm/ui";

/**
 * Shared modal wizard shell (SP-2; pattern PP-8). Extracted unchanged from the Imports screen so that the migration wizard, the first-run and installer dialogs and every
 * other stepped flow reuse ONE dialog: native modal `<dialog>`, Escape closes only when not busy (a nested confirmation keeps its own Escape), the step heading takes focus on every
 * step change, a progress bar with a position text, a scrolling body and a footer of actions. The markup, class names (`import-wizard*`, `import-stage`, `import-steps`) and test ids are
 * those the Imports screen always had; a wizard supplies its own ordered steps and message keys through props. Presentation only: it never decides anything.
 */
export interface WizardConfig<S extends string> {
  /** Ordered step ids (the progress bar has one segment per step). */
  readonly steps: readonly S[];
  /** Message key of a step's title, for example `imp.step.upload`. */
  readonly stepKey: (step: S) => string;
  /** Message key of the dialog's accessible name. */
  readonly labelKey: string;
  /** Message key of the progress bar's accessible name. */
  readonly progressKey: string;
  /** Message key of the position text; receives `{current}` and `{total}`. */
  readonly positionKey: string;
  /** Prefix of the stage element ids (`<prefix><step>`). */
  readonly stagePrefix: string;
  /** `data-testid` of the dialog; the progress bar uses the same value with `-steps` appended unless `stepsTestId` is given. */
  readonly testId: string;
  readonly stepsTestId?: string;
}

export function WizardStage<S extends string>({ config, step, current, children }: { config: WizardConfig<S>; step: S; current: S; children: ReactNode }) {
  const { t } = useI18n();
  const active = step === current;
  return <section id={`${config.stagePrefix}${step}`} aria-label={t(config.stepKey(step))} className="import-stage" hidden={!active} inert={!active}>
    {children}
  </section>;
}

export function WizardDialog<S extends string>({ config, step, title, busy, onClose, footer, children }: {
  config: WizardConfig<S>; step: S; title: string; busy?: boolean; onClose: () => void; footer: ReactNode; children: ReactNode;
}) {
  const { t } = useI18n();
  const dialog = useRef<HTMLDialogElement>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  const body = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const element = dialog.current;
    if (element?.showModal) element.showModal();
    else element?.setAttribute("open", "");
    return () => { if (element?.open) element.close?.(); };
  }, []);
  useEffect(() => {
    if (body.current) body.current.scrollTop = 0;
    heading.current?.focus({ preventScroll: true });
  }, [step]);
  const { steps } = config;
  const current = steps.indexOf(step) + 1;
  const position = t(config.positionKey, { current, total: steps.length });

  return <dialog ref={dialog} className="import-wizard" aria-label={t(config.labelKey)} data-testid={config.testId}
    onCancel={(event) => {
      // QA-007: a file input fires a bubbling `cancel` event when its native chooser is dismissed; only the dialog's own cancel (Escape) may close the wizard.
      if (event.target !== event.currentTarget) return;
      event.preventDefault(); if (!busy) onClose();
    }}
    onKeyDown={(event) => {
      // The confirmation's own Escape handler dismisses it without closing the outer wizard.
      if (event.key === "Escape" && event.currentTarget.querySelector(".dialog-backdrop")) event.preventDefault();
    }}>
    <header className="import-wizard-header">
      <h2><bdi>{title}</bdi></h2>
      <button type="button" disabled={busy} onClick={onClose}>{t("common.close")}</button>
      <div className="import-steps" data-testid={config.stepsTestId ?? `${config.testId}-steps`} role="progressbar" aria-label={t(config.progressKey)}
        aria-valuemin={1} aria-valuemax={steps.length} aria-valuenow={current} aria-valuetext={position}>
        {steps.map((item, index) => <span key={item} data-complete={index < current || undefined} aria-hidden="true" />)}
      </div>
      <h3 ref={heading} tabIndex={-1}>{t(config.stepKey(step))} <span className="hint" aria-hidden="true">· {position}</span></h3>
    </header>
    <div ref={body} className="import-wizard-body">{children}</div>
    <footer className="import-wizard-footer">{footer}</footer>
  </dialog>;
}
