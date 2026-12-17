# Queue Cloud requests (Local, branch local/q-l4-windows-tauri)

| # | Item | What | Exact file / line | Why |
|---|---|---|---|---|
| Q-L4-2 | build capability | Fetch the Rust crates once on the owner's Windows machine (`cargo fetch --manifest-path src\desktop\src-tauri\Cargo.toml`) and install the desktop npm dependencies (`npm ci` in `src\desktop`) so `cargo test`, `tauri build --debug --no-bundle` can run offline locally | owner machine | readiness probe: no `%USERPROFILE%\.cargo\registry`, no `src/desktop/node_modules` |
