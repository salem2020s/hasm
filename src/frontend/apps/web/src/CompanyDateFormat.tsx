import { DateFormatProvider, asDateDisplayFormat } from "@hasm/ui";
import type { ReactNode } from "react";
import { useDisplayFormat } from "./useDisplayFormat";

/** QA-018: gives every shared DateInput below the company's approved date format (company settings). Display only: dates are stored and sent as ISO `yyyy-MM-dd`. */
export function CompanyDateFormat({ children }: { children: ReactNode }) {
  const { format } = useDisplayFormat();
  return <DateFormatProvider value={asDateDisplayFormat(format.dateFormat)}>{children}</DateFormatProvider>;
}
