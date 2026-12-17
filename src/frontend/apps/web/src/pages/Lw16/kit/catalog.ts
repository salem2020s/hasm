// LW-M16/M26/M27 index of the per-area catalogs (messages.lwb1.*.ts), merged into the shell catalog by messages.ts (`Object.assign(catalog.ar, lwb1Ar)`; Q-L34, CLEARANCE-C1 WP-C1-1; the 18th file, recon, is CLEARANCE-C2 WP-C2-4). One import per slice.
import { aggAr, aggEn } from "../../../messages.lwb1.aggregation";
import { alertAr, alertEn } from "../../../messages.lwb1.alerts";
import { allocAr, allocEn } from "../../../messages.lwb1.alloc";
import { bankAr, bankEn } from "../../../messages.lwb1.bank";
import { bankImportAr, bankImportEn } from "../../../messages.lwb1.bankimport";
import { commonAr, commonEn } from "../../../messages.lwb1.common";
import { dailyAr, dailyEn } from "../../../messages.lwb1.daily";
import { designsAr, designsEn } from "../../../messages.lwb1.designs";
import { flowAr, flowEn } from "../../../messages.lwb1.flow";
import { movementAr, movementEn } from "../../../messages.lwb1.movement";
import { numregAr, numregEn } from "../../../messages.lwb1.numreg";
import { printlibAr, printlibEn } from "../../../messages.lwb1.printlib";
import { opAr, opEn } from "../../../messages.lwb1.operational";
import { recurringAr, recurringEn } from "../../../messages.lwb1.recurring";
import { reconAr, reconEn } from "../../../messages.lwb1.recon";
import { recwbAr, recwbEn } from "../../../messages.lwb1.recwb";
import { reportsAr, reportsEn } from "../../../messages.lwb1.reports";
import { trkAr, trkEn } from "../../../messages.lwb1.tracking";

export const lwb1Ar: Record<string, string> = { ...commonAr, ...numregAr, ...reportsAr, ...dailyAr, ...flowAr, ...trkAr, ...opAr, ...bankAr, ...alertAr, ...allocAr, ...movementAr, ...printlibAr, ...recurringAr, ...designsAr, ...recwbAr, ...aggAr, ...bankImportAr, ...reconAr };
export const lwb1En: Record<string, string> = { ...commonEn, ...numregEn, ...reportsEn, ...dailyEn, ...flowEn, ...trkEn, ...opEn, ...bankEn, ...alertEn, ...allocEn, ...movementEn, ...printlibEn, ...recurringEn, ...designsEn, ...recwbEn, ...aggEn, ...bankImportEn, ...reconEn };
