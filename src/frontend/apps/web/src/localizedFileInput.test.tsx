import { I18nProvider } from "@hasm/ui";
import { fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { LocalizedFileInput } from "./components/LocalizedFileInput";
import { catalog } from "./messages";

function Host({ onPick }: { onPick?: (f: File) => void }) {
  const [file, setFile] = useState<File | null>(null);
  return <LocalizedFileInput testId="fi" label="File" file={file} fieldProps={{ id: "f1" }} accept=".csv" onFile={(f) => { setFile(f); onPick?.(f); }} />;
}

describe.each([["ar", "rtl"], ["en", "ltr"]] as const)("QA-012 LocalizedFileInput %s", (locale, dir) => {
  const view = (ui: React.ReactElement) => render(<I18nProvider defaultLocale={locale} catalog={catalog}><div dir={dir}>{ui}</div></I18nProvider>);

  it("shows a localized button and a localized 'no file' label, then the chosen file name", async () => {
    view(<Host />);
    expect(screen.getByRole("button", { name: new RegExp(catalog[locale]["u19acct.file_choose"]!) })).toBeInTheDocument();
    expect(screen.getByTestId("fi-name")).toHaveTextContent(catalog[locale]["u19acct.file_none"]!);
    const input = document.getElementById("f1") as HTMLInputElement;
    expect(input).toHaveAttribute("tabindex", "-1");
    await userEvent.upload(input, new File(["a"], "data.csv", { type: "text/csv" }));
    expect(screen.getByTestId("fi-name")).toHaveTextContent("data.csv");
  });

  it("the button opens the native chooser; a cancelled chooser keeps the file already chosen", async () => {
    const onPick = vi.fn();
    view(<Host onPick={onPick} />);
    const input = document.getElementById("f1") as HTMLInputElement;
    const click = vi.spyOn(input, "click");
    await userEvent.upload(input, new File(["a"], "data.csv", { type: "text/csv" }));
    await userEvent.click(screen.getByRole("button", { name: new RegExp(catalog[locale]["u19acct.file_choose"]!) }));
    expect(click).toHaveBeenCalled();
    fireEvent.change(input, { target: { files: [] } });   // the browser reports an empty selection when the chooser is cancelled
    expect(screen.getByTestId("fi-name")).toHaveTextContent("data.csv");
    expect(onPick).toHaveBeenCalledTimes(1);
  });
});
