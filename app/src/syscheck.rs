use std::os::windows::process::CommandExt;
use std::process::{Command, Stdio};

use serde_json::Value;

use crate::jobs::CREATE_NO_WINDOW;

pub fn parse_syscheck(stdout: &str) -> Option<Value> {
    stdout.lines().filter(|l| l.starts_with('{')).find_map(|l| serde_json::from_str(l).ok())
}

pub fn run(exe: &str) -> Result<Value, String> {
    let out = Command::new(exe)
        .arg("syscheck")
        .stdin(Stdio::null())
        .stderr(Stdio::null())
        .creation_flags(CREATE_NO_WINDOW)
        .output()
        .map_err(|e| format!("Could not start the engine: {e}"))?;
    parse_syscheck(&String::from_utf8_lossy(&out.stdout))
        .ok_or_else(|| format!("The engine did not report on this PC (exit code {}).", out.status.code().unwrap_or(-1)))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn finds_the_json_line_among_other_output() {
        let out = "throttle: load 70%, below-normal priority, 8 of 12 cores\n{\"ok\":true,\"gpu\":\"Test\"}\n";
        let v = parse_syscheck(out).unwrap();
        assert_eq!(v["ok"], true);
        assert_eq!(v["gpu"], "Test");
    }

    #[test]
    fn no_json_line_is_none() {
        assert!(parse_syscheck("unknown command: syscheck\n").is_none());
        assert!(parse_syscheck("{broken\n").is_none());
    }
}
