fn main() {
    // WIN-007-F2 / Q-L16: the two origin commands and the six draft_store_* commands are the only app commands; they are listed in the app manifest so that they are callable only by a window whose
    // capability (capabilities/default.json) grants `allow-get-backend-origin` / `allow-set-backend-origin`, instead of by any script of any window.
    tauri_build::try_build(
        tauri_build::Attributes::new().app_manifest(tauri_build::AppManifest::new().commands(&[
                "get_backend_origin",
                "set_backend_origin",
                "draft_store_put",
                "draft_store_get",
                "draft_store_list",
                "draft_store_delete",
                "draft_store_wipe",
                "draft_store_wipe_others",
            ])),
    )
    .expect("failed to run the Tauri build script");
}
