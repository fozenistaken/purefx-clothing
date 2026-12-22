use std::os::windows::io::AsRawHandle;
use std::process::Child;

use serde_json::{json, Value};
use windows_sys::Win32::Foundation::{CloseHandle, HANDLE, INVALID_HANDLE_VALUE, RECT};
use windows_sys::Win32::Graphics::Gdi::{GetMonitorInfoW, MonitorFromWindow, MONITORINFO, MONITOR_DEFAULTTONEAREST};
use windows_sys::Win32::System::Diagnostics::ToolHelp::{CreateToolhelp32Snapshot, Process32FirstW, Process32NextW, PROCESSENTRY32W, TH32CS_SNAPPROCESS};
use windows_sys::Win32::System::JobObjects::{
    AssignProcessToJobObject, CreateJobObjectW, JobObjectExtendedLimitInformation, SetInformationJobObject, JOBOBJECT_EXTENDED_LIMIT_INFORMATION,
    JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE,
};
use windows_sys::Win32::System::Power::{SetThreadExecutionState, ES_CONTINUOUS, ES_SYSTEM_REQUIRED};
use windows_sys::Win32::UI::WindowsAndMessaging::{GetForegroundWindow, GetShellWindow, GetWindowRect, GetWindowThreadProcessId};

pub fn keep_awake(on: bool) {
    unsafe { SetThreadExecutionState(if on { ES_CONTINUOUS | ES_SYSTEM_REQUIRED } else { ES_CONTINUOUS }) };
}

/// A Windows job object: Windows ends every process in it, and the helpers those started, when the app is gone, however
/// it ended.
pub struct EndWithApp(HANDLE);

impl EndWithApp {
    pub fn new() -> Option<EndWithApp> {
        unsafe {
            let job = CreateJobObjectW(std::ptr::null(), std::ptr::null());
            if job.is_null() {
                return None;
            }
            let made = EndWithApp(job);
            let mut info: JOBOBJECT_EXTENDED_LIMIT_INFORMATION = std::mem::zeroed();
            info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
            let size = std::mem::size_of_val(&info) as u32;
            (SetInformationJobObject(job, JobObjectExtendedLimitInformation, (&raw const info).cast(), size) != 0).then_some(made)
        }
    }

    pub fn add(&self, child: &Child) -> bool {
        unsafe { AssignProcessToJobObject(self.0, child.as_raw_handle()) != 0 }
    }
}

impl Drop for EndWithApp {
    fn drop(&mut self) {
        unsafe { CloseHandle(self.0) };
    }
}

fn is_game(exe: &str) -> bool {
    let e = exe.to_ascii_lowercase();
    e == "gta5.exe" || e == "gta5_enhanced.exe" || (e.starts_with("fivem_") && e.ends_with("_gtaprocess.exe"))
}

fn running_game() -> Option<String> {
    unsafe {
        let snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if snap == INVALID_HANDLE_VALUE {
            return None;
        }
        let mut entry: PROCESSENTRY32W = std::mem::zeroed();
        entry.dwSize = std::mem::size_of::<PROCESSENTRY32W>() as u32;
        let mut found = None;
        let mut ok = Process32FirstW(snap, &mut entry) != 0;
        while ok {
            let len = entry.szExeFile.iter().position(|&c| c == 0).unwrap_or(entry.szExeFile.len());
            let name = String::from_utf16_lossy(&entry.szExeFile[..len]);
            if is_game(&name) {
                found = Some(name);
                break;
            }
            ok = Process32NextW(snap, &mut entry) != 0;
        }
        CloseHandle(snap);
        found
    }
}

fn full_screen_other() -> bool {
    unsafe {
        let w = GetForegroundWindow();
        if w.is_null() || w == GetShellWindow() {
            return false;
        }
        let mut pid = 0u32;
        GetWindowThreadProcessId(w, &mut pid);
        if pid == std::process::id() {
            return false;
        }
        let mut r: RECT = std::mem::zeroed();
        if GetWindowRect(w, &mut r) == 0 {
            return false;
        }
        let mut m: MONITORINFO = std::mem::zeroed();
        m.cbSize = std::mem::size_of::<MONITORINFO>() as u32;
        if GetMonitorInfoW(MonitorFromWindow(w, MONITOR_DEFAULTTONEAREST), &mut m) == 0 {
            return false;
        }
        let s = m.rcMonitor;
        r.left <= s.left && r.top <= s.top && r.right >= s.right && r.bottom >= s.bottom
    }
}

pub fn busy() -> Value {
    let game = running_game();
    json!({ "game": game, "fullScreen": game.is_none() && full_screen_other() })
}

#[cfg(test)]
mod tests {
    #[test]
    fn game_processes_are_known() {
        assert!(super::is_game("GTA5.exe"));
        assert!(super::is_game("GTA5_Enhanced.exe"));
        assert!(super::is_game("FiveM_b3258_GTAProcess.exe"));
        assert!(!super::is_game("FiveM.exe"));
        assert!(!super::is_game("FiveM_ChromeBrowser"));
    }

    #[test]
    fn a_process_in_the_job_ends_with_it() {
        use std::process::{Command, Stdio};
        let job = super::EndWithApp::new().unwrap();
        let mut child = Command::new("ping").args(["-n", "60", "127.0.0.1"]).stdout(Stdio::null()).spawn().unwrap();
        assert!(job.add(&child));
        assert!(child.try_wait().unwrap().is_none());
        drop(job);
        let ended = (0..100).any(|_| {
            std::thread::sleep(std::time::Duration::from_millis(50));
            child.try_wait().unwrap().is_some()
        });
        let _ = child.kill();
        assert!(ended);
    }

    #[test]
    fn busy_reads_without_failing() {
        let v = super::busy();
        assert!(v.get("fullScreen").and_then(|x| x.as_bool()).is_some());
    }
}
