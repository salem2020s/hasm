"use strict";
// Routes the stage 3 harness adds to the stage 1/2 registry (lib/endpoints.js stays untouched). The harness Client only knows ENDPOINTS names, so
// stage 3 registers its extra routes into a COPY used by `call3`. Every route here exists in the backend sources (stage3 tests check the Map calls).
const C = "/api/v1/company";
const ENDPOINTS3 = {
  itemUpdate: ["PUT", `${C}/inventory/items/{id}`],
  partyUpdate: ["PUT", `${C}/parties/{id}`],
};
const BODIES3 = { PartyUpdate: ["code", "displayName", "notes"], ItemUpdate: ["code", "nameAr", "nameEn", "itemType", "groupId", "baseUnitId"] };
const path3 = (name, params = {}) => ENDPOINTS3[name][1].replace(/\{(\w+)\}/g, (_, k) => encodeURIComponent(params[k]));

/** Like Client.call but for a stage 3 route name. 2xx or ApiError. */
async function call3(client, name, params, opts) {
  const { ApiError } = require("../client");
  const r = await client.request(ENDPOINTS3[name][0], path3(name, params), opts);
  if (r.status < 200 || r.status >= 300) throw new ApiError(r.status, r.json, name);
  return r;
}
module.exports = { ENDPOINTS3, BODIES3, path3, call3 };
