use std::fs;
use std::io;
use std::path::{Path, PathBuf};

use serde_json::Value;

const LOG_LINES_IN_REPORT: usize = 200;

fn log_names(dir: &Path) -> Vec<String> {
    let mut names: Vec<String> = match fs::read_dir(dir) {
        Ok(entries) => entries.flatten().filter(|e| e.path().is_file()).map(|e| e.file_name().to_string_lossy().to_string()).filter(|n| n.ends_with(".log")).collect(),
        Err(_) => Vec::new(),
    };
    names.sort();
    names
}

pub fn rotate_logs(dir: &Path, keep: usize) -> io::Result<usize> {
    let names = log_names(dir);
    let surplus = names.len().saturating_sub(keep);
    for name in &names[..surplus] {
        fs::remove_file(dir.join(name))?;
    }
    Ok(surplus)
}

pub fn safe_name(name: &str) -> String {
    name.chars().map(|c| if c.is_ascii_alphanumeric() || c == '-' { c } else { '_' }).collect()
}

pub fn newest_log(dir: &Path, step: &str) -> Option<PathBuf> {
    let suffix = format!("-{}.log", safe_name(step));
    log_names(dir).into_iter().filter(|n| n.ends_with(&suffix)).last().map(|n| dir.join(n))
}

fn newest_log_of_any_step(dir: &Path) -> Option<PathBuf> {
    log_names(dir).pop().map(|n| dir.join(n))
}

/// The text behind the interface's "Copy report" button. args: { step, job, error, allowed: [folders], sys: {..} }.
/// The log of the job that ran last is read from `logs_dir`; a report is made even when there is none.
pub fn from_request(args: &Value, version: &str, logs_dir: &Path) -> String {
    let text = |key: &str| args.get(key).and_then(|v| v.as_str()).unwrap_or("");
    let allowed: Vec<PathBuf> = args
        .get("allowed")
        .and_then(|v| v.as_array())
        .map(|list| list.iter().filter_map(|p| p.as_str()).filter(|p| !p.is_empty()).map(PathBuf::from).collect())
        .unwrap_or_default();
    let log = newest_log(logs_dir, text("job"))
        .or_else(|| newest_log_of_any_step(logs_dir))
        .and_then(|p| fs::read(p).ok())
        .map(|bytes| String::from_utf8_lossy(&bytes).to_string())
        .unwrap_or_else(|| "(no log file)".to_string());
    let mut tail = log.trim_end().to_string();
    if !text("error").is_empty() {
        tail.push_str(&format!("\nError: {}", text("error")));
    }
    make_report(version, text("step"), &tail, args.get("sys").unwrap_or(&Value::Null), &allowed)
}

fn normalize(path: &str) -> String {
    path.replace('/', "\\").trim_end_matches('\\').to_lowercase()
}

fn starts_path(c: &[char], i: usize) -> bool {
    let after_word_char = i > 0 && (c[i - 1].is_alphanumeric() || c[i - 1] == '_');
    if after_word_char {
        return false;
    }
    let drive = c[i].is_ascii_alphabetic() && c.get(i + 1) == Some(&':') && matches!(c.get(i + 2), Some('\\') | Some('/'));
    let unc = c[i] == '\\' && c.get(i + 1) == Some(&'\\') && c.get(i + 2).map(|x| x.is_alphanumeric()).unwrap_or(false);
    drive || unc
}

fn ends_in_extension(segment: &[char]) -> bool {
    let segment = match segment.last() {
        Some('.') => &segment[..segment.len() - 1],
        _ => segment,
    };
    match segment.iter().rposition(|&x| x == '.') {
        Some(dot) if dot > 0 => {
            let ext = &segment[dot + 1..];
            !ext.is_empty() && ext.len() <= 5 && ext.iter().all(|x| x.is_ascii_alphanumeric())
        }
        _ => false,
    }
}

fn path_len(c: &[char], start: usize) -> usize {
    let mut i = start + if c[start] == '\\' { 2 } else { 3 };
    let mut segment_from = i;
    while i < c.len() {
        let ch = c[i];
        let next_is_gap = c.get(i + 1).map(|x| x.is_whitespace()).unwrap_or(true);
        if matches!(ch, '"' | '\'' | '<' | '>' | '|' | '*' | '?' | '\n' | '\r' | '\t') {
            break;
        }
        if matches!(ch, ':' | ',' | ';' | ')' | ']' | '}') && next_is_gap {
            break;
        }
        if ch == ' ' && ends_in_extension(&c[segment_from..i]) {
            break;
        }
        if ch == '\\' || ch == '/' {
            segment_from = i + 1;
        }
        i += 1;
    }
    while i > start && matches!(c[i - 1], '.' | ',' | ';' | ':' | ')' | ']' | '}' | ' ') {
        i -= 1;
    }
    i - start
}

pub fn redact(text: &str, allowed: &[PathBuf]) -> String {
    let allowed: Vec<String> = allowed.iter().map(|p| normalize(&p.to_string_lossy())).filter(|p| !p.is_empty()).collect();
    let chars: Vec<char> = text.chars().collect();
    let mut out = String::with_capacity(text.len());
    let mut i = 0;
    while i < chars.len() {
        if starts_path(&chars, i) {
            let len = path_len(&chars, i);
            let token: String = chars[i..i + len].iter().collect();
            let norm = normalize(&token);
            let kept = allowed.iter().any(|a| norm == *a || norm.starts_with(&format!("{a}\\")));
            out.push_str(if kept { &token } else { "<path>" });
            i += len;
        } else {
            out.push(chars[i]);
            i += 1;
        }
    }
    out
}

fn sys_field(sys: &Value, key: &str) -> String {
    match sys.get(key) {
        Some(Value::String(s)) => s.clone(),
        Some(Value::Null) | None => "unknown".to_string(),
        Some(other) => other.to_string(),
    }
}

pub fn make_report(version: &str, step: &str, log_tail: &str, sys: &Value, allowed: &[PathBuf]) -> String {
    let lines: Vec<&str> = log_tail.lines().collect();
    let tail = &lines[lines.len().saturating_sub(LOG_LINES_IN_REPORT)..];
    let mut report = format!(
        "PureFX {version}\nWindows: {}\nGraphics card: {}\nGame build: {}\nStep: {step}\nExit code: {}\n",
        sys_field(sys, "os"),
        sys_field(sys, "gpu"),
        sys_field(sys, "gameBuild"),
        sys_field(sys, "code"),
    );
    if let Some(problems) = sys.get("problems").and_then(|p| p.as_array()) {
        for p in problems.iter().filter_map(|p| p.as_str()) {
            report.push_str(&format!("System problem: {p}\n"));
        }
    }
    report.push_str(&format!("--- last {} log lines ---\n", tail.len()));
    report.push_str(&tail.join("\n"));
    redact(&report, allowed)
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    fn temp(name: &str) -> PathBuf {
        let d = std::env::temp_dir().join(format!("purefx-report-{name}-{}", std::process::id()));
        let _ = fs::remove_dir_all(&d);
        fs::create_dir_all(&d).unwrap();
        d
    }

    #[test]
    fn rotate_keeps_newest() {
        let dir = temp("rotate");
        for i in 0..12 {
            fs::write(dir.join(format!("20261202-1200{i:02}-analyse.log")), "x").unwrap();
        }
        fs::write(dir.join("notes.txt"), "x").unwrap();
        assert_eq!(rotate_logs(&dir, 10).unwrap(), 2);
        let mut left: Vec<String> = fs::read_dir(&dir).unwrap().flatten().map(|e| e.file_name().to_string_lossy().to_string()).collect();
        left.sort();
        assert_eq!(left.len(), 11);
        assert_eq!(left[0], "20261202-120002-analyse.log");
        assert!(left.contains(&"notes.txt".to_string()));
        assert_eq!(rotate_logs(&dir, 10).unwrap(), 0);
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn rotate_without_folder_is_nothing() {
        assert_eq!(rotate_logs(&std::env::temp_dir().join("purefx-no-such-logs"), 10).unwrap(), 0);
    }

    #[test]
    fn redact_hides_other_paths() {
        let allowed = vec![PathBuf::from(r"E:\Packs")]; // leakscan:ignore
        assert_eq!(redact(r"cannot open C:\Users\bob\x.txt: denied", &allowed), "cannot open <path>: denied"); // leakscan:ignore
        assert_eq!(redact(r"reading E:\Packs\a.ydd failed", &allowed), r"reading E:\Packs\a.ydd failed"); // leakscan:ignore
        assert_eq!(redact(r"E:\packs\b.ydd and D:/Other/c.ytd", &allowed), r"E:\packs\b.ydd and <path>"); // leakscan:ignore
        assert_eq!(redact(r"\\server\share\x.dll missing", &allowed), "<path> missing");
        assert_eq!(redact("no paths here, 12:30 time", &allowed), "no paths here, 12:30 time");
        assert_eq!(redact(r"not found at X:\a\b.exe. Set it up.", &allowed), "not found at <path>. Set it up."); // leakscan:ignore
    }

    #[test]
    fn redact_hides_folders_with_spaces() {
        let out = redact(r#"loaded "C:\Users\John Smith\AppData\a.json" ok"#, &[]); // leakscan:ignore
        assert_eq!(out, r#"loaded "<path>" ok"#);
        assert!(!redact(r"C:\Program Files\Some Tool\bin", &[]).contains("Tool")); // leakscan:ignore
    }

    #[test]
    fn report_has_tail() {
        let log: String = (1..=300).map(|i| format!("line {i}\n")).collect();
        let sys = json!({ "os": "Windows 11 26200", "gpu": "Test GPU", "gameBuild": 3570, "code": 1 });
        let r = make_report("0.1.0", "analyse", &log, &sys, &[]);
        let lines: Vec<&str> = r.lines().collect();
        assert_eq!(lines[0], "PureFX 0.1.0");
        assert!(r.contains("Windows: Windows 11 26200"));
        assert!(r.contains("Graphics card: Test GPU"));
        assert!(r.contains("Game build: 3570"));
        assert!(r.contains("Step: analyse"));
        assert!(r.contains("Exit code: 1"));
        assert!(r.contains("line 300"));
        assert!(r.contains("line 101"));
        assert!(!r.contains("line 100\n"));
    }

    #[test]
    fn report_redacts_log_text() {
        let allowed = vec![PathBuf::from(r"F:\Output")]; // leakscan:ignore
        let r = make_report("0.1.0", "pictures", r"error in C:\Users\bob\x.txt and F:\Output\y.webp", &json!({}), &allowed); // leakscan:ignore
        assert!(!r.contains("bob"));
        assert!(r.contains(r"F:\Output\y.webp")); // leakscan:ignore
    }

    #[test]
    fn request_without_any_log_still_gives_a_report() {
        let sys = json!({ "os": "Windows 11", "code": -1, "problems": ["No DirectX 11 card."] });
        let args = json!({ "job": "analyse", "step": "analyse", "error": r"Could not start C:\Users\bob\x.exe: not found", "allowed": [], "sys": sys }); // leakscan:ignore
        let r = from_request(&args, "0.1.0", &temp("nologs"));
        assert!(r.starts_with("PureFX 0.1.0\n"));
        assert!(r.contains("Error: Could not start <path>: not found"));
        assert!(r.contains("System problem: No DirectX 11 card."));
        assert!(r.contains("(no log file)"));
    }

    #[test]
    fn request_reads_the_newest_log_of_the_job() {
        let dir = temp("request");
        fs::write(dir.join("20261202-100000-extract.log"), "old run\n").unwrap();
        fs::write(dir.join("20261202-110000-extract.log"), "failed at C:\\Secret\\a.ydd\nlast line\n").unwrap(); // leakscan:ignore
        let args = json!({ "job": "extract", "step": "analyse", "allowed": [], "sys": {} });
        let r = from_request(&args, "0.1.0", &dir);
        assert!(r.contains("last line"));
        assert!(!r.contains("old run"));
        assert!(!r.contains("Secret"));
        let fallback = from_request(&json!({ "job": "nothing", "step": "analyse", "allowed": [], "sys": {} }), "0.1.0", &dir);
        assert!(fallback.contains("last line"));
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn newest_log_of_step() {
        let dir = temp("newest");
        for n in ["20261202-100000-analyse.log", "20261202-110000-pictures.log", "20261202-120000-analyse.log"] {
            fs::write(dir.join(n), n).unwrap();
        }
        let p = newest_log(&dir, "analyse").unwrap();
        assert!(p.ends_with("20261202-120000-analyse.log"));
        assert!(newest_log(&dir, "export").is_none());
        let _ = fs::remove_dir_all(&dir);
    }
}
