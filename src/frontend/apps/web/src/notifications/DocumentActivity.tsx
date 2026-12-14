import { ApiError, type ActivitySource, type DocumentActivity as Activity } from "@hasm/api-client";
import { useI18n } from "@hasm/ui";
import { useEffect, useState } from "react";
import { useAuth } from "../auth";
import { Banner, Loading } from "../components";
import { navigate } from "../router";
import { InboxActor, InboxTime, useInboxNames } from "./NotificationCenter";

export function isDocumentUnavailable(error: unknown) {
  return error instanceof ApiError && (error.status === 403 || error.status === 404);
}

export function LinkedDocumentUnavailable({ base }: { base: string }) {
  const { t } = useI18n();
  return <section><Banner kind="error" testId="nc-document-unavailable">{t("nc.missing")}</Banner>
    <button type="button" onClick={() => navigate(base)}>{t("nc.back")}</button></section>;
}

/** Flag a newer revision of the document already loaded by this editor. No extra reads. */
export function useHistoryActivity(document: { id: string; revision: number } | null, selected: boolean) {
  const { t } = useI18n();
  const id = document?.id;
  const revision = document?.revision;
  const [seen, setSeen] = useState<{ id: string; revision: number }>();
  useEffect(() => {
    if (id === undefined || revision === undefined) {
      setSeen(undefined);
    } else {
      setSeen((previous) => selected || previous?.id !== id ? { id, revision } : previous);
    }
  }, [id, revision, selected]);
  const label = !selected && seen?.id === id && revision !== undefined && seen && revision > seen.revision
    ? t("nc.new_activity") : undefined;
  function acknowledgeOwnChange(saved: { id: string; revision: number }) {
    setSeen((previous) => previous?.id === saved.id && previous.revision === saved.revision - 1
      ? saved : previous);
  }
  return { label, acknowledgeOwnChange };
}

export function DocumentActivity({ source, id, revision, active }: { source: ActivitySource; id: string; revision: number; active: boolean }) {
  const { t } = useI18n();
  const { api, handleError, locked } = useAuth();
  const [open, setOpen] = useState(false);
  const [attempt, retry] = useState(0);
  const [result, setResult] = useState<{ key: string; activity?: Activity }>();
  const key = `${source}|${id}|${revision}|${attempt}`;
  useEffect(() => {
    if (!active || !open || locked) return;
    const controller = new AbortController();
    void api.documentActivity(source, id, controller.signal).then((activity) => {
      if (!controller.signal.aborted) setResult({ key, activity });
    }).catch((error: unknown) => {
      if (!controller.signal.aborted && !handleError(error)) setResult({ key });
    });
    return () => controller.abort();
  }, [active, api, handleError, id, key, locked, open, source]);
  const current = result?.key === key ? result : undefined;
  const activity = current?.activity;
  const names = useInboxNames(active && !!activity && (activity.decisions.length > 0 || activity.events.some((event) => !!event.actor)));
  const eventLabel = (kind: string) => {
    const key = `nc.event.${kind}`;
    return t(key) === key ? t("nc.event.other") : t(key);
  };

  return <details className="card nc-activity" data-testid="nc-activity" onToggle={(event) => {
    const opened = event.currentTarget.open;
    setOpen(opened);
    if (!opened) setResult(undefined);
  }}>
    <summary>{t("nc.activity")}</summary>
    {open && !current && <Loading />}
    {open && !!current && !activity && <Banner kind="warning">{t("nc.missing")} <button type="button" onClick={() => retry((n) => n + 1)}>{t("retry")}</button></Banner>}
    {open && !!current && !!activity && <>
      {activity.plan.length > 0 && <><h3>{t("nc.plan")}</h3>
        <ol>{activity.plan.map((stage) => <li key={stage.stage}>{t("nc.stage", { n: stage.stage })} · {t("nc.progress", { approved: stage.approved, required: stage.required })}</li>)}</ol>
      </>}
      {activity.decisions.length > 0 && <><h3>{t("nc.decisions")}</h3>
        <ol>{activity.decisions.map((decision, index) => <li key={index}>
          <InboxTime utc={decision.atUtc} /> · {t(decision.approved ? "nc.approved" : "nc.rejected")} · <InboxActor id={decision.approver} name={names.get(decision.approver)} />
          {decision.stage != null && <> · {t("nc.stage", { n: decision.stage })}</>}
          {decision.comment && <p><bdi>{decision.comment}</bdi></p>}
        </li>)}</ol>
      </>}
      <h3>{t("nc.history")}</h3>
      {activity.events.length === 0 ? <p>{t("nc.empty")}</p> : <ol>{activity.events.map((event, index) => <li key={index}>
        <InboxTime utc={event.atUtc} /> · {eventLabel(event.kind)}{event.actor && <> · <InboxActor id={event.actor} name={names.get(event.actor)} /></>}
        {event.note && <p><bdi>{event.note}</bdi></p>}
      </li>)}</ol>}
    </>}
  </details>;
}
