import { ApiError } from "../index";
import { matchLwPath } from "./routes";

/**
 * LW-V4 (P-M4-1) report transport: implements the `ReportTransport` that the Lw16 kit declares (apps/web/src/pages/Lw16/kit/reportSpec.ts:
 * `getJson<T>(path)`, `download?(path)`), structurally, so this package never imports the app.
 *
 * Authorized by construction: every call goes through the AUTHENTICATED shared client (`createApiClient(...).getJson` / `.download`), which adds the
 * cookie or bearer, the 401/step-up/enrolment handling and the `ApiError` mapping. There is no second fetch path and no way to pass headers. In addition the
 * path must be a route of the LW route table (R1-R22, AGG) with only its documented query keys; anything else is refused with `ApiError 400 path_not_allowed`
 * (the same code the shared client uses) BEFORE the client is called. The transport decides no permission: a 403 or 501 from the server reaches the screen unchanged.
 */
export interface ReportSource {
  getJson<T>(path: string): Promise<T>;
  download(path: string, accept?: string): Promise<Blob>;
}

export interface LwReportTransport {
  getJson<T>(path: string): Promise<T>;
  download(path: string): Promise<Blob>;
}

const ACCEPT: Record<string, string> = {
  csv: "text/csv",
  xlsx: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
  pdf: "application/pdf",
};

export function createReportTransport(source: ReportSource): LwReportTransport {
  const check = (path: string) => {
    const m = matchLwPath(path);
    if (!m) throw new ApiError(400, "path_not_allowed");
    return m;
  };
  return {
    async getJson<T>(path: string): Promise<T> {
      const m = check(path);
      if (m.format !== null && m.format !== "json") throw new ApiError(400, "path_not_allowed");   // a file is fetched with download, never parsed as JSON
      return source.getJson<T>(path);
    },
    async download(path: string): Promise<Blob> {
      const m = check(path);
      if (m.def.file === "none") throw new ApiError(400, "path_not_allowed");
      const accept = m.format !== null ? ACCEPT[m.format] : undefined;
      return source.download(path, accept);
    },
  };
}
