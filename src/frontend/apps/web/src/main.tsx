import { I18nProvider, WorkspaceLayoutProvider, useWorkspace, useWorkspaceRegion } from "@hasm/ui";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { App } from "./App";
import { catalog } from "./messages";

/** Test-build only (VITE_E2E_WORKSPACE=1 in the Playwright web server; compiled out of production builds): lets e2e show regions, since no production control exists before W1-S2. */
function E2EWorkspaceHook() {
  const ws = useWorkspace();
  useWorkspaceRegion("status", { title: "e2e status", content: <span data-e2e="status" /> });
  useWorkspaceRegion("bottom", { title: "e2e bottom", content: <p data-e2e="bottom" /> });
  (window as unknown as { __hasmWorkspace: unknown }).__hasmWorkspace = ws;
  return null;
}

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <I18nProvider catalog={catalog} defaultLocale="ar">
      <WorkspaceLayoutProvider>
        {import.meta.env.VITE_E2E_WORKSPACE === "1" && <E2EWorkspaceHook />}
        <App />
      </WorkspaceLayoutProvider>
    </I18nProvider>
  </StrictMode>,
);
