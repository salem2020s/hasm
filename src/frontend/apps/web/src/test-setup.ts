import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterEach } from "vitest";
import { invalidateDisplayFormat } from "./useDisplayFormat";

afterEach(() => { cleanup(); invalidateDisplayFormat(); });   // the display-format cache is per session: never shared between tests
