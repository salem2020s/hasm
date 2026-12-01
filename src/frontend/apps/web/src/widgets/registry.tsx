import type { ApiClient } from "@hasm/api-client";
import type { ReactNode } from "react";
import { LowStockWidget } from "./LowStockWidget";

/** What a widget needs from the signed-in session (the owner key identifies user and company). */
export interface WidgetEnv { api: ApiClient; owner: string; onError: (e: unknown) => void }
/** A widget of the framework (W2-S6): rendered only when `allowed` holds for the user's permissions; the data comes only from an existing authorized service. */
export interface WidgetDef {
  id: string;
  titleKey: string;
  allowed: (canAny: (permission: string) => boolean) => boolean;
  render: (env: WidgetEnv) => ReactNode;
}

/** The widgets available today. Others (recent transactions, pending approvals, P&L summary, calendar) are added by later slices on this same registry. */
export const WIDGETS: readonly WidgetDef[] = [
  { id: "low-stock", titleKey: "widgets.lowstock.title", allowed: (can) => can("company.stockbalance.view"), render: (env) => <LowStockWidget api={env.api} owner={env.owner} onError={env.onError} /> },
];
