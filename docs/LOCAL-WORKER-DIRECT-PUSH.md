# Local worker: direct push with standard Git

Status: procedure given to the owner 2026-12-14 after the Local Worker Broker was discontinued (`OWNER-2026-12-14-BROKER-DISCONTINUED`, `docs/INTEGRATION-STATUS.md`). No Broker, GitHub App, scheduled service, reservation or fencing delivery is part of this. Nothing here is activated by this document; the owner performs the setup.

## One-time GitHub setup (owner)

1. Create a dedicated GitHub user for the Local worker and give it write access to this repository only.
2. Create a fine-grained personal access token for that user: repository access this repository only, permission Contents read and write, nothing else, expiry 90 days.
3. Create ONE ruleset: target all branches except `local/**`; restrict creation, update and deletion; bypass list: repository admin. Result: the dedicated user can create and update only `local/**` branches and cannot touch `main`, `feature/**` or any other branch.

## Push (owner, from a second WSL terminal)

The model session never receives the token. For a package `<PKG>`:

```
git -C ~/hasm-local/<PKG> remote set-url --push origin https://github.com/salem2020s/hasm.git
git -C ~/hasm-local/<PKG> -c credential.helper= push origin HEAD:refs/heads/local/<PKG>
```

Git asks for user name and token at the prompt; type them there, they are not stored (`credential.helper=` empty). Cloud then fetches `origin/local/<PKG>` and reviews it as before (untrusted until reviewed; the Local rules in `docs/LOCAL-WORKER-ALLOCATION.md` are unchanged).

## Why the console cannot push by itself (current restrictions)

- `setup.sh` disables the push URL and sets an empty credential helper in the worker clone.
- The console `supervised_setup` refuses clones that do not carry the no-push marker.
- The shell guard denies `git push`, `git remote`, `git config`, `git fetch`, `git pull` and any access to `.git/config`.

These stay in force and are what block a model-initiated push.

## Optional later small change (not made here)

Add `setup.sh --direct-push` and let the guard allow only the exact command `git push origin HEAD:refs/heads/local/<task>`. This needs its own reviewed PR.

## Honest limit

If the token is ever stored in a credential helper or file, code run by the model can read it. The ruleset still confines that token to `local/**`, and unauthorised content on `local/**` is never reviewed or merged until Cloud has reviewed it.
