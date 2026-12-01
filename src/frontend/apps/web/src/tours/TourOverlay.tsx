import { useI18n } from "@hasm/ui";
import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent } from "react";
import { useAuth } from "../auth";
import type { Tour } from "../learning/tours";
import { findTarget } from "./TourContext";

/**
 * The step popover of a walkthrough (W4-S1). Non-modal (`aria-modal="false"`, no focus trap, the page stays operable), a highlight ring that never captures pointer events,
 * and it never clicks, submits, dispatches events on or changes the value of anything: it only scrolls the target into view and draws a ring.
 * Keyboard: Next/Back/Close buttons, Escape closes, Left/Right arrows move between steps (mirrored in right-to-left). Reduced motion: nothing animates (the ring is static).
 */
export default function TourOverlay({ tour, onEnd }: { tour: Tour; onEnd: () => void }) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const lang = locale === "en" ? "en" : "ar";
  const rtl = lang === "ar";
  // The steps shown: those whose permission the user holds and whose target is on the screen NOW (decided once, when the tour starts); none left = the tour ends without showing anything.
  const [steps] = useState(() => tour.steps.filter((s) => (!s.requiresPermission || auth.can(s.requiresPermission)) && findTarget(s.target) !== null));
  const [index, setIndex] = useState(0);
  const [rect, setRect] = useState<DOMRect | null>(null);
  const box = useRef<HTMLDivElement>(null);
  const step = steps[index];
  const ended = useRef(false);
  const end = () => { if (!ended.current) { ended.current = true; onEnd(); } };

  useLayoutEffect(() => {
    if (!step) { end(); return; }
    const el = findTarget(step.target);
    el?.scrollIntoView?.({ block: "nearest", behavior: "auto" });
    setRect(el ? el.getBoundingClientRect() : null);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- end is stable by the ref guard
  }, [step]);
  useEffect(() => {
    const move = () => { const el = step ? findTarget(step.target) : null; if (el) setRect(el.getBoundingClientRect()); };
    window.addEventListener("resize", move); window.addEventListener("scroll", move, true);
    return () => { window.removeEventListener("resize", move); window.removeEventListener("scroll", move, true); };
  }, [step]);
  useEffect(() => { box.current?.focus(); }, [index]);                                          // focus moves to the popover on each step

  if (!step) return null;
  const last = index >= steps.length - 1;
  const back = () => setIndex(Math.max(0, index - 1));
  const next = () => (last ? end() : setIndex(index + 1));
  const onKey = (e: KeyboardEvent) => {
    if (e.key === "Escape") { e.preventDefault(); end(); return; }
    if (e.key === "ArrowRight") { e.preventDefault(); (rtl ? back : next)(); }
    if (e.key === "ArrowLeft") { e.preventDefault(); (rtl ? next : back)(); }
  };
  const titleId = "tour-step-title", bodyId = "tour-step-body";
  return (
    <>
      {rect && <div className="tour-ring" data-testid="tour-ring" aria-hidden="true" style={{ top: rect.top - 4, left: rect.left - 4, width: rect.width + 8, height: rect.height + 8 }} />}
      <div ref={box} className="tour-popover" role="dialog" aria-modal="false" aria-labelledby={titleId} aria-describedby={bodyId} tabIndex={-1} lang={lang} dir={rtl ? "rtl" : "ltr"} data-testid="tour-popover" onKeyDown={onKey}>
        <h2 id={titleId}>{step.title[lang]}</h2>
        <p id={bodyId}>{step.body[lang]}</p>
        <p className="tour-counter" role="status" aria-live="polite" data-testid="tour-counter">{t("tour.step", { n: String(index + 1), total: String(steps.length) })}</p>
        <div className="tour-actions">
          <button type="button" onClick={back} disabled={index === 0}>{t("tour.back")}</button>
          <button type="button" className="primary" onClick={next}>{last ? t("tour.finish") : t("tour.next")}</button>
          <button type="button" className="ghost" onClick={end}>{t("tour.close")}</button>
        </div>
      </div>
    </>
  );
}
