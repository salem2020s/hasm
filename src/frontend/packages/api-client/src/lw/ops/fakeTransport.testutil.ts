import { ApiError } from "../../index";
import type { OpsRequest, OpsTransport } from "./transport";

/** Test double: records every request, answers from a queue (a value resolves, an `ApiError` or other Error rejects); an aborted signal rejects like fetch does. */
export function fakeTransport(...answers: (unknown | Error)[]): OpsTransport & { calls: OpsRequest[] } {
  const calls: OpsRequest[] = [];
  const queue = [...answers];
  return {
    calls,
    request<T>(req: OpsRequest): Promise<T> {
      calls.push(req);
      if (req.signal?.aborted) return Promise.reject(new DOMException("Aborted", "AbortError"));
      const a = queue.length > 0 ? queue.shift() : {};
      return a instanceof Error ? Promise.reject(a) : Promise.resolve(a as T);
    },
  };
}

export const refusal = (status: number, code: string, fields?: { field: string; code: string }[]) => new ApiError(status, code, fields ? { fields } : {});
export const ID = "11111111-2222-3333-4444-555555555555";
export const ID2 = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
