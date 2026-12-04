import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

/** Test helper (R5-1a): the header's user group is one menu; open it and choose an entry by its stable test id. */
export async function chooseAccountItem(testId: "nav-notes" | "nav-security" | "nav-logout"): Promise<void> {
  await userEvent.click(await screen.findByTestId("user-menu-button"));
  await userEvent.click(await screen.findByTestId(testId));
}
