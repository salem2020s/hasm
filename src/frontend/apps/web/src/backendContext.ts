import { createContext } from "react";

/** Provided by the desktop gate (BackendAddressGate): lets the shared pre-sign-in layout offer "Change server". Null on the web build and outside the gate. */
export const BackendChangeContext = createContext<null | { current: string; change: () => void }>(null);
