import { I18nProvider } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { FlowModePolicyPage } from "./pages/FlowModePolicy";
import { UnsavedProvider } from "./unsaved";

/** Mutation-proof: a different USER of the SAME company (the company never becomes null in between) must get a new screen instance, so nothing typed by the first user survives. */
const state = { userId: "u1" };
vi.mock("./auth", async (orig) => ({ ...(await orig<object>()),
  useAuth: () => ({
    user: { id: state.userId }, companyId: "c1", can: () => true, attachUnsaved: () => undefined, handleError: () => false,
    api: { listFlowModePolicies: async () => [], listFlowModeDrafts: async () => [] },
  }),
}));

vi.mock("./useDisplayFormat", () => ({ useDisplayFormat: () => ({ format: { dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: null }, settings: null }) }));

describe("flow mode policy screen: user switch within one company", () => {
  it("drops the previous user's unsaved input when only the user id changes", async () => {
    const ui = () => <I18nProvider catalog={catalog}><UnsavedProvider><FlowModePolicyPage /></UnsavedProvider></I18nProvider>;
    const { rerender } = render(ui());
    await userEvent.click(await screen.findByTestId("fm-new"));
    await userEvent.type(screen.getByTestId("fm-reason"), "سري للمستخدم الأول");
    state.userId = "u2";
    rerender(ui());
    await screen.findByTestId("fm-new");
    expect(screen.queryByDisplayValue("سري للمستخدم الأول")).toBeNull();
    expect(screen.queryByTestId("fm-form")).toBeNull();
  });
});
