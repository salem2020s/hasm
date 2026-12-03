/** The lazy engine entry (UI slice 7a-1): everything a host or the journal pilot (slice 7b) needs from the assistant engine, in one module that is requested only while guided assistance is on. */
export { createSession, docKey } from "./session";
export type { Session, SessionOptions } from "./session";
export { reduce, start, targetOf, currentStep, isFinished, SEEN_LIMIT } from "./procedure";
export type { Action, ProcedureDef, State, StepDef, Snapshot, Phase, EndReason } from "./procedure";
export { PROCEDURES } from "./procedures";
export { createDomHighlighter, targetPresent, focusTarget, ASSIST_TARGET_ATTRIBUTE } from "./highlight";
