import { expect, test, apiContext, signInApi, selectCompany, apiUrl, state } from "../support";

/**
 * E2E-018 the company bound to a session, through the REAL API (complements E2E-003, which covers the refused company B and the user without membership). A signed-in session has NO company until one is selected (company
 * routes answer 409 `company_not_selected`); the selection belongs to THAT session only (a second session of another user, and a second session of the same user, never inherit it); re-selecting the same company is
 * accepted and changes nothing; a refused selection leaves the previous company in place. A SECOND MEMBERSHIP (switching between two own companies) is NOT covered: the harness can grant memberships in company A only
 * (see docs/evidence/lw-m6/P6/FINDING.md).
 */
const PROFILE = apiUrl("/api/v1/company/profile");

test("E2E-018 a session starts without a company, the selection is per session, idempotent and never leaks to another session or user", async () => {
  const one = await apiContext();
  await signInApi(one, "admin");
  const before = await one.get(PROFILE);
  expect(before.status()).toBe(409);
  expect((await before.json()).error).toBe("company_not_selected");

  expect((await selectCompany(one, state.companyA.id)).status()).toBe(200);
  expect((await one.get(PROFILE)).status()).toBe(200);
  expect((await selectCompany(one, state.companyA.id)).status(), "re-selecting the same company is accepted").toBe(200);
  expect((await (await one.get(PROFILE)).json()).profile.nameEn).toBe(state.companyA.nameEn);

  // a refused selection (company B, or an unknown id) leaves company A in place
  expect((await selectCompany(one, state.companyB.id)).status()).toBe(403);
  expect((await selectCompany(one, "00000000-0000-4000-8000-00000000beef")).status()).toBe(403);
  expect((await (await one.get(PROFILE)).json()).profile.nameEn).toBe(state.companyA.nameEn);

  // a second session of the SAME user starts without a company (the selection is not account-wide)
  const two = await apiContext();
  await signInApi(two, "admin");
  const fresh = await two.get(PROFILE);
  expect(fresh.status()).toBe(409);
  expect((await fresh.json()).error).toBe("company_not_selected");
  expect((await one.get(PROFILE)).status(), "the first session is unaffected").toBe(200);

  // a session of ANOTHER user who selects company A holds no role there: the company is his context, but he is not given the administrator's data
  const member = await apiContext();
  await signInApi(member, "nobody");
  expect((await selectCompany(member, state.companyA.id)).status()).toBe(200);
  expect((await member.get(PROFILE)).status(), "a member without a role is refused the profile").toBe(403);
  expect((await one.get(PROFILE)).status(), "the administrator's session is unaffected").toBe(200);

  await one.dispose();
  await two.dispose();
  await member.dispose();
});
