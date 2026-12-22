//! File work the interface asks for: settings, reading reports, writing item files, copying the run-ready output,
//! opening a folder in Explorer. Only paths the interface passes (the user's own folders) are touched.

use std::fs;
use std::io::{self, ErrorKind, Write};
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

/// Tries again for half a second while another program (a virus scanner, a backup) has the file open.
fn patient<T>(mut work: impl FnMut() -> io::Result<T>) -> io::Result<T> {
    const ACCESS_DENIED: i32 = 5;
    const SHARING_VIOLATION: i32 = 32;
    const LOCK_VIOLATION: i32 = 33;
    for _ in 0..5 {
        match work() {
            Err(e) if matches!(e.raw_os_error(), Some(ACCESS_DENIED | SHARING_VIOLATION | LOCK_VIOLATION)) => std::thread::sleep(std::time::Duration::from_millis(100)),
            r => return r,
        }
    }
    work()
}

/// The new text in full or the old file untouched, also when the power fails: written beside it, flushed, then renamed.
fn write_whole(path: &Path, text: &str) -> io::Result<()> {
    let mut temp = path.as_os_str().to_owned();
    temp.push(format!(".{}.tmp", std::process::id()));
    let temp = PathBuf::from(temp);
    let done = fs::File::create(&temp).and_then(|mut f| { f.write_all(text.as_bytes())?; f.sync_all() }).and_then(|_| patient(|| fs::rename(&temp, path)));
    if done.is_err() { let _ = fs::remove_file(&temp); }
    done
}

/// A file's text without its byte order mark; None when there is no such file.
fn read_whole(path: &Path) -> Result<Option<String>, String> {
    match patient(|| fs::read(path)) {
        Ok(b) => Ok(Some(String::from_utf8_lossy(&b).trim_start_matches('\u{feff}').to_string())),
        Err(e) if e.kind() == ErrorKind::NotFound => Ok(None),
        Err(e) => Err(format!("{}: {e}", path.display())),
    }
}

/// Puts a file that can't be used aside as <name>.bad (.bad2, .bad3, ...) and returns that name.
fn keep_bad(path: &Path) -> Result<String, String> {
    let name = path.file_name().ok_or("no file name")?.to_string_lossy();
    let bad = (1..).map(|n| if n == 1 { format!("{name}.bad") } else { format!("{name}.bad{n}") }).find(|b| !path.with_file_name(b).exists()).unwrap();
    patient(|| fs::rename(path, path.with_file_name(&bad))).map_err(|e| format!("{}: {e}", path.display()))?;
    Ok(bad)
}

/// <server>\resources\<folder>\<name>, spelled out from the server folder's real place; None for names that would
/// leave it.
fn exported(server: &Path, folder: &str, name: &str) -> Option<PathBuf> {
    let plain = |p: &str| !p.is_empty() && p != "." && p != ".." && !p.contains([':', '\\', '/']);
    let mut dir = fs::canonicalize(server).ok()?.join("resources");
    for part in folder.split(['\\', '/']).filter(|p| !p.is_empty()) {
        if !plain(part) { return None; }
        dir.push(part);
    }
    plain(name).then(|| dir.join(name))
}

/// Whether a path from `exported` is what it says, so no link on the way leads somewhere else.
fn unlinked(path: &Path) -> bool {
    fs::canonicalize(path).is_ok_and(|real| real.to_string_lossy().to_lowercase() == path.to_string_lossy().to_lowercase())
}

/// Removes the stream folder of a resource in the server folder, before its files are copied there again. False, and
/// nothing removed, when that folder is not inside the server folder or `from` lies in it.
fn clear_stream(server: &Path, folder: &str, name: &str, from: &Path) -> Result<bool, String> {
    if !server.exists() { return Ok(true); }
    let Some(dir) = exported(server, folder, name) else { return Ok(false) };
    let stream = dir.join("stream");
    if fs::symlink_metadata(&stream).is_err_and(|e| e.kind() == ErrorKind::NotFound) { return Ok(true); }
    if !unlinked(&stream) || fs::canonicalize(from).is_ok_and(|f| f.starts_with(&dir)) { return Ok(false); }
    fs::remove_dir_all(&stream).map_err(|e| format!("{}: {e}", stream.display()))?;
    Ok(true)
}

/// Removes the <name>_partN folders of the exported resources `names` that are not in `names` themselves, and returns
/// what was removed.
fn clear_parts(server: &Path, folder: &str, names: &[&str]) -> Result<Vec<String>, String> {
    let kept: Vec<String> = names.iter().map(|n| n.to_lowercase()).collect();
    let Some(dir) = exported(server, folder, "x").and_then(|p| p.parent().map(Path::to_path_buf)) else { return Ok(vec![]) };
    let mut gone = vec![];
    for e in fs::read_dir(&dir).into_iter().flatten().flatten() {
        let name = e.file_name().to_string_lossy().to_string();
        let low = name.to_lowercase();
        let part = low.rsplit_once("_part").is_some_and(|(of, n)| !n.is_empty() && n.bytes().all(|b| b.is_ascii_digit()) && kept.iter().any(|k| k == of));
        if !part || kept.contains(&low) || !e.file_type().is_ok_and(|t| t.is_dir()) || !unlinked(&e.path()) { continue; }
        fs::remove_dir_all(e.path()).map_err(|x| format!("{}: {x}", e.path().display()))?;
        gone.push(name);
    }
    Ok(gone)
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
const LINKS: [&str; 3] = ["https://discord.purefx.dev", "https://purefx.dev", "https://github.com/dexyfex/CodeWalker"];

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
            let file = dir.join(format!("{name}.json"));
            let (settings, bad) = match read_whole(&file)?.map(|t| serde_json::from_str::<Value>(&t)) {
                None => (Value::Null, None),
                Some(Ok(v)) => (v, None),
                Some(Err(_)) => (Value::Null, Some(keep_bad(&file)?)),
            };
            Ok(json!({ "name": name, "settings": settings, "bad": bad }))
        }
        "saveSettings" => {
            let name = s(a, "name")?.replace(['\\', '/', ':', '*', '?', '"', '<', '>', '|'], "_");
            let dir = data_dir().join("projects");
            fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
            let t = serde_json::to_string_pretty(a.get("settings").unwrap_or(&Value::Null)).map_err(|e| e.to_string())?;
            write_whole(&dir.join(format!("{name}.json")), &t).map_err(|e| e.to_string())?;
            if std::env::var("PUREFX_PROJECT").is_err() { let _ = write_whole(&data_dir().join("current.txt"), &name); }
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
            Ok(json!(read_whole(Path::new(s(a, "path")?))?))
        }
        "keepBad" => Ok(json!(keep_bad(Path::new(s(a, "path")?))?)),
        "writeText" => {
            let p = s(a, "path")?;
            if let Some(d) = Path::new(p).parent() { fs::create_dir_all(d).map_err(|e| e.to_string())?; }
            write_whole(Path::new(p), s(a, "text")?).map_err(|e| format!("{p}: {e}"))?;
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
        "clearStream" => Ok(json!(clear_stream(Path::new(s(a, "server")?), s(a, "folder")?, s(a, "name")?, Path::new(s(a, "from")?))?)),
        "clearParts" => {
            let names: Vec<&str> = a.get("names").and_then(|v| v.as_array()).map(|l| l.iter().filter_map(|x| x.as_str()).collect()).unwrap_or_default();
            Ok(json!(clear_parts(Path::new(s(a, "server")?), s(a, "folder")?, &names)?))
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

    fn files(dir: &Path) -> Vec<String> {
        let mut names: Vec<String> = fs::read_dir(dir).unwrap().flatten().map(|e| e.file_name().to_string_lossy().to_string()).collect();
        names.sort();
        names
    }

    #[test]
    fn a_written_file_replaces_the_old_one_whole() {
        let base = temp("write");
        let write = |name: &str, text: &str| handle("writeText", &json!({ "path": base.join("new").join(name).to_string_lossy(), "text": text })).unwrap();
        write("Server.json", "first, and longer");
        write("server.json", "second");
        assert_eq!(files(&base.join("new")), ["server.json"]);
        assert_eq!(fs::read_to_string(base.join("new").join("server.json")).unwrap(), "second");
        fs::create_dir_all(base.join("folder")).unwrap();
        assert!(write_whole(&base.join("folder"), "x").is_err());
        assert_eq!(files(&base), ["folder", "new"]);
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn only_a_missing_file_reads_as_nothing() {
        use std::os::windows::fs::OpenOptionsExt;
        let base = temp("read");
        let read = |p: &Path| handle("readText", &json!({ "path": p.to_string_lossy() }));
        assert!(read(&base.join("no.json")).unwrap().is_null());
        assert!(read(&base.join("no").join("no.json")).unwrap().is_null());
        let f = base.join("library.json");
        fs::write(&f, "\u{feff}{}").unwrap();
        assert_eq!(read(&f).unwrap(), json!("{}"));
        let held = fs::OpenOptions::new().read(true).share_mode(0).open(&f).unwrap();
        assert!(read(&f).is_err());
        drop(held);
        assert_eq!(read(&f).unwrap(), json!("{}"));
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn a_bad_file_is_kept_under_a_free_name() {
        let base = temp("bad");
        let f = base.join("library.json");
        for (text, kept) in [("one", "library.json.bad"), ("two", "library.json.bad2")] {
            fs::write(&f, text).unwrap();
            assert_eq!(handle("keepBad", &json!({ "path": f.to_string_lossy() })).unwrap(), json!(kept));
            assert_eq!(fs::read_to_string(base.join(kept)).unwrap(), text);
            assert!(!f.exists());
        }
        let _ = fs::remove_dir_all(&base);
    }

    fn link(at: &Path, to: &Path) {
        assert!(Command::new("cmd").args(["/c", "mklink", "/J"]).arg(at).arg(to).stdout(std::process::Stdio::null()).status().unwrap().success());
    }

    #[test]
    fn clearing_takes_only_the_stream_folder_of_the_named_resource() {
        let base = temp("stream");
        let server = base.join("out").join("server");
        let res = server.join("resources").join("[purefx]");
        install(&res, &[r"pack\stream\a\x.ydd", r"pack\fxmanifest.lua", r"pack\stream_old\x.ydd", r"other\stream\y.ydd"]);
        install(&base, &[r"source\stream\x.ydd", r"live\mine\stream\z.ydd"]);
        let from = base.join("source");
        let clear = |folder: &str, name: &str, from: &Path| clear_stream(&server, folder, name, from).unwrap();
        assert!(!clear("[purefx]", "pack", &res.join("pack")));
        assert!(res.join(r"pack\stream\a\x.ydd").exists());
        assert!(clear("[purefx]", "pack", &from));
        assert_eq!(files(&res.join("pack")), ["fxmanifest.lua", "stream_old"]);
        assert!(clear("[purefx]", "pack", &from) && clear("[purefx]", "new", &from));
        for (folder, name) in [("[purefx]", ".."), ("[purefx]", r"..\..\..\..\source"), (r"..\..\..", "source"), ("[purefx]", ""), (".", "source")] {
            assert!(!clear(folder, name, &from), "{folder} {name}");
        }
        link(&res.join("linked"), &base.join("live").join("mine"));
        link(&server.join("resources").join("[live]"), &base.join("live"));
        fs::create_dir_all(res.join("half")).unwrap();
        link(&res.join("half").join("stream"), &from.join("stream"));
        assert!(!clear("[purefx]", "linked", &from) && !clear("[live]", "mine", &from) && !clear("[purefx]", "half", &base));
        assert!(base.join(r"live\mine\stream\z.ydd").exists() && from.join(r"stream\x.ydd").exists() && res.join(r"other\stream\y.ydd").exists());
        assert!(clear_stream(&base.join("none"), "[purefx]", "pack", &from).unwrap());
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn only_parts_of_exported_resources_that_are_not_exported_go() {
        let base = temp("parts");
        let res = base.join("resources").join("[purefx]");
        install(&res, &[r"kit\a", r"kit_part2\a", r"Kit_part3\a", r"kit_part\a", r"kit_partx\a", r"kits_part2\a", r"mine\a"]);
        install(&base, &[r"elsewhere\a"]);
        link(&res.join("kit_part4"), &base.join("elsewhere"));
        assert_eq!(clear_parts(&base, "[purefx]", &["kit", "kit_part2"]).unwrap(), ["Kit_part3"]);
        assert_eq!(files(&res), ["kit", "kit_part", "kit_part2", "kit_part4", "kit_partx", "kits_part2", "mine"]);
        assert!(base.join(r"elsewhere\a").exists());
        assert!(clear_parts(&base.join("none"), "[purefx]", &["kit"]).unwrap().is_empty());
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn open_url_refuses_other_addresses() {
        for u in ["https://example.com", "file:///C:/Windows", "C:\\Windows\\notepad.exe", "https://discord.purefx.dev.evil"] { // leakscan:ignore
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
