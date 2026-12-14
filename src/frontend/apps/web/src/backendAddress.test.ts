import { describe, expect, it } from "vitest";
import { validateBackendAddress } from "./backendAddress";

const code = (s: string) => { const r = validateBackendAddress(s); return r.ok ? "ok:" + r.origin : r.code; };

describe("validateBackendAddress (E10)", () => {
  it("accepts https and normalises to the origin", () => {
    expect(code("https://hasm.example.com")).toBe("ok:https://hasm.example.com");
    expect(code("  https://hasm.example.com:8443/ ")).toBe("ok:https://hasm.example.com:8443");
    expect(code("HTTPS://Hasm.Example.com")).toBe("ok:https://hasm.example.com");
  });
  it("accepts http only for loopback hosts", () => {
    expect(code("http://localhost:5000")).toBe("ok:http://localhost:5000");
    expect(code("http://127.0.0.1:5000")).toBe("ok:http://127.0.0.1:5000");
    expect(code("http://[::1]:5000")).toBe("ok:http://[::1]:5000");
    expect(code("http://hasm.example.com")).toBe("scheme");
    expect(code("http://localhost.evil.com")).toBe("scheme");
  });
  it("refuses other schemes and scheme-less input", () => {
    for (const s of ["ftp://x.example.com", "file:///c:/x", "javascript:alert(1)", "hasm.example.com", "//hasm.example.com"]) expect(code(s)).toBe("scheme");
  });
  it("refuses credentials, paths, queries and fragments", () => {
    expect(code("https://user:pw@hasm.example.com")).toBe("credentials");
    expect(code("https://user@hasm.example.com")).toBe("credentials");
    expect(code("https://hasm.example.com/api")).toBe("path");
    expect(code("https://hasm.example.com/?a=1")).toBe("path");
    expect(code("https://hasm.example.com/#x")).toBe("path");
  });
  it("refuses empty and malformed input", () => {
    expect(code("")).toBe("empty");
    expect(code("   ")).toBe("empty");
    expect(code("https://")).toBe("invalid");
    expect(code("https://exa mple.com")).toBe("invalid");
  });
});
