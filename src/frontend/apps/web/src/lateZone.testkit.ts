import { waitFor } from "@testing-library/react";
import { expect, vi } from "vitest";
import { invalidateDisplayFormat } from "./useDisplayFormat";

/**
 * Shared scenario of the company-date defaults (A7-M1, D-278; Q-L41): the clock is 2026-12-17T22:30Z (01:30 on 2026-12-18 in UTC+3), the company settings load LATE, and the
 * date field of the screen is read before and after the zone arrives, and after the user typed a date.
 */
export const UTC_DAY = "2026-12-17";
export const COMPANY_DAY = "2026-12-18";
export const ZONE = "Asia/Damascus";

export function slowSettings() {
  let release: (v: unknown) => void = () => {};
  const fn = vi.fn().mockReturnValue(new Promise((r) => { release = r; }));
  return {
    fn,
    arrive: (timeZone: string | null = ZONE) => release({
      settings: { defaultLanguage: "ar", dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone }, revision: 1, exists: true, setupComplete: true, updatedAtUtc: null,
      options: { languages: ["ar", "en"], dateFormats: ["yyyy-MM-dd"], numeralSystems: ["latin"] },
    }),
  };
}

export async function withLateClock(run: () => Promise<void>, nowIso = "2026-12-17T22:30:00Z"): Promise<void> {
  invalidateDisplayFormat();
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date(nowIso));
  try { await run(); } finally { vi.useRealTimers(); invalidateDisplayFormat(); }
}

/** UNTOUCHED: UTC date first, company date after the zone arrives. */
export async function expectFollowsZone(read: () => HTMLInputElement, settings: ReturnType<typeof slowSettings>): Promise<void> {
  const input = read();
  expect(input.value).toBe(UTC_DAY);
  settings.arrive();
  await waitFor(() => expect(read().value).toBe(COMPANY_DAY));
}

/** TOUCHED: a date the user typed survives the zone arriving. */
export async function expectKeepsTyped(read: () => HTMLInputElement, type: (el: HTMLInputElement, v: string) => void, settings: ReturnType<typeof slowSettings>): Promise<void> {
  type(read(), "2026-12-10");
  expect(read().value).toBe("2026-12-10");
  settings.arrive();
  await waitFor(() => expect(settings.fn).toHaveBeenCalled());
  await new Promise((r) => setTimeout(r, 25));
  expect(read().value).toBe("2026-12-10");
}
