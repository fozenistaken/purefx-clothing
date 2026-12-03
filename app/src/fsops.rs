//! File work the interface asks for: settings, reading reports, writing item files, copying the run-ready output,
//! opening a folder in Explorer. Only paths the interface passes (the user's own folders) are touched.

use std::fs;
use std::os::windows::process::CommandExt;
use std::path::{Path, PathBuf};
use std::process::Command;

use serde_json::{json, Value};

use crate::{data_dir, exe_dir};

fn s<'a>(a: &'a Value, k: &str) -> Result<&'a str, String> {
    a.get(k).and_then(|v| v.as_str()).ok_or_else(|| format!("missing {k}"))
}

fn copy_tree(from: &Path, to: &Path, count: &mut u64) -> Result<(), String> {
    if from.is_file() {
        if let Some(p) = to.parent() { fs::create_dir_all(p).map_err(|e| e.to_string())?; }
        fs::copy(from, to).map_err(|e| format!("{}: {e}", from.display()))?;
        *count += 1;
        return Ok(());
    }
    fs::create_dir_all(to).map_err(|e| format!("{}: {e}", to.display()))?;
    for e in fs::read_dir(from).map_err(|e| format!("{}: {e}", from.display()))? {
        let e = e.map_err(|e| e.to_string())?;
        copy_tree(&e.path(), &to.join(e.file_name()), count)?;
    }
    Ok(())
}

/// The engine lies next to the app: engine\purefx-engine.exe.
fn default_engine(base: &Path) -> PathBuf {
    base.join("engine").join("purefx-engine.exe")
}

/// Data that ships with the app, next to it in data\: key the interface uses, file name, whether a run needs it.
const DATA_FILES: [(&str, &str, bool); 8] = [
    ("posesM", "poses_m_calm.json", true),
    ("posesF", "poses_f.json", true),
    ("posesMAll", "poses_m.json", false),
    ("forced", "forced_game.txt", true),
    ("wardrobe", "purefx_wardrobe", false),
    ("ymtTemplate", "template.ymt", true),
    ("glovesM", "gloves_m.json", true),
    ("pipeline", "pipeline.json", true),
];

fn default_data(base: &Path) -> Value {
    let d = base.join("data");
    Value::Object(DATA_FILES.iter().map(|(key, file, _)| (key.to_string(), json!(d.join(file).to_string_lossy()))).collect())
}

/// One plain sentence per shipped file that is not there.
pub fn missing_files(base: &Path) -> Vec<String> {
    let mut out = Vec::new();
    if !default_engine(base).exists() {
        out.push(r"PureFX is missing engine\purefx-engine.exe. Reinstall it.".to_string());
    }
    for (_, file, required) in DATA_FILES {
        if required && !base.join("data").join(file).exists() {
            out.push(format!(r"PureFX is missing data\{file}. Reinstall it."));
        }
    }
    out
}

/// The only addresses the page may open in the browser.
const LINKS: [&str; 3] = ["https://discord.gg/XGfdb8KCKU", "https://purefx.dev", "https://github.com/dexyfex/CodeWalker"];

pub fn handle(cmd: &str, a: &Value) -> Result<Value, String> {
    match cmd {
        "getEnv" => Ok(json!({
            "version": env!("CARGO_PKG_VERSION"),
            "dataDir": data_dir().to_string_lossy(),
            "engine": default_engine(&exe_dir()).to_string_lossy(),
            "data": default_data(&exe_dir()),
            "missing": missing_files(&exe_dir()),
            "cores": std::thread::available_parallelism().map(|n| n.get()).unwrap_or(4),
        })),
        // projects: one settings file per project in %APPDATA%\PureFX\projects, the open one named in current.txt
        // (PUREFX_PROJECT picks another). The first single settings.json becomes the project "Default".
        "loadSettings" => {
            let dir = data_dir().join("projects");
            let _ = fs::create_dir_all(&dir);
            let old = data_dir().join("settings.json");
            if old.exists() && fs::read_dir(&dir).map(|r| r.count() == 0).unwrap_or(true) {
                let _ = fs::copy(&old, dir.join("Default.json"));
                let _ = fs::write(data_dir().join("current.txt"), "Default");
                let _ = fs::rename(&old, data_dir().join("settings.json.moved"));
            }
            let name = a.get("name").and_then(|v| v.as_str()).map(String::from)
                .or_else(|| std::env::var("PUREFX_PROJECT").ok())
                .or_else(|| fs::read_to_string(data_dir().join("current.txt")).ok().map(|t| t.trim().to_string()))
                .filter(|n| !n.is_empty()).unwrap_or_else(|| "Default".into());
            let settings = fs::read_to_string(dir.join(format!("{name}.json"))).ok().and_then(|t| serde_json::from_str::<Value>(&t).ok()).unwrap_or(Value::Null);
            Ok(json!({ "name": name, "settings": settings }))
        }
        "saveSettings" => {
            let name = s(a, "name")?.replace(['\\', '/', ':', '*', '?', '"', '<', '>', '|'], "_");
            let dir = data_dir().join("projects");
            fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
            let t = serde_json::to_string_pretty(a.get("settings").unwrap_or(&Value::Null)).map_err(|e| e.to_string())?;
            fs::write(dir.join(format!("{name}.json")), t).map_err(|e| e.to_string())?;
            if std::env::var("PUREFX_PROJECT").is_err() { let _ = fs::write(data_dir().join("current.txt"), &name); }
            Ok(Value::Null)
        }
        "listProjects" => {
            let mut names: Vec<String> = fs::read_dir(data_dir().join("projects")).map(|r| r.flatten()
                .filter_map(|e| e.file_name().to_string_lossy().strip_suffix(".json").map(String::from)).collect()).unwrap_or_default();
            names.sort();
            Ok(json!(names))
        }
        "deleteProject" => {
            let _ = fs::remove_file(data_dir().join("projects").join(format!("{}.json", s(a, "name")?)));
            Ok(Value::Null)
        }
        "readText" => {
            let p = s(a, "path")?;
            match fs::read(p) {
                Ok(b) => Ok(json!(String::from_utf8_lossy(&b).trim_start_matches('\u{feff}').to_string())),
                Err(_) => Ok(Value::Null),
            }
        }
        "writeText" => {
            let p = s(a, "path")?;
            if let Some(d) = Path::new(p).parent() { fs::create_dir_all(d).map_err(|e| e.to_string())?; }
            fs::write(p, s(a, "text")?).map_err(|e| format!("{p}: {e}"))?;
            Ok(Value::Null)
        }
        "removeFile" => {
            let p = s(a, "path")?;
            match fs::remove_file(p) {
                Ok(()) => Ok(json!(true)),
                Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(json!(false)),
                Err(e) => Err(format!("{p}: {e}")),
            }
        }
        "exists" => {
            let list = a.get("paths").and_then(|v| v.as_array()).cloned().unwrap_or_default();
            Ok(json!(list.iter().map(|p| p.as_str().map(|x| Path::new(x).exists()).unwrap_or(false)).collect::<Vec<_>>()))
        }
        "listDir" => {
            let p = s(a, "path")?;
            let mut out = vec![];
            if let Ok(rd) = fs::read_dir(p) {
                for e in rd.flatten() {
                    let md = e.metadata().ok();
                    out.push(json!({ "name": e.file_name().to_string_lossy(), "dir": md.as_ref().map(|m| m.is_dir()).unwrap_or(false),
                                     "size": md.as_ref().map(|m| m.len()).unwrap_or(0) }));
                }
            }
            Ok(json!(out))
        }
        "copy" => {
            let mut n = 0;
            copy_tree(Path::new(s(a, "from")?), Path::new(s(a, "to")?), &mut n)?;
            Ok(json!(n))
        }
        "openPath" => {
            let p = s(a, "path")?;
            Command::new("explorer").arg(p).creation_flags(0x0800_0000).spawn().map_err(|e| e.to_string())?;
            Ok(Value::Null)
        }
        "showFile" => {
            let p = s(a, "path")?;
            if !Path::new(p).is_file() { return Err(format!("no such file: {p}")); }
            Command::new("explorer").raw_arg(format!("/select,\"{p}\"")).creation_flags(0x0800_0000).spawn().map_err(|e| e.to_string())?;
            Ok(Value::Null)
        }
        "openUrl" => {
            let u = s(a, "url")?;
            if !LINKS.contains(&u) { return Err(format!("not a PureFX link: {u}")); }
            Command::new("explorer").arg(u).creation_flags(0x0800_0000).spawn().map_err(|e| e.to_string())?;
            Ok(Value::Null)
        }
        _ => Err(format!("unknown request {cmd}")),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn install(base: &Path, files: &[&str]) {
        for f in files {
            let p = base.join(f);
            fs::create_dir_all(p.parent().unwrap()).unwrap();
            fs::write(p, "x").unwrap();
        }
    }

    fn temp(name: &str) -> PathBuf {
        let d = std::env::temp_dir().join(format!("purefx-fsops-{name}-{}", std::process::id()));
        let _ = fs::remove_dir_all(&d);
        fs::create_dir_all(&d).unwrap();
        d
    }

    #[test]
    fn complete_install_misses_nothing() {
        let base = temp("full");
        let mut files = vec![r"engine\purefx-engine.exe".to_string()];
        files.extend(DATA_FILES.iter().filter(|f| f.2).map(|f| format!(r"data\{}", f.1)));
        install(&base, &files.iter().map(String::as_str).collect::<Vec<_>>());
        assert!(missing_files(&base).is_empty());
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn names_each_missing_file() {
        let base = temp("empty");
        let m = missing_files(&base);
        assert_eq!(m[0], r"PureFX is missing engine\purefx-engine.exe. Reinstall it.");
        assert!(m.contains(&r"PureFX is missing data\pipeline.json. Reinstall it.".to_string()));
        assert!(!m.iter().any(|x| x.contains("poses_m.json") || x.contains("purefx_wardrobe")));
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn open_url_refuses_other_addresses() {
        for u in ["https://example.com", "file:///C:/Windows", "C:\\Windows\\notepad.exe", "https://discord.gg/XGfdb8KCKU.evil"] { // leakscan:ignore
            assert!(handle("openUrl", &json!({ "url": u })).is_err(), "{u}");
        }
    }

    #[test]
    fn show_file_needs_a_file() {
        let base = temp("show");
        assert!(handle("showFile", &json!({ "path": base.join("missing.zip").to_string_lossy() })).is_err());
        assert!(handle("showFile", &json!({ "path": base.to_string_lossy() })).is_err());
    }

    #[test]
    fn remove_file_takes_files_only() {
        let base = temp("remove");
        let f = base.join("match_f.json");
        fs::write(&f, "{}").unwrap();
        let path = |p: &Path| json!({ "path": p.to_string_lossy() });
        assert_eq!(handle("removeFile", &path(&f)).unwrap(), json!(true));
        assert!(!f.exists());
        assert_eq!(handle("removeFile", &path(&f)).unwrap(), json!(false));
        assert!(handle("removeFile", &path(&base)).is_err());
        assert!(base.exists());
        let _ = fs::remove_dir_all(&base);
    }
}
