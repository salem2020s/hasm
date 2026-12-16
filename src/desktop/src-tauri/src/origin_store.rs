//! Durable storage of the chosen backend origin (4.5 E10, WIN-007-F3). No Tauri types here, so it is unit-testable on its own.
//! A crash or power loss must never leave a truncated file in place of a good one: the new content is written to a temporary file in the SAME
//! directory, flushed to disk, and renamed over the target (an atomic replace on one volume; std::fs::rename replaces an existing file on Windows too).
//! A reader therefore sees the old origin or the new one, never a mixture. A truncated file would only fail validation and re-ask (fail-safe), this removes the window.

use std::fs;
use std::io::Write;
use std::path::Path;

/// A random suffix per attempt (a stale temporary file of a crashed process can never block saving): the process id, a nanosecond clock and a per-process counter.
fn temp_suffix(attempt: u32) -> String {
    use std::sync::atomic::{AtomicU32, Ordering};
    static COUNTER: AtomicU32 = AtomicU32::new(0);
    let nanos = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.subsec_nanos()).unwrap_or(0);
    format!("{}.{:08x}.{}.{}", std::process::id(), nanos, COUNTER.fetch_add(1, Ordering::Relaxed), attempt)
}

/// Writes `bytes` to `target` atomically. The temporary file is created new (never overwrites a stranger's file; a name collision retries with a new suffix) and removed again on any failure.
/// Where portable (Unix) the parent directory is flushed after the rename so the rename itself survives a power loss; on Windows the rename is durable through the file system journal.
pub fn write_atomic(target: &Path, bytes: &[u8]) -> std::io::Result<()> {
    write_atomic_with(target, bytes, temp_suffix)
}

fn write_atomic_with(target: &Path, bytes: &[u8], suffix: impl Fn(u32) -> String) -> std::io::Result<()> {
    let dir = target.parent().ok_or_else(|| std::io::Error::new(std::io::ErrorKind::InvalidInput, "no parent"))?;
    let name = target.file_name().ok_or_else(|| std::io::Error::new(std::io::ErrorKind::InvalidInput, "no file name"))?;
    for attempt in 0..8u32 {
        let mut tmp_name = name.to_os_string();
        tmp_name.push(format!(".{}.tmp", suffix(attempt)));
        let tmp = dir.join(tmp_name);
        let mut f = match fs::OpenOptions::new().write(true).create_new(true).open(&tmp) {
            Ok(f) => f,
            Err(e) if e.kind() == std::io::ErrorKind::AlreadyExists => continue,      // someone else's file: never touched, try another name
            Err(e) => return Err(e),
        };
        let result = (|| {
            f.write_all(bytes)?;
            f.sync_all()?;
            drop(f);
            fs::rename(&tmp, target)
        })();
        if result.is_err() {
            let _ = fs::remove_file(&tmp);                       // only a file THIS call created is ever removed
            return result;
        }
        #[cfg(unix)]
        {
            if let Ok(d) = fs::File::open(dir) {
                let _ = d.sync_all();
            }
        }
        return Ok(());
    }
    Err(std::io::Error::new(std::io::ErrorKind::AlreadyExists, "no free temporary name"))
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
    fn a_stale_temporary_file_neither_blocks_the_save_nor_is_touched() {
        let d = scratch("stale");
        let f = d.join("backend-origin.txt");
        let stale = d.join(format!("backend-origin.txt.{}.tmp", std::process::id()));
        fs::write(&stale, b"stranger").unwrap();
        write_atomic(&f, b"https://one.example.com").unwrap();
        assert_eq!(fs::read(&f).unwrap(), b"https://one.example.com");
        assert_eq!(fs::read(&stale).unwrap(), b"stranger");
        let _ = fs::remove_dir_all(&d);
    }

    #[test]
    fn a_collision_on_the_first_candidate_name_retries_with_the_next_and_keeps_the_foreign_file() {
        let d = scratch("collide");
        let f = d.join("backend-origin.txt");
        let first = d.join("backend-origin.txt.fixed-0.tmp");
        fs::write(&first, b"stranger").unwrap();
        write_atomic_with(&f, b"https://one.example.com", |attempt| format!("fixed-{attempt}")).unwrap();
        assert_eq!(fs::read(&f).unwrap(), b"https://one.example.com");
        assert_eq!(fs::read(&first).unwrap(), b"stranger", "the colliding foreign file is never removed or overwritten");
        // every candidate taken: gives up with AlreadyExists and leaves the target alone
        let g = d.join("other.txt");
        fs::write(d.join("other.txt.same.tmp"), b"x").unwrap();
        let e = write_atomic_with(&g, b"y", |_| "same".to_string()).unwrap_err();
        assert_eq!(e.kind(), std::io::ErrorKind::AlreadyExists);
        assert!(!g.exists());
        let _ = fs::remove_dir_all(&d);
    }

    #[test]
    fn suffixes_differ_per_call() {
        assert_ne!(temp_suffix(0), temp_suffix(0));
    }
}
