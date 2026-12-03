use std::fs;
use std::io;
use std::path::Path;

pub fn migrate_data(old: &Path, new: &Path) -> io::Result<bool> {
    let old_projects = old.join("projects");
    if !old_projects.is_dir() {
        return Ok(false);
    }
    let new_projects = new.join("projects");
    let new_has_projects = match fs::read_dir(&new_projects) {
        Ok(mut entries) => entries.next().is_some(),
        Err(_) => false,
    };
    if new_has_projects {
        return Ok(false);
    }
    fs::create_dir_all(&new_projects)?;
    let mut copied = false;
    for entry in fs::read_dir(&old_projects)? {
        let path = entry?.path();
        if path.is_file() && path.extension().map(|e| e == "json").unwrap_or(false) {
            if let Some(name) = path.file_name() {
                fs::copy(&path, new_projects.join(name))?;
                copied = true;
            }
        }
    }
    let current = old.join("current.txt");
    if current.is_file() {
        fs::copy(&current, new.join("current.txt"))?;
    }
    Ok(copied)
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::PathBuf;

    fn temp(name: &str) -> PathBuf {
        let d = std::env::temp_dir().join(format!("purefx-migrate-{name}-{}", std::process::id()));
        let _ = fs::remove_dir_all(&d);
        fs::create_dir_all(&d).unwrap();
        d
    }

    fn old_with_project(root: &Path) -> PathBuf {
        let old = root.join("old");
        fs::create_dir_all(old.join("projects")).unwrap();
        fs::write(old.join("projects").join("A.json"), "{\"a\":1}").unwrap();
        fs::write(old.join("current.txt"), "A").unwrap();
        old
    }

    #[test]
    fn copies_projects_once() {
        let root = temp("once");
        let old = old_with_project(&root);
        let new = root.join("new");
        assert!(migrate_data(&old, &new).unwrap());
        assert_eq!(fs::read_to_string(new.join("projects").join("A.json")).unwrap(), "{\"a\":1}");
        assert_eq!(fs::read_to_string(new.join("current.txt")).unwrap(), "A");
        fs::write(new.join("projects").join("A.json"), "{\"a\":2}").unwrap();
        assert!(!migrate_data(&old, &new).unwrap());
        assert_eq!(fs::read_to_string(new.join("projects").join("A.json")).unwrap(), "{\"a\":2}");
        let _ = fs::remove_dir_all(&root);
    }

    #[test]
    fn keeps_old() {
        let root = temp("keep");
        let old = old_with_project(&root);
        migrate_data(&old, &root.join("new")).unwrap();
        assert!(old.join("projects").join("A.json").exists());
        assert!(old.join("current.txt").exists());
        let _ = fs::remove_dir_all(&root);
    }

    #[test]
    fn skips_when_new_has_projects() {
        let root = temp("skip");
        let old = old_with_project(&root);
        let new = root.join("new");
        fs::create_dir_all(new.join("projects")).unwrap();
        fs::write(new.join("projects").join("B.json"), "{}").unwrap();
        assert!(!migrate_data(&old, &new).unwrap());
        assert!(!new.join("projects").join("A.json").exists());
        assert!(!new.join("current.txt").exists());
        let _ = fs::remove_dir_all(&root);
    }

    #[test]
    fn nothing_to_copy_without_old_data() {
        let root = temp("none");
        assert!(!migrate_data(&root.join("missing"), &root.join("new")).unwrap());
        let _ = fs::remove_dir_all(&root);
    }
}
