import { approvedAccessChange, E, expect, go, openEnglish, signedInContext, state, test } from "../support";

// Keep the real approval ID out of trace and screenshot artifacts.
test.use({ trace: "off", screenshot: "off" });

const policyUrl = `${state.apiUrl}/api/v1/access/mfa-policy`;
const policyHeaders = (revision: number) => ({ "x-hasm-request": "1", "if-match": `"${revision}"` });
const downgradeApproval = (revision: number) => approvedAccessChange([
  "mfa-policy-downgrade", state.companyA.id, "--executor", state.admin.login,
  "--policy", "off", "--from-revision", String(revision),
]);

let mayHaveRaisedPolicy = false;
test.afterEach(async ({ context }) => {
  if (!mayHaveRaisedPolicy) return;
  mayHaveRaisedPolicy = false;
  const current = await context.request.get(policyUrl);
  expect(current.status()).toBe(200);
  const policy = await current.json() as { policy: string; revision: number };
  if (policy.policy === "off") return;
  expect(policy.policy).toBe("all");
  const restored = await context.request.put(policyUrl, {
    headers: policyHeaders(policy.revision),
    data: { policy: "off", roleIds: [], approvalRequestId: await downgradeApproval(policy.revision) },
  });
  expect(restored.status()).toBe(200);
  expect(await restored.json()).toMatchObject({ policy: "off", revision: policy.revision + 1 });
});

test("an MFA downgrade preserves the edit after refusal and consumes an independent approval", async ({ context, page }) => {
  await signedInContext(context);
  const initial = await context.request.get(policyUrl);
  expect(initial.status()).toBe(200);
  const policy = await initial.json() as { policy: string; revision: number };
  expect(policy.policy).toBe("off");
  mayHaveRaisedPolicy = true;
  const raise = await context.request.put(policyUrl, {
    headers: policyHeaders(policy.revision),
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
  const refused = await context.request.get(policyUrl);
  expect(await refused.json()).toMatchObject({ policy: "all", revision });

  const approvalId = await downgradeApproval(revision);
  await save.click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel(E("mfapolicy.approval.label")).fill(approvalId).catch(() => {
    // Playwright's fill error can include the value it tried to enter.
    throw new Error("Could not fill the approval reference field.");
  });
  await dialog.getByRole("button", { name: E("mfapolicy.confirm"), exact: true }).click();
  await expect(page.getByTestId("mfapolicy-notice")).toHaveText(E("mfapolicy.saved"));
  await expect(dialog).toHaveCount(0);
  const committed = await context.request.get(policyUrl);
  expect(await committed.json()).toMatchObject({ policy: "off", revision: revision + 1 });
});
