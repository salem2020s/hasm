import { I18nProvider, WorkspaceLayoutProvider, PreferenceStoreProvider, createLocalPreferenceStore, createServerPreferenceStore, useWorkspace, useWorkspaceRegion } from "@hasm/ui";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { App } from "./App";
import { BackendAddressGate } from "./BackendAddressGate";
import { catalog } from "./messages";

/** Test-build only (VITE_E2E_WORKSPACE=1 in the Playwright web server; compiled out of production builds): lets e2e show regions, since no production control exists before W1-S2. */
function E2EWorkspaceHook() {
  const ws = useWorkspace();
  useWorkspaceRegion("status", { title: "e2e status", content: <span data-e2e="status" /> });
  useWorkspaceRegion("bottom", { title: "e2e bottom", content: <p data-e2e="bottom" /> });
  (window as unknown as { __hasmWorkspace: unknown }).__hasmWorkspace = ws;
  return null;
}

/** Per-user preferences (W1-S6, D-296/D-297): the server store with the device-local adapter as its write-through cache and as the fallback when the server refuses or is unreachable. */
const preferences = createServerPreferenceStore(createLocalPreferenceStore());

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <I18nProvider catalog={catalog} defaultLocale="ar">
      <PreferenceStoreProvider store={preferences}>
        <WorkspaceLayoutProvider preferences={preferences}>
          {import.meta.env.VITE_E2E_WORKSPACE === "1" && <E2EWorkspaceHook />}
          <BackendAddressGate><App /></BackendAddressGate>
        </WorkspaceLayoutProvider>
      </PreferenceStoreProvider>
    </I18nProvider>
  </StrictMode>,
);
