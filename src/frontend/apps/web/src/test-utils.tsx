import { ApiError, type ApiClient } from "@hasm/api-client";
import { I18nProvider, PreferenceStoreProvider, type PreferenceStore } from "@hasm/ui";
import { render } from "@testing-library/react";
import { vi } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";

export const ALL_PERMISSIONS = [
  "company.profile.view", "company.profile.update", "company.settings.view", "company.settings.update",
  "company.currencies.view", "company.currencies.update", "company.config.view",
];

export const USER = { id: "u1", login: "amal", displayName: "Amal", isIdentityAdministrator: false };

export function fakeClient(overrides: Partial<Record<keyof ApiClient, unknown>> = {}, permissions: string[] = ALL_PERMISSIONS): ApiClient {
  const base = {
    getHealth: vi.fn().mockResolvedValue({ status: "healthy", service: "hasm-api", version: "1" }),
    getReadiness: vi.fn().mockResolvedValue("ready"),
    inboxSummary: vi.fn().mockResolvedValue({ status: 200, etag: null, summary: {
      companyId: "c1", approvals: { total: 0, unread: 0 }, myRequests: { total: 0, unread: 0 }, alerts: { total: 0, unread: 0 },
      unread: 0, alertsDigest: "0".repeat(32), seenAtUtc: null, muted: [], unavailable: [], truncated: [],
    } }),
    subscribeInboxDecisions: vi.fn().mockReturnValue(() => {}),

    login: vi.fn().mockResolvedValue({ user: USER }),
    logout: vi.fn().mockResolvedValue(undefined),
    status: vi.fn().mockResolvedValue({ authenticated: false }),
    listCompanies: vi.fn().mockResolvedValue({ companies: [{ id: "c1", nameAr: "شركة الأمل", nameEn: "Amal Co" }] }),
    selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }),
    clearCompany: vi.fn().mockResolvedValue(undefined),
    accessMe: vi.fn().mockResolvedValue({ companyId: "c1", grants: [{ roleId: "r", scope: "company", scopeId: null, permissions }] }),
    getProfile: vi.fn().mockResolvedValue({ profile: null, revision: 0, updatedAtUtc: null, projection: "none" }),
    putProfile: vi.fn(),
    syncDisplayName: vi.fn(),
    getSettings: vi.fn().mockResolvedValue({
      settings: { defaultLanguage: "ar", dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: null },
      revision: 0, exists: false, setupComplete: false, updatedAtUtc: null,
      options: { languages: ["ar", "en"], dateFormats: ["yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy"], numeralSystems: ["latin", "arabic-indic"] },
    }),
    putSettings: vi.fn(),
    getCurrencies: vi.fn().mockResolvedValue({
      currencies: [], baseCurrency: null, baseCurrencySelected: false,
      baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: ["general_ledger"] },
    }),
    getCurrencyReference: vi.fn().mockResolvedValue({
      currencies: [
        { code: "SAR", numericCode: "682", nameEn: "Saudi Riyal", minorUnits: 2, active: true, datasetVersion: 1 },
        { code: "USD", numericCode: "840", nameEn: "US Dollar", minorUnits: 2, active: true, datasetVersion: 1 },
      ],
    }),
    setCurrency: vi.fn(),
    getHistory: vi.fn().mockResolvedValue({ entries: [] }),
    getEntitlements: vi.fn().mockResolvedValue({ edition: "trial", restrictions: [{ key: "multi_currency", limit: 1, enforced: true, note: "" }] }),
    listBranches: vi.fn().mockResolvedValue({ branches: [], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
    getBranch: vi.fn(),
    createBranch: vi.fn(),
    updateBranch: vi.fn(),
    deactivateBranch: vi.fn(),
    activateBranch: vi.fn(),
    makeMainBranch: vi.fn(),
    listWarehouses: vi.fn().mockResolvedValue({ warehouses: [], branches: [], limit: null, everCreated: null, can: { create: false, activate: false, update: [] } }),
    getWarehouse: vi.fn(),
    createWarehouse: vi.fn(),
    updateWarehouse: vi.fn(),
    deactivateWarehouse: vi.fn(),
    activateWarehouse: vi.fn(),
    listFiscalYears: vi.fn().mockResolvedValue({ years: [], today: "2026-11-09", closeChecksImplemented: false, can: { create: false, closeYear: false, softClose: false, reopen: false, finalClose: false, requestReopen: false, approveReopen: false, viewRequests: false } }),
    getFiscalYear: vi.fn(),
    createFiscalYear: vi.fn(),
    closeFiscalYear: vi.fn(),
    softCloseFiscalPeriod: vi.fn(),
    reopenFiscalPeriod: vi.fn(),
    finalCloseFiscalPeriod: vi.fn(),
    listFiscalReopenRequests: vi.fn().mockResolvedValue({ requests: [] }),
    requestFiscalPeriodReopen: vi.fn(),
    requestFiscalYearReopen: vi.fn(),
    approveFiscalReopen: vi.fn(),
    denyFiscalReopen: vi.fn(),
    cancelFiscalReopen: vi.fn(),
    listAccounts: vi.fn().mockResolvedValue({ accounts: [], settings: { segmentWidth: 2, autoCodes: true, revision: 0, configured: false }, templates: [], usageChecksImplemented: false, can: { create: false, update: false, activate: false, recode: false, restructure: false, configure: false } }),
    getAccount: vi.fn(),
    createAccount: vi.fn(),
    updateAccount: vi.fn(),
    recodeAccount: vi.fn(),
    moveAccount: vi.fn(),
    deactivateAccount: vi.fn(),
    activateAccount: vi.fn(),
    putChartSettings: vi.fn(),
    applyChartTemplate: vi.fn(),
    // Phase 3.8B-3: an issue document whose lines are covered by the stock has no negative-stock exception (the panel shows nothing)
    getNegativeException: vi.fn().mockResolvedValue({ canApprove: false, exception: { enabled: false, requireSecondApprover: false, approvalsRequired: 1, validApprovals: 0, posted: false, approvals: [],
      plan: { documentId: "d1", documentRevision: 1, documentDate: "2026-03-10", needed: false, accountingVersionId: null, obligationAccountId: null, varianceAccountId: null, counterAccountId: null, problems: [], hash: "", lines: [] } } }),
  };
  return { ...base, ...overrides } as unknown as ApiClient;
}

/** A client whose session is already established with a selected company. */
export const signedIn = (overrides: Partial<Record<keyof ApiClient, unknown>> = {}, permissions?: string[]) =>
  fakeClient({ status: vi.fn().mockResolvedValue({ authenticated: true, user: USER }), ...overrides }, permissions);

export const renderApp = (client: ApiClient, preferences?: PreferenceStore) => {
  const app = <I18nProvider catalog={catalog}><App client={client} /></I18nProvider>;
  return render(preferences ? <PreferenceStoreProvider store={preferences}>{app}</PreferenceStoreProvider> : app);
};

export const apiError = (status: number, code: string, details: ConstructorParameters<typeof ApiError>[2] = {}) => new ApiError(status, code, details);

/** Picks an option of a shared Combobox (QA-08) the way a user does: focus, type letters or a code, Enter. */
export async function chooseOption(box: HTMLElement, text: string): Promise<void> {
  const { default: userEvent } = await import("@testing-library/user-event");
  await userEvent.click(box);
  await userEvent.clear(box);
  await userEvent.type(box, `${text}{Enter}`);
}
