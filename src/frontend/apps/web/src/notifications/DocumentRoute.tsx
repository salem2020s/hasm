import { createContext, useContext, type ReactNode } from "react";
import { linkedDocument } from "./routes";

type Link = NonNullable<ReturnType<typeof linkedDocument>>;
const Context = createContext<Link | null>(null);

export function DocumentRoute({ value, children }: { value: Link; children: ReactNode }) {
  return <Context.Provider value={value}>{children}</Context.Provider>;
}

export function useDocumentRoute() {
  return useContext(Context);
}
