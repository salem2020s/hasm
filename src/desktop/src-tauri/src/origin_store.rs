// WIN-007 F3 (docs/strategy/WIN-007-FOLLOWUPS.md): atomic write of the backend-origin file. std only (no Tauri), so it is unit-testable on its own.
// The value is written to a sibling temporary file, flushed to disk (fsync), then renamed over the target: a reader sees the old file or the complete
// new one, never a truncated one. If anything fails, the temporary file is removed and the previous file stays as it was. A file that is still damaged
// (for example by an external editor) keeps failing validation in the caller, which asks again (the existing fail-safe).
use std::fs::{self, File, OpenOptions};
use std::io::{self, Write};
use std::path::{Path, PathBuf};

fn temp_path(target: &Path) -> io::Result<PathBuf> {
    let name = target.file_name().ok_or_else(|| io::Error::new(io::ErrorKind::InvalidInput, "no file name"))?;
    let mut tmp = name.to_os_string();
    tmp.push(format!(".tmp-{}", std::process::id()));
    Ok(target.with_file_name(tmp))
}

/// Writes `contents` to `target` atomically (temporary sibling + fsync + rename). Creates no directory: the caller does.
pub fn write_atomic(target: &Path, contents: &[u8]) -> io::Result<()> {
    let tmp = temp_path(target)?;
    let result = (|| {
        let mut f: File = OpenOptions::new().write(true).create(true).truncate(true).open(&tmp)?;
        f.write_all(contents)?;
        f.sync_all()?;
        drop(f);
        fs::rename(&tmp, target)?;
        // Make the rename itself durable where the platform allows syncing a directory (not on Windows).
        #[cfg(unix)]
        if let Some(dir) = target.parent() {
            if let Ok(d) = File::open(dir) {
                let _ = d.sync_all();
            }
        }
        Ok(())
    })();
    if result.is_err() {
        let _ = fs::remove_file(&tmp);
    }
    result
}

#[cfg(test)]
mod tests {
    use super::*;

    fn scratch(name: &str) -> PathBuf {
        let dir = std::env::temp_dir().join(format!("hasm-origin-store-{}-{}", name, std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        dir
    }

    #[test]
    fn writes_a_new_file() {
        let dir = scratch("new");
        let f = dir.join("backend-origin.txt");
        write_atomic(&f, b"https://hasm.example").unwrap();
        assert_eq!(fs::read_to_string(&f).unwrap(), "https://hasm.example");
        fs::remove_dir_all(&dir).unwrap();
    }

    #[test]
    fn replaces_an_existing_file_completely() {
        let dir = scratch("replace");
        let f = dir.join("backend-origin.txt");
        fs::write(&f, "https://old.example:8443/with/a/much/longer/text").unwrap();
        write_atomic(&f, b"https://new.example").unwrap();
        assert_eq!(fs::read_to_string(&f).unwrap(), "https://new.example");
        fs::remove_dir_all(&dir).unwrap();
    }

    #[test]
    fn leaves_no_temporary_file_behind() {
        let dir = scratch("clean");
        let f = dir.join("backend-origin.txt");
        write_atomic(&f, b"https://a.example").unwrap();
        write_atomic(&f, b"https://b.example").unwrap();
        let names: Vec<_> = fs::read_dir(&dir).unwrap().map(|e| e.unwrap().file_name()).collect();
        assert_eq!(names.len(), 1, "{names:?}");
        fs::remove_dir_all(&dir).unwrap();
    }

    #[test]
    fn a_failed_write_keeps_the_previous_file_and_removes_the_temporary_one() {
        let dir = scratch("fail");
        // the target is a DIRECTORY: the rename over it fails, the old content (the directory) is untouched and no temp file stays
        let target = dir.join("backend-origin.txt");
        fs::create_dir_all(target.join("inner")).unwrap();
        assert!(write_atomic(&target, b"https://x.example").is_err());
        assert!(target.join("inner").is_dir());
        let names: Vec<_> = fs::read_dir(&dir).unwrap().map(|e| e.unwrap().file_name()).collect();
        assert_eq!(names.len(), 1, "{names:?}");
        fs::remove_dir_all(&dir).unwrap();
    }

    #[test]
    fn a_missing_directory_is_an_error_not_a_partial_file() {
        let dir = scratch("nodir");
        let f = dir.join("absent").join("backend-origin.txt");
        assert!(write_atomic(&f, b"https://x.example").is_err());
        assert!(!dir.join("absent").exists());
        fs::remove_dir_all(&dir).unwrap();
    }

    #[test]
    fn a_target_without_a_file_name_is_refused() {
        assert_eq!(write_atomic(Path::new("/"), b"x").unwrap_err().kind(), io::ErrorKind::InvalidInput);
    }
}
