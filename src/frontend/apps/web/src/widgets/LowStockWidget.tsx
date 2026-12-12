import { ApiError, type ApiClient, type LowStockPage } from "@hasm/api-client";
import { TableViewport, useI18n } from "@hasm/ui";
import { useCallback, useEffect, useRef, useState } from "react";
import { formatQuantityText } from "../format";
import { localName } from "../ledgerCommon";
import { navigate } from "../router";
import { useDisplayFormat } from "../useDisplayFormat";

export const LOW_STOCK_LIMIT = 10;

type State = { owner: string; status: "loading" } | { owner: string; status: "error" } | { owner: string; status: "no_warehouse" } | { owner: string; status: "ok"; page: LowStockPage };

/**
 * Low-stock widget (W2-S6, D-307): the items strictly below their minimum stock level, from the existing authorized list (`GET /company/min-stock/low-stock`, warehouse-scoped on the server; nothing is computed here).
 * `owner` identifies the signed-in user and company: every answer is checked against the CURRENT owner when it arrives (a late answer of a previous user or company is dropped), and nothing is shown for another owner.
 * No polling: one read on mount (and when the owner changes) and one on the refresh button. The available quantity is null while reservations do not exist: it is shown as "not tracked", never as blank or 0.
 */
export function LowStockWidget({ api, owner, onError }: { api: Pick<ApiClient, "listLowStock">; owner: string; onError?: (e: unknown) => void }) {
  const { t, locale } = useI18n();
  const { format } = useDisplayFormat();
  const [state, setState] = useState<State>({ owner, status: "loading" });
  const current = useRef({ owner, api, onError });
  current.current = { owner, api, onError };
  const run = useRef(0);

  const load = useCallback(() => {
    const mine = current.current.owner;
    const ticket = ++run.current;
    setState({ owner: mine, status: "loading" });
    const alive = () => current.current.owner === mine && run.current === ticket;   // the token check after every await
    current.current.api.listLowStock({ limit: LOW_STOCK_LIMIT }).then(
      (page) => { if (alive()) setState({ owner: mine, status: "ok", page }); },
      (e) => {
        if (!alive()) return;
        // The permission without any visible warehouse is answered 403 by the server: that is "nothing to show", not a failure (and not a reason to end the session).
        if (e instanceof ApiError && e.status === 403 && e.code !== "mfa_enrolment_required") { setState({ owner: mine, status: "no_warehouse" }); return; }
        setState({ owner: mine, status: "error" }); try { current.current.onError?.(e); } catch { /* never breaks the panel */ } },
    );
  }, []);
  useEffect(() => { load(); return () => { run.current++; }; }, [owner, load]);

  const shown = state.owner === owner ? state : ({ owner, status: "loading" } as State);
  const n = (x: number) => <bdi dir="ltr">{formatQuantityText(x, format)}</bdi>;
  return (
    <div className="widget-lowstock" data-testid="widget-lowstock">
      <div className="widget-toolbar">
        <button type="button" className="ghost" data-testid="widget-lowstock-refresh" onClick={load}>{t("widgets.refresh")}</button>
      </div>
      {shown.status === "loading" && <p role="status" data-testid="widget-lowstock-loading">{t("widgets.loading")}</p>}
      {shown.status === "error" && <p role="alert" data-testid="widget-lowstock-error">{t("widgets.lowstock.error")}</p>}
      {shown.status === "no_warehouse" && <p data-testid="widget-lowstock-no-warehouse">{t("widgets.lowstock.no_warehouse")}</p>}
      {shown.status === "ok" && (shown.page.items.length === 0
        ? <p data-testid="widget-lowstock-empty">{t("widgets.lowstock.empty")}</p>
        : (
          <>
            <TableViewport label={t("widgets.lowstock.title")} workspaceRail={false}>
              <table className="data-table" data-testid="widget-lowstock-table" aria-label={t("widgets.lowstock.title")}>
                <thead><tr>
                  <th scope="col">{t("stock.item")}</th><th scope="col">{t("stock.warehouse")}</th><th scope="col">{t("widgets.lowstock.min")}</th>
                  <th scope="col">{t("widgets.lowstock.on_hand")}</th><th scope="col">{t("widgets.lowstock.available")}</th><th scope="col">{t("widgets.lowstock.shortfall")}</th>
                </tr></thead>
                <tbody>
                  {shown.page.items.map((r) => (
                    <tr key={`${r.itemId}:${r.warehouseId}`} data-testid={`lowstock-${r.itemCode}-${r.warehouseCode}`}>
                      <th scope="row"><bdi dir="ltr">{r.itemCode}</bdi> {localName({ nameAr: r.itemNameAr, nameEn: r.itemNameEn }, locale)}</th>
                      <td><bdi dir="ltr">{r.warehouseCode}</bdi> {localName({ nameAr: r.warehouseNameAr, nameEn: r.warehouseNameEn }, locale)}</td>
                      <td className="num">{n(r.minQuantity)} <bdi dir="ltr">{r.baseUnitCode}</bdi></td>
                      <td className="num">{n(r.onHandQuantity)} <bdi dir="ltr">{r.baseUnitCode}</bdi></td>
                      <td className="num" data-testid={`lowstock-available-${r.itemCode}-${r.warehouseCode}`}>{r.availableQuantity === null ? t("widgets.lowstock.not_tracked") : <>{n(r.availableQuantity)} <bdi dir="ltr">{r.baseUnitCode}</bdi></>}</td>
                      <td className="num">{n(r.shortfall)} <bdi dir="ltr">{r.baseUnitCode}</bdi></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </TableViewport>
            {shown.page.total > shown.page.items.length && <p data-testid="widget-lowstock-more">{t("widgets.lowstock.more", { shown: String(shown.page.items.length), total: String(shown.page.total) })} <button type="button" className="link" data-testid="widget-lowstock-open-balances" onClick={() => navigate("/inventory/stock-balances")}>{t("widgets.lowstock.open_balances")}</button></p>}
          </>
        ))}
      <p className="muted" data-testid="widget-lowstock-note">{t("widgets.lowstock.note")}</p>
    </div>
  );
}
