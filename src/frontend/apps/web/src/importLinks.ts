/**
 * Contextual import actions (Revision 5, slice R5-B1). A screen that owns one of the five registered import adapters offers "Import from a file" and navigates to the ONE shared import screen with the adapter
 * preselected through a safe deep link. The link carries only the adapter code: the import screen accepts it solely when the server lists that adapter as usable for the signed-in user (adapter business
 * permission AND import permission), otherwise the link is ignored. It is a convenience, never an authorization, and starts no upload by itself.
 */
export const IMPORT_ADAPTERS = ["chart-of-accounts", "parties", "inventory-units", "inventory-groups", "inventory-items"] as const;
export type ImportAdapterCode = (typeof IMPORT_ADAPTERS)[number];

export const importPath = (adapter: ImportAdapterCode): string => `/company/imports?adapter=${encodeURIComponent(adapter)}`;

/** The adapter code requested by a deep link, or null when absent or not one of the registered adapters (the caller still checks it against the adapters the server allows). */
export function requestedAdapter(search: URLSearchParams): ImportAdapterCode | null {
  const v = search.get("adapter");
  return (IMPORT_ADAPTERS as readonly string[]).includes(v ?? "") ? (v as ImportAdapterCode) : null;
}

/** Saved batches can be resumed from a bookmark. The server authorizes the batch in the current company. */
export function importBatchPath(id: string | null, adapter: ImportAdapterCode | null): string {
  const params = new URLSearchParams();
  if (adapter) params.set("adapter", adapter);
  if (id) params.set("batch", id);
  return `/company/imports${params.size ? `?${params}` : ""}`;
}

export function requestedImportBatch(search: URLSearchParams): string | null {
  const id = search.get("batch");
  return id && /^[a-z0-9-]{1,64}$/i.test(id) ? id : null;
}
