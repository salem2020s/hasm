import { screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { companyIdentityState } from "./CompanyIdentity";
import { apiError, renderApp, signedIn } from "./test-utils";

beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

describe("company identity state (QA-014)", () => {
  it("separates loading, selection required, no active company, unnamed and available", () => {
    expect(companyIdentityState("loading", null, null)).toBe("loading");
    expect(companyIdentityState("needCompany", null, null)).toBe("selection-required");
    expect(companyIdentityState("ready", null, null)).toBe("none");
    expect(companyIdentityState("ready", "c1", null)).toBe("unnamed");
    expect(companyIdentityState("ready", "c1", "   ")).toBe("unnamed");
    expect(companyIdentityState("ready", "c1", "شركة الأمل")).toBe("available");
  });
});

describe("header company group (QA-014, QA-005)", () => {
  it("shows the full active company name with a title and the bell of that company beside it", async () => {
    renderApp(signedIn());
    const name = await screen.findByTestId("company-name");
    expect(name).toHaveTextContent("شركة الأمل");
    expect(name).toHaveAttribute("title", "شركة الأمل");
    expect(name).toHaveAttribute("data-company-state", "available");
    const group = name.closest(".company-identity") as HTMLElement;
    expect(within(group).getByTestId("nc-trigger")).toBeInTheDocument();
  });

  it("the dashboard card shows the real name, never the welcome greeting", async () => {
    renderApp(signedIn());
    expect(await screen.findByTestId("metric-company")).toHaveTextContent("شركة الأمل");
    expect(screen.getByTestId("metric-company")).not.toHaveTextContent("مرحباً");
  });

  it("the company-selection page has no notification-count option and asks the server for no counts", async () => {
    const inboxCompanies = vi.fn().mockResolvedValue({ companies: [] });
    renderApp(signedIn({ inboxCompanies, accessMe: vi.fn().mockRejectedValue(apiError(409, "company_not_selected")), listCompanies: vi.fn().mockResolvedValue({ companies: [{ id: "c1", nameAr: "شركة الأمل", nameEn: "Amal Co" }, { id: "c2", nameAr: "شركة ب", nameEn: "B Co" }] }) }));
    expect(await screen.findByRole("list", { name: "اختيار الشركة" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /أعداد الإشعارات|notification counts/i })).toBeNull();
    expect(inboxCompanies).not.toHaveBeenCalled();
  });
});
