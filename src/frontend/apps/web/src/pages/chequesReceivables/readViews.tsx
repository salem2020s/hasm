import { ApiError, type Branch } from "@hasm/api-client";
import { PREFERENCE_KEYS, SearchPicker, useI18n, usePreferenceStore, usePreferenceVersion, type DataTableColumn } from "@hasm/ui";
import { useCallback, useEffect, useRef, useState, type FormEvent, type ReactNode } from "react";
import { useAuth } from "../../auth";
import { ErrorState, Field, errorText, fieldErrors } from "../../components";
import { formatDateOnly } from "../../format";
import { localName } from "../../ledgerCommon";
import { useDisplayFormat } from "../../useDisplayFormat";

const REPORT_TABS = {
  cheques: ["register", "due_soon"],
  receivables: ["open_items", "ageing"],
} as const;

type ReportScreen = keyof typeof REPORT_TABS;
function reportTabs(raw: unknown): Partial<Record<ReportScreen, string>> {
  if (!raw || typeof raw !== "object" || Array.isArray(raw)) return {};
  const data = raw as Record<string, unknown>;
  return Object.fromEntries((Object.keys(REPORT_TABS) as ReportScreen[])
    .filter((screen) => (REPORT_TABS[screen] as readonly unknown[]).includes(data[screen]))
    .map((screen) => [screen, data[screen] as string]));
}

/** Opt-in read-only report preference. Call only for a normal screen visit; a route can
 * choose its own active tab without writing over this preference. */
export function useRememberedReportTab<S extends ReportScreen>(screen: S) {
  type Id = (typeof REPORT_TABS)[S][number];
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const load = () => (reportTabs(store?.get(PREFERENCE_KEYS.reportTabs))[screen] ?? REPORT_TABS[screen][0]) as Id;
  const [selected, setSelected] = useState(load);
  useEffect(() => {
    setSelected((reportTabs(store?.get(PREFERENCE_KEYS.reportTabs))[screen] ?? REPORT_TABS[screen][0]) as Id);
  }, [screen, store, version]);
  const choose = (id: string) => {
    if (!(REPORT_TABS[screen] as readonly string[]).includes(id)) return;
    setSelected(id as Id);
    const previous = reportTabs(store?.get(PREFERENCE_KEYS.reportTabs));
    store?.set(PREFERENCE_KEYS.reportTabs, { ...previous, [screen]: id });
  };
  return [selected, choose] as const;
}

export interface EntityFilters { branchId: string; partyId: string }
export const maxReadOffset = 100_000;
export const noEntities: EntityFilters = { branchId: "", partyId: "" };

type ReadResult<T> = { request: () => Promise<T>; result: T; error?: never } | { request: () => Promise<T>; result?: never; error: unknown };

export function useReadView<T>(request: () => Promise<T>, enabled: boolean) {
  const { handleError } = useAuth();
  const [delivery, setDelivery] = useState<ReadResult<T>>();
  const [attempt, setAttempt] = useState(0);
  const retry = useCallback(() => { setDelivery(undefined); setAttempt((value) => value + 1); }, []);
  const reportError = useRef(handleError);
  reportError.current = handleError;
  useEffect(() => {
    if (!enabled) { setDelivery(undefined); return; }
    let live = true;
    void request().then(
      (result) => { if (live) setDelivery({ request, result }); },
      (error: unknown) => {
        if (!live) return;
        reportError.current(error);
        setDelivery({ request, error });
      },
    );
    return () => { live = false; };
  }, [request, enabled, attempt]);

  const current = delivery?.request === request ? delivery : undefined;
  return { data: current?.result, previous: current ? current.result : delivery?.result, error: current?.error, loading: enabled && !current, retry };
}

export function ReadError({ error, retry }: { error: unknown; retry: () => void }) {
  const { t } = useI18n();
  const key = error instanceof ApiError ? `cr.error.${error.code}` : "";
  const translated = key ? t(key) : "";
  return <ErrorState title={t("cr.read_failed")} message={translated && translated !== key ? translated : errorText(t, error)} onRetry={retry} />;
}

export function readFieldErrors(t: (key: string) => string, error: unknown) {
  const fields = fieldErrors(t, error, "cr");
  if (error instanceof ApiError && (error.code === "ageing_buckets_invalid" || error.details.fields?.some(({ code }) => code === "ageing_buckets_invalid"))) fields.buckets = t("cr.error.ageing_buckets_invalid");
  return fields;
}

export function ReadFilters({ compact, label, submitLabel, clearLabel, onSubmit, onClear, children }: {
  compact?: boolean;
  label: string;
  submitLabel?: string;
  clearLabel?: string;
  onSubmit: () => void;
  onClear: () => void;
  children: ReactNode;
}) {
  const { t } = useI18n();
  function submit(event: FormEvent) { event.preventDefault(); onSubmit(); }
  return <form className={compact ? "report-filters report-filters-compact" : "report-filters"} aria-label={label} onSubmit={submit} noValidate>
    <div className="field-row">{children}</div>
    <div className="actions">
      <button type="submit" className="primary">{submitLabel ?? t("cr.apply")}</button>
      <button type="button" className="ghost" onClick={onClear}>{clearLabel ?? t("cr.clear")}</button>
    </div>
  </form>;
}

export function useReadLookups(permission: string) {
  const { api, companyId, can, canAny, canOnBranch } = useAuth();
  const { locale } = useI18n();
  const { format } = useDisplayFormat();
  const mayReadBranches = canAny("company.branches.view");
  const mayReadParties = can("company.parties.view");
  const [branchList, setBranchList] = useState<{ companyId: string | null; items: Branch[] }>();
  const [partyNames, setPartyNames] = useState(() => new Map<string, string>());

  useEffect(() => {
    if (!mayReadBranches) return;
    let live = true;
    void api.listBranches().then(
      ({ branches }) => { if (live) setBranchList({ companyId, items: branches }); },
      () => { if (live) setBranchList({ companyId, items: [] }); },
    );
    return () => { live = false; };
  }, [api, companyId, mayReadBranches]);

  const branches = mayReadBranches && branchList?.companyId === companyId
    ? branchList.items.filter(({ id }) => canOnBranch(permission, id)) : [];
  const branchLabel = (b: Branch) => `${b.code} — ${localName(b, locale)}`;
  const branchName = (id: string) => {
    const branch = branches.find((b) => b.id === id);
    return branch ? branchLabel(branch) : id;
  };
  const partyName = (id: string | null) => id ? (mayReadParties ? partyNames.get(`${companyId}:${id}`) : undefined) ?? id : "—";

  const loadParties = async (search: string) => {
    const { parties, total } = await api.listParties({ search, offset: 0, limit: 25 });
    setPartyNames((known) => new Map([...known, ...parties.map(({ id, displayName }) => [`${companyId}:${id}`, displayName] as const)]));
    return { items: parties, total };
  };

  return {
    branches, branchLabel, branchName, partyName, mayReadParties, loadParties, companyId, format,
    date: (value: string | null) => value ? formatDateOnly(value, format) : "—",
  };
}

export type ReadLookups = ReturnType<typeof useReadLookups>;

export function EntityFields({ id, value, lookups, onChange, errors, withParty = true }: {
  id: string;
  value: EntityFilters;
  lookups: ReadLookups;
  onChange: (value: EntityFilters) => void;
  errors: Record<string, string>;
  withParty?: boolean;
}) {
  const { t } = useI18n();
  return <>
    {lookups.branches.length > 0 && <Field id={`${id}-branch`} size="M" label={t("cr.branch")} error={errors.branchId}>
      {(aria) => <select {...aria} value={value.branchId} onChange={(event) => onChange({ ...value, branchId: event.target.value })}>
        <option value="">{t("cr.all")}</option>
        {lookups.branches.map((branch) => <option key={branch.id} value={branch.id}>{lookups.branchLabel(branch)}</option>)}
      </select>}
    </Field>}
    {withParty && lookups.mayReadParties && <Field id={`${id}-party`} size="L" label={t("cr.party")} error={errors.partyId}>
      {(aria) => <SearchPicker id={aria.id} label={t("cr.party")} describedBy={aria["aria-describedby"]} invalid={aria["aria-invalid"]}
        value={value.partyId} onChange={(partyId) => onChange({ ...value, partyId })} load={lookups.loadParties} reloadKey={lookups.companyId ?? ""}
        getId={(party) => party.id} getLabel={(party) => `${party.code} — ${party.displayName}`} noneLabel={t("cr.all")} />}
    </Field>}
  </>;
}

export function readColumns(t: (key: string) => string, keys: readonly string[], numeric: readonly string[] = []): DataTableColumn[] {
  return keys.map((key) => ({ key, header: t(`cr.${key}`), numeric: numeric.includes(key) }));
}
