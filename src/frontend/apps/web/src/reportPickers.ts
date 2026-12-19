import type { Account, Branch, CostCenter } from "@hasm/api-client";
import type { ComboboxOption } from "@hasm/ui";
import { localName } from "./ledgerCommon";

/**
 * QA-027: option builders for the shared searchable Combobox (`@hasm/ui`) on report filters. Only the entities the existing loaders returned are offered (the server stays the
 * authority; nothing is free text). Accounts show a hierarchy hint (the parent's code and name after the name) and are searchable by code, either language's name and the parent.
 */
export function accountPickerOptions(accounts: readonly Pick<Account, "id" | "code" | "nameAr" | "nameEn" | "parentId">[], locale: string): ComboboxOption[] {
  const byId = new Map(accounts.map((a) => [a.id, a]));
  return accounts.map((a) => {
    const parent = a.parentId ? byId.get(a.parentId) : undefined;
    const name = localName(a, locale);
    return {
      value: a.id, code: a.code, label: parent ? `${name} ‹ ${parent.code} ${localName(parent, locale)}` : name,
      labelAr: a.nameAr, labelEn: a.nameEn, searchText: parent ? [parent.code, parent.nameAr ?? "", parent.nameEn ?? ""] : undefined,
    };
  });
}

export const branchPickerOptions = (branches: readonly Pick<Branch, "id" | "code" | "nameAr" | "nameEn">[], locale: string): ComboboxOption[] =>
  branches.map((b) => ({ value: b.id, code: b.code, label: localName(b, locale), labelAr: b.nameAr, labelEn: b.nameEn }));

export const costCenterPickerOptions = (centers: readonly Pick<CostCenter, "id" | "code" | "nameAr" | "nameEn">[], locale: string): ComboboxOption[] =>
  centers.map((c) => ({ value: c.id, code: c.code, label: localName(c, locale), labelAr: c.nameAr, labelEn: c.nameEn }));
