import { useEffect, useRef } from "react";
import { useI18n, contentLanguageOf } from "@hasm/ui";
import { useReadOnlyAuth } from "../readOnlyAuth";
import { navigate, useRoute } from "../router";
import { ASSISTANCE, getAssistance, pageIdForRoute, resolveLinks, resolveTerms, text, type ContentLang, type PageAssistance } from "./index";

/**
 * Learning Mode panel (W3-S2). Lazy-loaded (see LearningMode.tsx), offline, read-only: it only renders the bundled content of the current page.
 * Single view, so no Tabs (Tabs arrive with the second tab of the secondary region). Content is plain text: no HTML injection.
 */
const group = (s: string) => { const [i = "", f] = s.split("."); const g = i.replace(/\B(?=(\d{3})+(?!\d))/g, ","); return f === undefined ? g : `${g}.${f}`; };

function List({ items }: { items: readonly string[] }) {
  return <ul>{items.map((s, i) => <li key={i}>{s}</li>)}</ul>;
}

function Entry({ a, lang }: { a: PageAssistance; lang: ContentLang }) {
  const { t } = useI18n();
  const auth = useReadOnlyAuth();
  const links = resolveLinks(a);
  const terms = resolveTerms(a);
  const ex = a.example;
  const section = (key: string, body: React.ReactNode) => (
    <section className="learning-section" data-testid={`learning-${key}`}><h3>{t(`learning.${key}`)}</h3>{body}</section>
  );
  return (
    <>
      <div className="learning-section">
        <p data-testid="learning-what">{text(a.what, lang)}</p>
        <p data-testid="learning-why">{text(a.why, lang)}</p>
        <p data-testid="learning-when">{text(a.when, lang)}</p>
      </div>
      {section("how", <ol>{text(a.how, lang).map((s, i) => <li key={i}>{s}</li>)}</ol>)}
      {section("example", (
        <>
          <p><strong>{text(ex.title, lang)}</strong></p>
          <p>{text(ex.story, lang)}</p>
          {ex.lines && (
            <table className="learning-example">
              <thead><tr><th scope="col">{t("learning.account")}</th><th scope="col">{t("learning.debit")}</th><th scope="col">{t("learning.credit")}</th></tr></thead>
              <tbody>
                {ex.lines.map((l, i) => (
                  <tr key={i}><td>{text(l.account, lang)}</td><td dir="ltr">{l.debit ? group(l.debit) : ""}</td><td dir="ltr">{l.credit ? group(l.credit) : ""}</td></tr>
                ))}
              </tbody>
            </table>
          )}
          {ex.currency && <p className="learning-note">{t("learning.currency", { code: ex.currency })}</p>}
          {ex.effect && <p>{text(ex.effect, lang)}</p>}
        </>
      ))}
      {section("mistakes", <List items={text(a.mistakes, lang)} />)}
      {section("tips", <List items={text(a.tips, lang)} />)}
      {a.details && (
        <details className="learning-details" data-testid="learning-details">
          <summary>{t("learning.details")}</summary>
          {text(a.details, lang).map((p, i) => <p key={i}>{p}</p>)}
        </details>
      )}
      {terms.length > 0 && section("terms", <dl>{terms.map((g) => <div key={g.id}><dt>{text(g.term, lang)}</dt><dd>{text(g.definition, lang)}</dd></div>)}</dl>)}
      {links.length > 0 && section("related", (
        <ul>
          {links.map((l) => {
            const label = l.label ? text(l.label, lang) : l.pageId;
            // A link is rendered only when the user holds the target page's permission; otherwise plain text. The server authorizes the page regardless.
            const allowed = l.anyScope ? auth.canAny(l.permission) || auth.can(l.permission) : auth.can(l.permission);
            return <li key={l.pageId}>{allowed
              ? <a href={`#${l.route}`} data-testid={`learning-link-${l.pageId}`} onClick={(e) => { e.preventDefault(); navigate(l.route); }}>{label}</a>
              : <span data-testid={`learning-nolink-${l.pageId}`}>{label}</span>}</li>;
          })}
        </ul>
      ))}
    </>
  );
}

export default function LearningPanel() {
  const { t, locale } = useI18n();
  const route = useRoute();
  const lang: ContentLang = contentLanguageOf(locale) === "en" ? "en" : "ar";
  const pageId = pageIdForRoute(route);
  // A registered entry that is not available is "unavailable"; a page without any entry has "no content yet".
  const unavailable = !!pageId && ASSISTANCE.some((x) => x.pageId === pageId);
  const a = pageId ? getAssistance(pageId) : undefined;
  const root = useRef<HTMLDivElement>(null);
  // Following the page starts at the top of the new content (the region body scrolls independently of the page).
  useEffect(() => { (root.current?.closest(".workspace-region-body") as HTMLElement | null)?.scrollTo?.(0, 0); }, [pageId]);
  return (
    <div ref={root} className="learning-panel" data-testid="learning-panel" data-page-id={pageId ?? ""} lang={lang} dir={lang === "ar" ? "rtl" : "ltr"}>
      {a ? <Entry a={a} lang={lang} />
        : <p className="learning-empty" data-testid="learning-empty">{unavailable ? t("learning.unavailable") : t("learning.none")}</p>}
    </div>
  );
}
