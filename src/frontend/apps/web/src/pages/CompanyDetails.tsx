import { Tabs, useI18n } from "@hasm/ui";
import { useCallback, useState } from "react";
import { useAuth } from "../auth";
import { PageHeader } from "../components";
import { useReportUnsaved } from "../unsaved";
import { navigate, useRoute } from "../router";
import { ProfilePage } from "./Profile";
import { SettingsPage } from "./Settings";

export const DETAILS_PATH = "/company/details";
export const GENERAL_PATH = "/company/details/general";
type Tab = "profile" | "settings";

/**
 * Company Details & Settings: the former Company Profile and Company Settings pages as two sections of one page. Nothing about them is
 * merged: each section keeps its own permission (profile.view / settings.view), its own revision and optimistic-concurrency handling, its own
 * validation and its own Save. Both sections stay mounted while the other is shown (the inactive one is only hidden), so switching tabs never
 * discards unsaved edits. A user who may see only one section sees only that section (no tabs).
 */
export function CompanyDetailsPage() {
  const { t } = useI18n();
  const auth = useAuth();
  const route = useRoute();
  const canProfile = auth.can("company.profile.view");
  const canSettings = auth.can("company.settings.view");
  const wanted: Tab = route === GENERAL_PATH ? "settings" : "profile";
  const active: Tab = wanted === "settings" ? (canSettings ? "settings" : "profile") : (canProfile ? "profile" : "settings");
  const [dirty, setDirty] = useState({ profile: false, settings: false });
  const onProfileDirty = useCallback((d: boolean) => setDirty((s) => (s.profile === d ? s : { ...s, profile: d })), []);
  const onSettingsDirty = useCallback((d: boolean) => setDirty((s) => (s.settings === d ? s : { ...s, settings: d })), []);

  // Unsaved edits of each section are reported independently to the safeguard (navigation, Change company, Sign out, reload).
  useReportUnsaved("profile", dirty.profile, t("details.tab_details"));
  useReportUnsaved("settings", dirty.settings, t("details.tab_settings"));

  const go = (tab: string) => navigate(tab === "settings" ? GENERAL_PATH : DETAILS_PATH);
  const profile = <ProfilePage embedded onDirty={onProfileDirty} />;
  const settings = <SettingsPage embedded onDirty={onSettingsDirty} />;

  return (
    <section aria-labelledby="page-title">
      <PageHeader title={t("details.title")} description={t("details.subtitle")} />
      {canProfile && canSettings ? (
        // The shared Tabs (packages/ui): controlled by the route, both panels stay mounted (hidden + inert), keyboard focus moves synchronously in the key event.
        <Tabs label={t("details.title")} value={active} onChange={go} tabs={[
          { id: "profile", label: t("details.tab_details"), dirty: dirty.profile, content: profile },
          { id: "settings", label: t("details.tab_settings"), dirty: dirty.settings, content: settings },
        ]} />
      ) : canProfile ? (
        <div className="tab-panel">{profile}</div>
      ) : canSettings ? (
        <div className="tab-panel">{settings}</div>
      ) : null}
    </section>
  );
}
