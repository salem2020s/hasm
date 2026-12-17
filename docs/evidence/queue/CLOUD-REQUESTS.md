# Queue Cloud requests (Local, branch local/q-l4-windows-tauri)

| # | Item | What | Exact file / line | Why |
|---|---|---|---|---|
| Q-L4-2 (DONE 2026-12-17, owner-authorized: dependencies fetched in the dedicated Windows checkout) | build capability | Fetch the Rust crates once on the owner's Windows machine (`cargo fetch --manifest-path src\desktop\src-tauri\Cargo.toml`) and install the desktop npm dependencies (`npm ci` in `src\desktop`) so `cargo test`, `tauri build --debug --no-bundle` can run offline locally | owner machine | readiness probe: no `%USERPROFILE%\.cargo\registry`, no `src/desktop/node_modules` |
| Q-L4-3 | runtime F2/F3 | Exercise the first-run address submission (set_backend_origin through the ACL, atomic write, restart) with a UI driver that works on WebView2 (e.g. the WebDriver/tauri-driver path) or manually on the owner machine | the built `hasm-desktop.exe` | UI Automation blocks on the WebView2 window locally; keystroke simulation is unsafe on the owner desktop |
