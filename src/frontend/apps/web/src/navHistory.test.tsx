import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it } from "vitest";
import { BackButton, previousRoute, recordRoute, resetRouteHistory } from "./navHistory";
import { ui19RepEn, ui19RepAr } from "./messages.ui19.rep";
import { I18nProvider } from "@hasm/ui";
import { render } from "@testing-library/react";
import { catalog } from "./messages";

describe("QA-034 shared Back", () => {
  beforeEach(() => { resetRouteHistory(); window.location.hash = "#/x"; });
  it("returns to the nearest earlier DIFFERENT screen with its query, ignoring same-path query changes", () => {
    recordRoute("/accounting/report-center");
    recordRoute("/accounting/reports?tab=tb");
    recordRoute("/accounting/reports?tab=gl");
    expect(previousRoute("/accounting/reports?tab=gl")).toBe("/accounting/report-center");
  });
  it("returning to an earlier entry trims the later ones; no caller gives null", () => {
    expect(previousRoute("/a")).toBeNull();
    recordRoute("/a"); recordRoute("/b?x=1"); recordRoute("/a");
    expect(previousRoute("/a")).toBeNull();
    expect(previousRoute("/b?x=1")).toBe("/a");
  });
  it("button label is Back / رجوع and navigates to the caller, else the fallback", async () => {
    recordRoute("/caller?kind=balance-sheet"); recordRoute("/child");
    window.location.hash = "#/child";
    render(<I18nProvider catalog={catalog} defaultLocale="en"><BackButton fallback="/home" /></I18nProvider>);
    expect(screen.getByRole("button", { name: ui19RepEn["u19rep.back"]! })).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("nav-back"));
    expect(window.location.hash).toBe("#/caller?kind=balance-sheet");
    resetRouteHistory();
    await userEvent.click(screen.getByTestId("nav-back"));
    expect(window.location.hash).toBe("#/home");
    expect(ui19RepAr["u19rep.back"]).toBe("رجوع");
  });
});
