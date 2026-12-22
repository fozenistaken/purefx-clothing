//! Runs the engine (or another helper) for one job at a time: its output goes into the interface line by line, its
//! end with the exit code. Cancel ends the whole process tree (the engine starts helpers of its own), and Windows ends
//! it when the app dies.

use std::io::{BufRead, BufReader, Read, Write};
use std::os::windows::process::CommandExt;
use std::process::{Child, Command, Stdio};
use std::sync::{Arc, Mutex};
use std::thread;

use serde_json::{json, Value};
use tao::event_loop::EventLoopProxy;

use crate::report::{rotate_logs, safe_name};
use crate::system::EndWithApp;
use crate::{data_dir, emit, UserEvent};

pub const CREATE_NO_WINDOW: u32 = 0x0800_0000;

fn now_secs() -> i64 {
    std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0) as i64
}

/// Seconds since 1970 as UTC (year, month, day, hour, minute, second), without a date crate.
fn utc_parts(s: i64) -> (i64, i64, i64, i64, i64, i64) {
    let (days, rem) = (s.div_euclid(86400), s.rem_euclid(86400));
    // civil-from-days (Howard Hinnant)
    let z = days + 719468; let era = z.div_euclid(146097); let doe = z - era * 146097;
    let yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365; let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153; let d = doy - (153 * mp + 2) / 5 + 1; let m = if mp < 10 { mp + 3 } else { mp - 9 };
    let y = yoe + era * 400 + if m <= 2 { 1 } else { 0 };
    (y, m, d, rem / 3600, rem % 3600 / 60, rem % 60)
}

fn stamp() -> String {
    let (y, m, d, h, mi, s) = utc_parts(now_secs());
    format!("{y:04}-{m:02}-{d:02} {h:02}:{mi:02}:{s:02} UTC")
}

fn file_stamp_at(secs: i64) -> String {
    let (y, m, d, h, mi, s) = utc_parts(secs);
    format!("{y:04}{m:02}{d:02}-{h:02}{mi:02}{s:02}")
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn file_stamp_is_utc_and_sortable() {
        assert_eq!(file_stamp_at(0), "19700101-000000");
        assert_eq!(file_stamp_at(1_796_212_800), "20261202-120000");
        assert!(file_stamp_at(1_796_212_801) > file_stamp_at(1_796_212_800));
    }

    #[test]
    fn run_log_name_keeps_only_safe_characters() {
        let p = run_log_path(std::path::Path::new("logs"), 1_796_212_800, "fit: m/f");
        assert_eq!(p.file_name().unwrap().to_string_lossy(), "20261202-120000-fit__m_f.log");
    }
}

const KEPT_RUN_LOGS: usize = 10;

fn run_log_path(dir: &std::path::Path, secs: i64, name: &str) -> std::path::PathBuf {
    dir.join(format!("{}-{}.log", file_stamp_at(secs), safe_name(name)))
}

/// Where a job's output lines are written: the project's job log (<output>\_jobs\log.txt) when the interface names
/// one, and a log file of its own in %APPDATA%\PureFX\logs, of which the newest ten are kept.
#[derive(Clone)]
struct Logs(Vec<Arc<Mutex<std::fs::File>>>);

impl Logs {
    fn open(a: &Value, name: &str) -> Logs {
        let mut paths = Vec::new();
        if let Some(p) = a.get("logFile").and_then(|v| v.as_str()).filter(|s| !s.is_empty()) {
            paths.push(std::path::PathBuf::from(p));
        }
        let run_logs = data_dir().join("logs");
        paths.push(run_log_path(&run_logs, now_secs(), name));
        let files = paths.iter().filter_map(|p| {
            if let Some(d) = p.parent() { let _ = std::fs::create_dir_all(d); }
            std::fs::OpenOptions::new().create(true).append(true).open(p).ok().map(|f| Arc::new(Mutex::new(f)))
        }).collect();
        let _ = rotate_logs(&run_logs, KEPT_RUN_LOGS);
        Logs(files)
    }

    fn line(&self, text: &str) {
        for f in &self.0 {
            let _ = writeln!(f.lock().unwrap(), "{text}");
        }
    }
}

#[derive(Default)]
pub struct Runner {
    child: Arc<Mutex<Option<Child>>>,
    job: Option<EndWithApp>,
}

impl Runner {
    pub fn running(&self) -> bool {
        let mut g = self.child.lock().unwrap();
        match g.as_mut() {
            Some(c) => matches!(c.try_wait(), Ok(None)),
            None => false,
        }
    }

    /// args: { name, exe, args: [..], env: {..}, cwd, config: { path, text }, logFile }
    pub fn start(&mut self, a: &Value, proxy: EventLoopProxy<UserEvent>) -> Result<(), String> {
        if self.running() {
            return Err("Another job is still running. Wait for it or cancel it first.".into());
        }
        let name = a.get("name").and_then(|v| v.as_str()).unwrap_or("job").to_string();
        let logs = Logs::open(a, &name);
        let exe_text = a.get("exe").and_then(|v| v.as_str()).unwrap_or("");
        logs.line(&format!("-- {} {name}: {exe_text} {}", stamp(), a.get("args").map(|v| v.to_string()).unwrap_or_default()));
        let result = self.launch(a, proxy, name.clone(), logs.clone());
        if let Err(e) = &result {
            logs.line(&format!("-- {} {name} failed to start: {e}", stamp()));
        }
        result
    }

    fn launch(&mut self, a: &Value, proxy: EventLoopProxy<UserEvent>, name: String, logs: Logs) -> Result<(), String> {
        let exe = a.get("exe").and_then(|v| v.as_str()).ok_or("No program to run")?;
        if !std::path::Path::new(exe).exists() {
            return Err(format!("The engine was not found at {exe}. Set its place under Settings."));
        }
        if let Some(cfg) = a.get("config").filter(|v| !v.is_null()) {
            let p = cfg.get("path").and_then(|v| v.as_str()).ok_or("config without path")?;
            let t = cfg.get("text").and_then(|v| v.as_str()).unwrap_or("");
            if let Some(dir) = std::path::Path::new(p).parent() {
                std::fs::create_dir_all(dir).map_err(|e| format!("Could not make {}: {e}", dir.display()))?;
            }
            std::fs::write(p, t).map_err(|e| format!("Could not write {p}: {e}"))?;
        }
        let mut cmd = Command::new(exe);
        if let Some(list) = a.get("args").and_then(|v| v.as_array()) {
            for x in list {
                if let Some(s) = x.as_str() { cmd.arg(s); }
            }
        }
        if let Some(env) = a.get("env").and_then(|v| v.as_object()) {
            for (k, v) in env {
                if let Some(s) = v.as_str() { cmd.env(k, s); }
            }
        }
        if let Some(cwd) = a.get("cwd").and_then(|v| v.as_str()).filter(|s| !s.is_empty()) {
            let _ = std::fs::create_dir_all(cwd);
            cmd.current_dir(cwd);
        }
        cmd.stdin(Stdio::null()).stdout(Stdio::piped()).stderr(Stdio::piped()).creation_flags(CREATE_NO_WINDOW);
        let mut child = cmd.spawn().map_err(|e| format!("Could not start {exe}: {e}"))?;
        if self.job.is_none() { self.job = EndWithApp::new(); }
        if !self.job.as_ref().is_some_and(|j| j.add(&child)) { logs.line("-- note: this step keeps running if PureFX is ended by force"); }
        let out = child.stdout.take();
        let err = child.stderr.take();
        *self.child.lock().unwrap() = Some(child);

        let pump = |stream: Option<Box<dyn Read + Send>>, which: &'static str, p: EventLoopProxy<UserEvent>, n: String| {
            let lf = logs.clone();
            if let Some(s) = stream {
                thread::spawn(move || {
                    let mut r = BufReader::new(s);
                    let mut buf = Vec::new();
                    loop {
                        buf.clear();
                        match r.read_until(b'\n', &mut buf) {
                            Ok(0) | Err(_) => break,
                            Ok(_) => {
                                let line = String::from_utf8_lossy(&buf).trim_end_matches(['\r', '\n']).to_string();
                                for part in line.split('\r').filter(|x| !x.trim().is_empty()) {
                                    lf.line(part);
                                    emit(&p, "line", json!({ "name": n, "stream": which, "text": part }));
                                }
                            }
                        }
                    }
                });
            }
        };
        pump(out.map(|o| Box::new(o) as Box<dyn Read + Send>), "out", proxy.clone(), name.clone());
        pump(err.map(|o| Box::new(o) as Box<dyn Read + Send>), "err", proxy.clone(), name.clone());

        let holder = self.child.clone();
        thread::spawn(move || loop {
            thread::sleep(std::time::Duration::from_millis(300));
            let mut g = holder.lock().unwrap();
            let done = match g.as_mut() {
                Some(c) => match c.try_wait() {
                    Ok(Some(st)) => Some(st.code().unwrap_or(-1)),
                    Ok(None) => None,
                    Err(_) => Some(-1),
                },
                None => Some(-2),
            };
            if let Some(code) = done {
                *g = None;
                drop(g);
                // let the output pumps finish their last lines first
                thread::sleep(std::time::Duration::from_millis(250));
                logs.line(&format!("-- {} {name} ended with code {code}", stamp()));
                emit(&proxy, "done", json!({ "name": name, "code": code }));
                break;
            }
        });
        Ok(())
    }

    pub fn cancel(&mut self) {
        let g = self.child.lock().unwrap();
        if let Some(c) = g.as_ref() {
            let pid = c.id();
            let _ = Command::new("taskkill").args(["/T", "/F", "/PID", &pid.to_string()]).creation_flags(CREATE_NO_WINDOW).status();
        }
    }
}
