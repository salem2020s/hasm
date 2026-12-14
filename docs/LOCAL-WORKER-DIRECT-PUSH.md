# Local worker: direct push with standard Git

Status: owner instruction 2026-12-14 (Broker discontinued, `OWNER-2026-12-14-BROKER-DISCONTINUED`). Standard Git authentication plus one thin fixed wrapper in the existing supervised console. No Broker, service, bundle, reservation or fencing. Nothing here touches `main` or branch protection.

## One-time GitHub setup (owner)

1. A dedicated GitHub user for the Local worker with write access to this repository only.
2. A fine-grained personal access token for that user: this repository only, permission Contents read and write, nothing else, expiry 90 days.
3. ONE ruleset: target all branches except `local/**`; restrict creation, update and deletion; bypass list: repository admin. The user can then create and update only `local/**`.

## One-time token file (owner, inside the worker WSL distro)

`setup.sh` leaves a plain HTTPS origin (push URL = fetch URL) and sets the repo-local `credential.helper = store --file <root>/.git-credentials` (default root `~/hasm-local`). It never reads or writes the token and warns when the file is missing. Create it once (the token is typed at the prompt, not on a command line):

```
( umask 077; read -rsp 'user: ' U; echo; read -rsp 'token: ' T; echo; printf 'https://%s:%s@github.com\n' "$U" "$T" > ~/hasm-local/.git-credentials ); chmod 600 ~/hasm-local/.git-credentials
```

Renew the token (90 days) by rewriting the same file.

## How the worker pushes

Owner command `/push` in the console, or the model runs exactly the word `hasm-push` (no arguments; the hook rewrites it to the console's fixed `--push` mode). Both run the same function, which refuses unless ALL hold:

- branch is exactly `local/<task>`; tracked tree clean, nothing staged;
- every file in `<base>..HEAD` is added or modified (regular files) and passes the same allow-list and protected-path check as `/commit` and `/finish`;
- `docs/evidence/<task>/VALIDATION.md` in HEAD has exactly one line `Validated HEAD: <40-hex>`; that commit is a proper ancestor of HEAD and only `docs/evidence/<task>/**` changed after it (so the evidence is for exactly the code being pushed; the evidence commit is the only thing after the validated code).

Then it runs the fixed argv `git push origin HEAD:refs/heads/local/<task>` (no force, no arguments, `GIT_TERMINAL_PROMPT=0`, 300 s timeout, output shown) and prints the pushed sha. Any argument (`--force`, refspec, tags, delete) is refused. Raw `git push` in Bash stays hard-denied. Startup refuses a clone with another remote, a `pushurl` or URL rewriting.

## Honest limits

The token file is readable by the owner's WSL user, so model-run code (which runs as that user) could read it; the shell guard denies the path, but guards are not an OS sandbox. The ruleset confines the token to `local/**`; content there is untrusted until Cloud reviews it. Real GitHub push and Windows are NOT VERIFIED by the automated tests (fake bare origin only).
