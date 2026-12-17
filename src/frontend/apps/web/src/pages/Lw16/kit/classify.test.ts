import { describe, expect, it } from "vitest";
import { apiError } from "./testKit";
import { classify } from "./reportSpec";

describe("kit classify", () => {
  it("403 mfa_enrolment_required is not a permission refusal (own code, not 'forbidden')", () => {
    expect(classify(apiError(403, "mfa_enrolment_required"))).toEqual({ kind: "other", code: "mfa_enrolment_required" });
  });
  it("other 403 stay forbidden, 501 gated, non-ApiError network", () => {
    expect(classify(apiError(403, "forbidden"))).toEqual({ kind: "forbidden", code: "forbidden" });
    expect(classify(apiError(501, "aggregation_export_not_enabled"))).toEqual({ kind: "gated", code: "aggregation_export_not_enabled" });
    expect(classify(new Error("x"))).toEqual({ kind: "other", code: "network" });
  });
});
