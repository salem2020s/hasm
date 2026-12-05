import { useI18n, contentLanguageOf } from "@hasm/ui";
import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent } from "react";
import { useAuth } from "../auth";
import type { Tour } from "../learning/tours";
import { findShownTarget } from "./TourContext";
import { placeCard } from "./placement";

/**
 * The step popover of a walkthrough (W4-S1). Non-modal (`aria-modal="false"`, no focus trap, the page stays operable), a highlight ring that never captures pointer events,
 * and it never clicks, submits, dispatches events on or changes the value of anything: it only scrolls the target into view and draws a ring.
 * Keyboard: Next/Back/Close buttons, Escape closes, Left/Right arrows move between steps (mirrored in right-to-left). Reduced motion: nothing animates (the ring is static).
 */
export default function TourOverlay({ tour, onEnd }: { tour: Tour; onEnd: (dismiss: boolean) => void }) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const lang = contentLanguageOf(locale) === "en" ? "en" : "ar";
  const rtl = lang === "ar";
  // The steps shown: those whose permission the user holds and whose target is VISIBLE now (not missing, not in an inactive tab or a collapsed section); none left = the tour ends without showing anything.
  // The list is recomputed from the FULL tour whenever the page changes (W4-S2): a step whose control appears later (the form that opens after "New") is added, one that goes away is dropped.
  const compute = () => tour.steps.filter((s) => (!s.requiresPermission || auth.can(s.requiresPermission)) && findShownTarget(s.target) !== null);
  const [steps, setSteps] = useState(compute);
  const [index, setIndex] = useState(0);
  const [rect, setRect] = useState<DOMRect | null>(null);
  const [pos, setPos] = useState<{ top: number; left: number; width: number } | null>(null);
  const box = useRef<HTMLDivElement>(null);
  const step = steps[index];
  const stepsRef = useRef(steps); stepsRef.current = steps;
  const indexRef = useRef(index); indexRef.current = index;
  const ended = useRef(false);
  const started = useRef(false);
  const end = (dismiss = true) => { if (!ended.current) { ended.current = true; onEnd(dismiss); } };

  useLayoutEffect(() => {
    if (!step) { if (!started.current) end(false); return; }   // nothing to show when it starts: it ends and is NOT marked dismissed (the user never saw it)
    started.current = true;
    const el = findShownTarget(step.target);
    el?.scrollIntoView?.({ block: "nearest", behavior: "auto" });   // never animated (reduced motion)
    setRect(el ? el.getBoundingClientRect() : null);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- end is stable by the ref guard
  }, [step]);
  // The page can change under the tour (a tab switch, a section collapsing, a control removed): a step whose target is gone or hidden is dropped, and the ring follows resize and scroll. No polling: one observer, coalesced per frame.
  useEffect(() => {
    let frame = 0;
    const refresh = () => {
      frame = 0;
      const cur = stepsRef.current;
      const keep = compute();
      if (keep.length !== cur.length || keep.some((k, i) => k !== cur[i])) {
        // keep the current step when it is still shown; otherwise the next shown step in tour order, else the previous one. An empty list simply shows nothing until a step appears again.
        const at = cur[indexRef.current];
        let j = at ? keep.indexOf(at) : -1;
        if (j < 0 && at) {
          const pos = tour.steps.indexOf(at);
          j = keep.findIndex((k) => tour.steps.indexOf(k) > pos);
          if (j < 0) j = keep.length - 1;
        }
        setSteps(keep);
        setIndex(Math.max(0, j));
      }
      const el = step ? findShownTarget(step.target) : null;
      setRect(el ? el.getBoundingClientRect() : null);
    };
    const schedule = () => { if (!frame) frame = requestAnimationFrame(refresh); };
    const mo = new MutationObserver(schedule);
    mo.observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ["hidden", "style", "class", "aria-hidden"] });
    window.addEventListener("resize", schedule); window.addEventListener("scroll", schedule, true);
    return () => { mo.disconnect(); window.removeEventListener("resize", schedule); window.removeEventListener("scroll", schedule, true); if (frame) cancelAnimationFrame(frame); };
  }, [step]);
  // F-109: anchor the card to its target without covering it; with no target the CSS default applies (fixed, bottom end). Position only: focus behaviour is unchanged.
  useLayoutEffect(() => {
    const el = box.current;
    if (!rect || !el || window.innerWidth <= 768) { setPos(null); return; }   // narrow screens (48rem) keep the full-width bottom card of the stylesheet
    const width = Math.min(384, window.innerWidth - 32);
    const prev = el.style.width; el.style.width = `${width}px`;
    const height = el.offsetHeight; el.style.width = prev;
    const p = placeCard(rect, { width, height }, { width: window.innerWidth, height: window.innerHeight }, rtl);
    setPos((o) => (o && o.top === p.top && o.left === p.left && o.width === width ? o : { top: p.top, left: p.left, width }));
  }, [rect, step, rtl]);
  useEffect(() => { box.current?.focus(); }, [index]);                                         // focus moves to the popover on each step
  // Escape closes the tour wherever the focus is (the dialog is non-modal, so the user may be working in the page)
  useEffect(() => {
    const onDoc = (e: globalThis.KeyboardEvent) => { if (e.key === "Escape" && !e.defaultPrevented) end(); };
    document.addEventListener("keydown", onDoc);
    return () => document.removeEventListener("keydown", onDoc);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- end is stable by the ref guard
  }, []);

  if (!step) return null;
  const last = index >= steps.length - 1;
  const back = () => setIndex(Math.max(0, index - 1));
  const next = () => (last ? end() : setIndex(index + 1));
  const onKey = (e: KeyboardEvent) => {
    if (e.key === "ArrowRight") { e.preventDefault(); (rtl ? back : next)(); }
    if (e.key === "ArrowLeft") { e.preventDefault(); (rtl ? next : back)(); }
  };
  const titleId = "tour-step-title", bodyId = "tour-step-body";
  return (
    <>
      {rect && <div className="tour-ring" data-testid="tour-ring" aria-hidden="true" style={{ top: rect.top - 4, left: rect.left - 4, width: rect.width + 8, height: rect.height + 8 }} />}
      <div ref={box} className="tour-popover" role="dialog" aria-modal="false" aria-labelledby={titleId} aria-describedby={bodyId} tabIndex={-1} lang={lang} dir={rtl ? "rtl" : "ltr"} data-testid="tour-popover" data-anchored={pos ? "true" : "false"} style={pos ? { top: pos.top, left: pos.left, width: pos.width, right: "auto", bottom: "auto" } : undefined} onKeyDown={onKey}>
        <h2 id={titleId}>{step.title[lang]}</h2>
        <p id={bodyId}>{step.body[lang]}</p>
        <p className="tour-counter" role="status" aria-live="polite" data-testid="tour-counter">{t("tour.step", { n: String(index + 1), total: String(steps.length) })}</p>
        <div className="tour-actions">
          <button type="button" onClick={back} disabled={index === 0}>{t("tour.back")}</button>
          <button type="button" className="primary" onClick={next}>{last ? t("tour.finish") : t("tour.next")}</button>
          <button type="button" className="ghost" onClick={() => end()}>{t("tour.close")}</button>
        </div>
      </div>
    </>
  );
}
