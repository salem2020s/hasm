# <Group name> (`/api/v1/<prefix>`)

Status: WIRED | GATED | INERT. Source: `src/backend/Hasm.Api/<File>.cs`. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/example | `example.resource.view` (company) | 200 `{items,total}` | 403 forbidden | no-store |

(Rules: first cell is exactly one of GET, POST, PUT, PATCH, DELETE in upper case; the path starts with `/`; exactly six cells; a literal pipe inside a cell is written `\|`; permission codes are written in backticks; a cell with nothing to say contains `-`.)

## Order of checks
## Request fields (type, required, limits; read from the request records and validators)
## Concurrency, paging, export formats
## Gated or inert behaviour (cite the gate)
## Not included
## Sources
- `path:line` for every fact above.
