import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { OperationalReportsPage } from "./operational-reports/OperationalReportsPage";
import { NumberingRegisterPage } from "./numbering-register/NumberingRegisterPage";
import { TrackingReportsPage } from "./tracking-reports/TrackingReportsPage";
import { lwb1Catalog, fakeTransport, renderLw16 } from "./kit/testKit";
import { ApiError } from "@hasm/api-client";

/** Q-L39 / QL34-M2: on the shared-Tabs report pages the page's own title (its sidebar label) is the ONE H1 and comes before the tab strip; the active tab's screen title is an H2 of its panel. */
const pages = [
  ["operational reports", "lwb1.op.title", (t: ReturnType<typeof fakeTransport>) => <OperationalReportsPage transport={t} />],
  ["numbering register", "lwb1.numreg.title", (t: ReturnType<typeof fakeTransport>) => <NumberingRegisterPage transport={t} />],
  ["tracking reports", "lwb1.trk.title", (t: ReturnType<typeof fakeTransport>) => <TrackingReportsPage transport={t} />],
] as const;

describe.each(["en", "ar"] as const)("tabbed report pages (%s)", (locale) => {
  for (const [name, key, make] of pages) {
    it(`${name}: one H1 with the page title, before the tab strip; the tab's screen title is an H2`, async () => {
      const { container } = renderLw16(make(fakeTransport(() => new ApiError(500, "boom"))), locale);
      const h1s = screen.getAllByRole("heading", { level: 1 });
      expect(h1s).toHaveLength(1);
      expect(h1s[0]!.textContent).toBe(lwb1Catalog[locale][key]);
      const tablist = container.querySelector('[role="tablist"]')!;
      expect(h1s[0]!.compareDocumentPosition(tablist) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();   // H1 precedes the tab strip in document order
      const panel = container.querySelector('[role="tabpanel"]') as HTMLElement;
      expect(within(panel).queryAllByRole("heading", { level: 1 })).toHaveLength(0);
      expect(within(panel).getAllByRole("heading", { level: 2 }).length).toBeGreaterThan(0);                // also in the load-error state of the panel
    });
  }
});
