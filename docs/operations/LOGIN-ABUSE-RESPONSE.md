# Operator response: sign-in abuse and the global per-login block (audit 5.2 SA-07, owner option A, D-571)

The sign-in protection is described in `docs/DEVELOPMENT.md` ("Login abuse protection"): three independent counters within `Hasm:Auth:FailureWindowMinutes` (15): per login and client address (`MaxFailuresPerLoginSource`, 5), per client address (`MaxFailuresPerSource`, 20) and per login across all addresses (`MaxFailuresPerLoginGlobal`, 100). A block lasts `BlockMinutes` (15), answers HTTP 429 with `Retry-After`, never changes the account and never ends existing sessions.

The GLOBAL per-login block is the last-resort ceiling against distributed guessing. Anyone who knows a login name can trigger it from many addresses and keep that person (for example an administrator) from signing in for as long as they continue. Owner option A keeps it unchanged: there is NO bypass for a recognised device, a cookie, a completed second factor or any other client marker, because each such marker is something an attacker who guesses passwords could also try to obtain or replay. A change of that rule needs a reviewed device-token design and an owner decision.

## Signals

| Signal | Where | Meaning |
|---|---|---|
| `hasm.auth.login.blocks` with `scope=global` | meter `Hasm.Auth` | a login reached the global ceiling: a distributed attack on that login is likely. ALERT on any occurrence. |
| log event 4701 `auth.login_distributed_attack_suspected user=<id or empty>` | API log, Warning | the same event, with the user id when the login exists (empty for an unknown login; the login text is never logged) |
| `hasm.auth.login.throttled` with `scope=global`, log event 4702 `auth.login_throttled scope=global` | meter / log | sign-in attempts refused while the global block is active (includes the real user's attempts) |
| `hasm.auth.login.blocks` with `scope=source` | meter | one client address reached its limit (credential stuffing from one address) |
| `hasm.auth.login.blocks` with `scope=pair`, `hasm.auth.login.failures{reason}` | meter | ordinary wrong passwords; trend only |

Read the meter with `dotnet-counters monitor --counters Hasm.Auth -p <api process id>` or export it with the deployment's OpenTelemetry collector. Tags never contain a login, an address or a key.

## Response when a global block is reported

1. Identify the account from the user id in event 4701 (identity administration, read only). An empty user id means a non-existent login is being guessed: no person is locked out; watch the source counters.
2. Tell the affected person: their account is not compromised by the block itself and existing sessions continue; a new sign-in works again `BlockMinutes` after the guessing stops.
3. Look at the reverse-proxy or firewall logs for the period (the API keeps no address in these signals). Block or rate-limit the offending address ranges at the network edge. Do not weaken `MaxFailuresPerLoginGlobal`; raising it raises the guessing ceiling for every account.
4. If the person must work immediately and an active session exists elsewhere, they continue there. Otherwise wait for the block to expire after the edge block took effect.
5. If the targeted account is an administrator and the attack is sustained: confirm the account has MFA enrolled (a guessed password alone then yields no session), consider a password change after the event, and record the incident.
6. Repeated global blocks for several accounts in a short time: treat as an incident (security incident procedure), keep the logs, and review the edge protection.

## What not to do

- Do not clear throttle rows in the database to "unlock" a login while the attack is still running: the next failures block it again and the attacker learns the reset happened.
- Do not add an allow-list for a device or address inside HASM; edge filtering is the place for address decisions.
