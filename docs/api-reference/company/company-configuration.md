# Company configuration (`/api/v1/company/profile`, `settings`, `currencies`, `history`, `entitlements`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Company profile, settings, currencies and configuration history. The company comes ONLY from the server session; every call is authorized by the service against that company; responses are `no-store` and never carry physical database identifiers or credentials. Updates use `If-Match` with the revision (0 = does not exist yet): 428 when missing, 412 when stale; a malformed `If-Match` is `400 invalid_if_match` (`src/backend/Hasm.Api/Company/CompanyConfigurationEndpoints.cs:37-42`, `:97-107`). Body limit 16 KiB (`:45`). The shared result mapping `CompanyConfigurationEndpoints.Map` (`:65-85`) is the one used by most other company groups: 403 `forbidden`, 400 with field errors, 428 `precondition_required`, 412 `revision_conflict` with `currentRevision`, 403 `entitlement_denied`, 404, 409.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/profile | `company.profile.view` (company) | 200 profile + ETag | 403 | `profile` is null until first saved (`:135-140`; service `CompanyConfigurationService.cs:202`) |
| PUT | /api/v1/company/profile | `company.profile.update` | 200 profile + ETag | 400, 403, 412, 428 | body `ProfileInput` (field names as in the response body below) (`:142-148`; service `:226`) |
| POST | /api/v1/company/profile/display-name-sync | `company.profile.update` | 200 profile + ETag | 403, 409 | re-synchronizes the display-name projection (`:150-155`; service `:240`) |
| GET | /api/v1/company/settings | `company.settings.view` | 200 settings + ETag | 403 | includes `options` lists of languages, date formats and numeral systems (`:157-162`; service `:257`) |
| PUT | /api/v1/company/settings | `company.settings.update` | 200 settings + ETag | 400, 403, 412, 428 | body `SettingsInput` (`defaultLanguage,dateFormat,numeralSystem,timeZone`) (`:164-170`; service `:267`) |
| GET | /api/v1/company/currencies | `company.currencies.view` | 200 currencies | 403 | includes base currency and the base-currency lock (`:172-177`; service `:324`) |
| GET | /api/v1/company/currencies/reference | `company.currencies.view` | 200 `{currencies[]}` | 403 | the reference list: code, numericCode, nameEn, minorUnits, active, datasetVersion (`:179-185`; service `:332`) |
| PUT | /api/v1/company/currencies/{code} | `company.currencies.update` | 200 currencies | 400 invalid_request or invalid_if_match, 403, 409, 412, 428 | body `{enabled,isBase}`; a missing body is `400 invalid_request` (`:187-194`; service `:350`) |
| GET | /api/v1/company/history | `company.config.view` | 200 `{entries[]}` | 403 | query `entity`, `limit` (default 50), `before` (id cursor) (`:196-209`; service `:446`) |
| GET | /api/v1/company/entitlements | `company.settings.view` | 200 `{edition,restrictions[]}` | 403 | checked in the endpoint itself (`:211-221`) |

## Request fields (validators `ConfigurationValidation`, `ConfigurationValidation.cs:46-103`; errors answer `400 validation_failed` with `fields[{field,code}]`; absent body gives `body` `required`; texts are trimmed and NFC-normalised, empty becomes absent; text limits report `too_long` and `invalid_characters`)
### Profile PUT (`ProfileInput`)
| Field | Rule and codes |
|---|---|
| `nameAr`, `nameEn` | at least one required (both report `name_required`); at most 200 characters each |
| `legalName` | optional; at most 200 |
| `commercialRegistrationNo`, `taxRegistrationNo` | optional; at most 64 each; no identifier format is imposed (country-neutral) |
| `countryCode` | required (`required`); upper-cased; must be an officially assigned ISO 3166-1 alpha-2 code (`unknown_country`) |
| `addressLine1`, `addressLine2` | optional; at most 200 each |
| `city`, `region` | optional; at most 100 each |
| `postalCode` | optional; at most 20 |
| `phone` | optional; at most 30; digits (any script), `+ ( ) - .` and spaces, 5 to 30 characters (`invalid_format`) |
| `email` | optional; at most 254; shape `x@y.z` without spaces (`invalid_format`) |
| `website` | optional; at most 200; an absolute `http` or `https` URL with a host and no user info (`invalid_url`) |

### Settings PUT (`SettingsInput`)
| Field | Rule and codes |
|---|---|
| `defaultLanguage` | `ar` or `en`; default when omitted `SettingsData.Defaults` (`unsupported_value`) |
| `dateFormat` | `yyyy-MM-dd`, `dd/MM/yyyy` or `MM/dd/yyyy` (`unsupported_value`) |
| `numeralSystem` | `latin` or `arabic-indic` (`unsupported_value`) |
| `timeZone` | optional and NEVER defaulted; 1 to 64 characters of letters, digits, `_`, `+`, `/`, `-` that name a time zone known to the host (`unknown_time_zone`) |

### Currency PUT `{enabled,isBase}`
Code in the path is three letters A-Z (`CurrencyCodeShape`). A missing body is `400 invalid_request`. The base-currency lock and enablement rules are service-level (`CompanyConfigurationService.cs:350`) and were NOT re-read here.

## Notes
- Profile body: `profile{nameAr,nameEn,legalName,commercialRegistrationNo,taxRegistrationNo,countryCode,addressLine1,addressLine2,city,region,postalCode,phone,email,website},revision,updatedAtUtc,projection` (`:109-119`).
- Settings body: `settings{defaultLanguage,dateFormat,numeralSystem,timeZone},revision,exists,setupComplete,updatedAtUtc,options` (`:121-126`).
- Currency body: `currencies[{code,nameEn,minorUnits,isBase,enabled,revision}],baseCurrency,baseCurrencySelected,baseCurrencyLock{locked,checksImplemented,unimplementedDomains}` (`:128-133`).
- The only entitlement policy is the Trial policy (`:19`). The allowed settings values are listed under Request fields.
- The base-currency lock rules are NOT DESCRIBED here.

## Sources
- `src/backend/Hasm.Api/Company/CompanyConfigurationEndpoints.cs:37-222`
- `src/backend/Hasm.Infrastructure/CompanyConfiguration/CompanyConfigurationService.cs:200-446`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:244-250`
