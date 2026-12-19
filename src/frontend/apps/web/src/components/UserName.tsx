import { useI18n } from "@hasm/ui";
import { useAuth } from "../auth";
import { useInboxNames } from "../notifications/NotificationCenter";

/**
 * QA-020: a human-readable user name for history displays. Names come from the existing member-name read (company-wide access.members.view); the signed-in user is always known.
 * The identifier stays in a data attribute only (never shown); an unknown, deleted or not permitted user gets a localized neutral label instead of a raw id.
 */
export function useUserNames(needed: boolean): ReadonlyMap<string, string> {
  return useInboxNames(needed);
}

export function UserName({ id, names }: { id: string | null | undefined; names: ReadonlyMap<string, string> }) {
  const { t } = useI18n();
  const { user } = useAuth();
  if (!id) return <>—</>;
  const name = user?.id === id ? user.displayName : names.get(id);
  return <bdi data-user-id={id}>{name || t("u19acct.user_unavailable")}</bdi>;
}
