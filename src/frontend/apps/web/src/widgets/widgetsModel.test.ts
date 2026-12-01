import { describe, expect, it } from "vitest";
import { MAX_WIDGETS, addWidget, effectiveIds, moveWidget, readWidgetIds, removeWidget } from "./widgetsModel";

describe("widget layout model", () => {
  it("reads only a well-formed list of ids; anything else is no recorded choice", () => {
    expect(readWidgetIds(undefined)).toBeNull();
    expect(readWidgetIds("x")).toBeNull();
    expect(readWidgetIds({ ids: "low-stock" })).toBeNull();
    expect(readWidgetIds({ ids: [] })).toEqual([]);
    expect(readWidgetIds({ ids: ["low-stock", "low-stock", 3, "", "Bad Id", "<script>", "a.b-c_d"] })).toEqual(["low-stock", "a.b-c_d"]);
    expect(readWidgetIds({ ids: Array.from({ length: 50 }, (_, i) => `w${i}`) })!.length).toBe(MAX_WIDGETS);
  });
  it("default is every available widget; a stored order keeps only available widgets", () => {
    expect(effectiveIds(null, ["a", "b"])).toEqual(["a", "b"]);
    expect(effectiveIds(["b", "gone", "a"], ["a", "b"])).toEqual(["b", "a"]);
    expect(effectiveIds([], ["a", "b"])).toEqual([]);
  });
  it("add, remove and move keep the list valid", () => {
    expect(addWidget(["a"], "b", ["a", "b"])).toEqual(["a", "b"]);
    expect(addWidget(["a"], "a", ["a", "b"])).toEqual(["a"]);
    expect(addWidget(["a"], "zzz", ["a", "b"])).toEqual(["a"]);
    expect(removeWidget(["a", "b"], "a")).toEqual(["b"]);
    expect(moveWidget(["a", "b", "c"], "b", -1)).toEqual(["b", "a", "c"]);
    expect(moveWidget(["a", "b", "c"], "b", 1)).toEqual(["a", "c", "b"]);
    expect(moveWidget(["a", "b"], "a", -1)).toEqual(["a", "b"]);
    expect(moveWidget(["a", "b"], "b", 1)).toEqual(["a", "b"]);
    expect(moveWidget(["a", "b"], "zz", 1)).toEqual(["a", "b"]);
  });
});
