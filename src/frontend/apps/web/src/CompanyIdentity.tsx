import { useI18n } from "@hasm/ui";
import type { ReactNode } from "react";
import { useAuth, type Phase } from "./auth";

/** QA-014: what the shell may say about the active company. Each state has its own wording; an unnamed or unknown company is never shown as another text (the welcome greeting was once used in its place). */
export type CompanyIdentityState = "loading" | "none" | "selection-required" | "unnamed" | "available";

export function companyIdentityState(phase: Phase, companyId: string | null, companyName: string | null): CompanyIdentityState {
  if (phase === "loading") return "loading";
  if (phase === "needCompany") return "selection-required";
  if (!companyId) return "none";
  return companyName?.trim() ? "available" : "unnamed";
}

const FALLBACK_KEY: Record<Exclude<CompanyIdentityState, "available">, string> = {
  loading: "u19shell.companyLoading", none: "u19shell.companyNone", "selection-required": "u19shell.companySelect", unnamed: "u19shell.companyUnnamed",
};

/** The text for the active company: its real name, or the wording of the current state. */
export function useCompanyIdentity(): { state: CompanyIdentityState; text: string } {
  const { t } = useI18n();
  const { phase, companyId, companyName } = useAuth();
  const state = companyIdentityState(phase, companyId, companyName);
  return { state, text: state === "available" ? companyName! : t(FALLBACK_KEY[state]) };
}

/** The active company name (or the state text). The full name is always in the `title`; wide text is cut with an ellipsis by CSS only, never by code, so nothing misleading is stored in the DOM. */
export function CompanyIdentityText({ testId }: { testId?: string }): ReactNode {
  const { state, text } = useCompanyIdentity();
  return <span className="company-name" data-testid={testId} data-company-state={state} title={text}><bdi>{text}</bdi></span>;
}
