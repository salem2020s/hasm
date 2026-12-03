import { journalProcedure } from "./journalProcedure";
import type { ProcedureDef } from "./procedure";

/** The registered procedures. One procedure family so far: the journal pilot (UI slice 7b). Further modules adopt the same engine one at a time (roadmap slice 8). */
export const PROCEDURES: readonly ProcedureDef[] = [journalProcedure];
