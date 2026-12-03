import type { ProcedureDef } from "./procedure";

/** The registered procedures. Empty in slice 7a-1 (engine only); the journal pilot adds the first one in slice 7b, defined against stable ids of `learning/tours/targets.ts`. */
export const PROCEDURES: readonly ProcedureDef[] = [];
