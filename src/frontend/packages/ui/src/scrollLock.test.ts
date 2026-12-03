import { afterEach, describe, expect, it } from "vitest";
import { lockBodyScroll } from "./scrollLock";

afterEach(() => { document.body.style.overflow = ""; });
describe("lockBodyScroll", () => {
  it("is reference counted: any release order restores the original overflow only after the last release", () => {
    document.body.style.overflow = "auto";
    const a = lockBodyScroll(), b = lockBodyScroll();
    expect(document.body.style.overflow).toBe("hidden");
    a();
    expect(document.body.style.overflow).toBe("hidden");
    b();
    expect(document.body.style.overflow).toBe("auto");
    const c = lockBodyScroll(); c(); c();                        // a double release is harmless
    expect(document.body.style.overflow).toBe("auto");
  });
});
