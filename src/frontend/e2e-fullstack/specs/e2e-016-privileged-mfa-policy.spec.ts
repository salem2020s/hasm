import { approvedAccessChange, E, expect, go, openEnglish, signedInContext, state, test } from "../support";

// The offline broker returns an approval ID for this disposable run. Keep it out of trace artifacts.
test.use({ trace: "off" });

test("an MFA downgrade preserves the edit after refusal and consumes an independent approval", async ({ context, page }) => {
  await signedInContext(context);
  const url = `${state.apiUrl}/api/v1/access/mfa-policy`;
  const initial = await context.request.get(url);
  expect(initial.status()).toBe(200);
  const policy = await initial.json() as { policy: string; revision: number };
  expect(policy.policy).toBe("off");
  const raise = await context.request.put(url, {
    headers: { "x-hasm-request": "1", "if-match": `"${policy.revision}"` },
    data: { policy: "all", roleIds: [] },
  });
  expect(raise.status()).toBe(200);
  const { revision } = await raise.json() as { revision: number };

  await openEnglish(page);
  await go(page, "#/company/mfa-policy");
  const off = page.getByTestId("mfapolicy-kind-off").getByRole("radio");
  const save = page.getByTestId("mfapolicy-save");
  await off.check();
  await save.click();
  await expect(page.getByTestId("mfapolicy-error")).toHaveText(E("error.approval_required"));
  await expect(off).toBeChecked();
  const refused = await context.request.get(url);
  expect(await refused.json()).toMatchObject({ policy: "all", revision });

  const approvalId = await approvedAccessChange([
    "mfa-policy-downgrade", state.companyA.id, "--executor", state.admin.login,
    "--policy", "off", "--from-revision", String(revision),
  ]);
  await save.click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel(E("mfapolicy.approval.label")).fill(approvalId);
  await dialog.getByRole("button", { name: E("mfapolicy.confirm"), exact: true }).click();
  await expect(page.getByTestId("mfapolicy-notice")).toHaveText(E("mfapolicy.saved"));
  await expect(dialog).toHaveCount(0);
  const committed = await context.request.get(url);
  expect(await committed.json()).toMatchObject({ policy: "off", revision: revision + 1 });
});
