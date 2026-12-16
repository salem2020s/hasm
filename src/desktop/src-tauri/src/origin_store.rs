//! Durable storage of the chosen backend origin (4.5 E10, WIN-007-F3). No Tauri types here, so it is unit-testable on its own.
//! A crash or power loss must never leave a truncated file in place of a good one: the new content is written to a temporary file in the SAME
//! directory, flushed to disk, and renamed over the target (an atomic replace on one volume; std::fs::rename replaces an existing file on Windows too).
//! A reader therefore sees the old origin or the new one, never a mixture. A truncated file would only fail validation and re-ask (fail-safe), this removes the window.

use std::fs;
use std::io::Write;
use std::path::Path;

/// Writes `bytes` to `target` atomically. The temporary file is created new (never overwrites a stranger's file) and removed again on any failure.
pub fn write_atomic(target: &Path, bytes: &[u8]) -> std::io::Result<()> {
    let dir = target.parent().ok_or_else(|| std::io::Error::new(std::io::ErrorKind::InvalidInput, "no parent"))?;
    let name = target.file_name().ok_or_else(|| std::io::Error::new(std::io::ErrorKind::InvalidInput, "no file name"))?;
    let mut tmp_name = name.to_os_string();
    tmp_name.push(format!(".{}.tmp", std::process::id()));
    let tmp = dir.join(tmp_name);
    let mut created = false;
    let result = (|| {
        let mut f = fs::OpenOptions::new().write(true).create_new(true).open(&tmp)?;
        created = true;
        f.write_all(bytes)?;
        f.sync_all()?;
        drop(f);
        fs::rename(&tmp, target)
    })();
    if result.is_err() && created {
        let _ = fs::remove_file(&tmp);                       // only a file THIS call created is ever removed
    }
    result
}

#[cfg(test)]
mod tests {
    use super::*;

    fn scratch(name: &str) -> std::path::PathBuf {
        let d = std::env::temp_dir().join(format!("hasm-origin-store-{}-{}", name, std::process::id()));
        let _ = fs::remove_dir_all(&d);
        fs::create_dir_all(&d).unwrap();
        d
    }

    #[test]
    fn creates_and_replaces_without_leaving_a_temporary_file() {
        let d = scratch("replace");
        let f = d.join("backend-origin.txt");
        write_atomic(&f, b"https://one.example.com").unwrap();
        assert_eq!(fs::read(&f).unwrap(), b"https://one.example.com");
        write_atomic(&f, b"https://two.example.com").unwrap();
        assert_eq!(fs::read(&f).unwrap(), b"https://two.example.com");
        let names: Vec<_> = fs::read_dir(&d).unwrap().map(|e| e.unwrap().file_name()).collect();
        assert_eq!(names.len(), 1, "only the target remains: {names:?}");
        let _ = fs::remove_dir_all(&d);
    }

    #[test]
    fn a_failed_write_keeps_the_previous_content_and_removes_its_temporary_file() {
        let d = scratch("fail");
        let f = d.join("backend-origin.txt");
        write_atomic(&f, b"https://one.example.com").unwrap();
        // the target is a directory: the rename must fail and the old file at another name must be untouched
        let dir_target = d.join("sub");
        fs::create_dir(&dir_target).unwrap();
        assert!(write_atomic(&dir_target, b"https://two.example.com").is_err());
        assert_eq!(fs::read(&f).unwrap(), b"https://one.example.com");
        let leftovers: Vec<_> = fs::read_dir(&d).unwrap().map(|e| e.unwrap().file_name().to_string_lossy().into_owned()).filter(|n| n.ends_with(".tmp")).collect();
        assert!(leftovers.is_empty(), "temporary file left behind: {leftovers:?}");
        let _ = fs::remove_dir_all(&d);
    }

    #[test]
    fn refuses_a_target_without_a_parent_or_file_name() {
        assert!(write_atomic(Path::new(""), b"x").is_err());
        assert!(write_atomic(Path::new("/"), b"x").is_err());
    }

    #[test]
    fn never_overwrites_a_stranger_temporary_file() {
        let d = scratch("stranger");
        let f = d.join("backend-origin.txt");
        let tmp = d.join(format!("backend-origin.txt.{}.tmp", std::process::id()));
        fs::write(&tmp, b"stranger").unwrap();
        assert!(write_atomic(&f, b"https://one.example.com").is_err());
        assert_eq!(fs::read(&tmp).unwrap(), b"stranger");
        assert!(!f.exists());
        let _ = fs::remove_dir_all(&d);
    }
}
