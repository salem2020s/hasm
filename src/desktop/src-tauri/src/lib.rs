// The desktop shell only hosts the shared React UI. All data access goes through the Backend API over HTTPS.
mod backend_origin;
mod origin_store;
mod draft_commands;
mod draft_store;
#[cfg(windows)]
mod dpapi;

use std::path::PathBuf;

/// The one file holding the chosen backend origin (4.5 E10): `<config dir>/<application identifier>/backend-origin.txt`.
/// A managed deployment (option B of Q-DSK-002) may write the same file at install time.
fn origin_file(identifier: &str) -> Option<PathBuf> {
    let base = if cfg!(windows) {
        std::env::var_os("APPDATA").map(PathBuf::from)
    } else {
        std::env::var_os("XDG_CONFIG_HOME").map(PathBuf::from).or_else(|| std::env::var_os("HOME").map(|h| PathBuf::from(h).join(".config")))
    }?;
    Some(base.join(identifier).join("backend-origin.txt"))
}

/// The stored origin, only when it still passes validation (a hand-edited file never widens the policy).
fn read_origin(identifier: &str) -> Option<String> {
    let text = std::fs::read_to_string(origin_file(identifier)?).ok()?;
    let origin = text.trim();
    backend_origin::validate_origin(origin).ok().map(str::to_owned)
}

#[tauri::command]
fn get_backend_origin(app: tauri::AppHandle) -> Option<String> {
    read_origin(&app.config().identifier)
}

/// Stores the validated origin and restarts, so the window is created with the policy built from it.
#[tauri::command]
fn set_backend_origin(app: tauri::AppHandle, origin: String) -> Result<(), String> {
    backend_origin::validate_origin(&origin).map_err(|code| code.to_string())?;
    let file = origin_file(&app.config().identifier).ok_or_else(|| "storage".to_string())?;
    if let Some(dir) = file.parent() {
        std::fs::create_dir_all(dir).map_err(|_| "storage".to_string())?;
    }
    origin_store::write_atomic(&file, origin.as_bytes()).map_err(|_| "storage".to_string())?;      // WIN-007-F3: temp file + flush + rename, never a truncated origin file
    app.restart()
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    let mut context = tauri::generate_context!();
    // The connect-src policy stays as tight as a build-time one: it is rebuilt from the single stored origin before any window exists.
    if let Some(origin) = read_origin(&context.config().identifier) {
        if let Some(tauri::utils::config::Csp::Policy(policy)) = context.config().app.security.csp.clone() {
            context.config_mut().app.security.csp = Some(tauri::utils::config::Csp::Policy(backend_origin::policy_with_origin(&policy, &origin)));
        }
    }
    tauri::Builder::default()
        .setup(|app| {
            use tauri::Manager;
            // sealed offline drafts under the app data dir; without the Windows DPAPI sealer the store is unavailable and every draft command fails closed
            let store = app.path().app_data_dir().map_err(|_| "draft store: no app data directory").and_then(|dir| draft_commands::production_store(dir.join("drafts")));
            app.manage(draft_commands::DraftState::new(store));
            Ok(())
        })
        .invoke_handler(tauri::generate_handler![
            get_backend_origin,
            set_backend_origin,
            draft_commands::draft_store_put,
            draft_commands::draft_store_get,
            draft_commands::draft_store_list,
            draft_commands::draft_store_delete,
            draft_commands::draft_store_wipe,
            draft_commands::draft_store_wipe_others
        ])
        .run(context)
        .expect("error while running HASM desktop application");
}
