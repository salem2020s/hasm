/**
 * Field size roles (Revision 4, slice R4-1; design.md "Size the value, then allocate the row").
 *
 * A field declares a semantic role ONCE; the role resolves to a labelled-wrapper width (min / preferred / max, in rem, so the user's text size applies).
 * The numbers live in `tokens.css` (`--field-<role>-min|pref|max`); `FIELD_SIZE_ROLES` mirrors them for tests and for callers that need the numbers
 * (a test keeps the two in step). Width is only an allocation target: it never imposes maxlength, scale or trimming, and never changes while typing.
 * The wrapper sizes itself from the width of the row it sits in (flex-wrap row, `.field-row`), not from the viewport, so side panels and the
 * navigation are already accounted for.
 */
export type FieldSize = "XS" | "S" | "M" | "L" | "XL" | "Fluid";

export interface FieldSizeRole {
  /** Lowercase role id used in `data-field-size` and the token names. */
  readonly id: "xs" | "s" | "m" | "l" | "xl" | "fluid";
  readonly minRem: number;
  /** For Fluid the preferred size is the remaining row; `prefRem` is the basis it wraps at (equal to its minimum). */
  readonly prefRem: number;
  readonly maxRem: number;
}

export const FIELD_SIZE_ROLES: Readonly<Record<FieldSize, FieldSizeRole>> = {
  XS: { id: "xs", minRem: 4.5, prefRem: 6, maxRem: 8 },
  S: { id: "s", minRem: 9, prefRem: 10.5, maxRem: 13 },
  M: { id: "m", minRem: 12, prefRem: 16, maxRem: 22 },
  L: { id: "l", minRem: 16, prefRem: 23, maxRem: 30 },
  XL: { id: "xl", minRem: 20, prefRem: 32, maxRem: 42 },
  Fluid: { id: "fluid", minRem: 16, prefRem: 16, maxRem: 64 },
};

/** The one role resolver: attributes for the labelled wrapper of a field, input, select or picker. No size: no attributes (the control keeps its current layout). */
export function fieldSizeAttrs(size: FieldSize | undefined): { "data-field-size": FieldSizeRole["id"] } | undefined {
  const role = size ? FIELD_SIZE_ROLES[size] : undefined;
  return role ? { "data-field-size": role.id } : undefined;
}
