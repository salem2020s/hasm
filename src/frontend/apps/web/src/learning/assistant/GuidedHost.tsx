import { useEffect } from "react";
import { assistantBus } from "./events";
import { PROCEDURES } from "./procedures";

/**
 * The minimal host of the procedure engine (UI slice 7a-1, D-370). It is a LAZY chunk: requested only while "Interactive guided assistance" is on, so the engine, the reducer and the session code
 * exist only for a user who chose them. It renders no visible text (the panel's own guided section already says that no procedure is offered yet); procedures and their UI arrive with the journal
 * pilot (slice 7b). It holds nothing: unmounting (choice off, panel closed, sign-out) leaves no subscription behind; `assistantBus.clear()` is the safety net for any session a later slice forgot.
 */
export default function GuidedHost({ pageId }: { pageId: string | undefined }) {
  useEffect(() => () => { assistantBus.clear(); }, []);
  const count = PROCEDURES.filter((p) => p.pageId === pageId).length;
  return <span hidden data-testid="assist-guided-engine" data-procedures={count} />;
}

// The engine travels with this lazy chunk (a host created in slice 7b reaches it through the same dynamic import).
export * from "./engine";
