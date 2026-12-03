use std::sync::{mpsc, Mutex};

use serde_json::{json, Value};
use tao::event_loop::EventLoopProxy;
use velopack::{sources::GithubSource, UpdateCheck, UpdateInfo, UpdateManager};

use crate::{emit, UserEvent};

const REPO: &str = "https://github.com/fozenistaken/purefx-clothing";

static READY: Mutex<Option<UpdateInfo>> = Mutex::new(None);

fn manager() -> Result<UpdateManager, String> {
    UpdateManager::new(GithubSource::new(REPO, None, false), None, None).map_err(|e| e.to_string())
}

/// What is installed and what GitHub's newest release is. A copy that was not installed with the installer (a dev
/// build) answers `installed: false` and asks nothing online.
pub fn check() -> Result<Value, String> {
    let current = env!("CARGO_PKG_VERSION");
    let um = match manager() {
        Ok(um) => um,
        Err(_) => return Ok(json!({ "installed": false, "current": current, "latest": Value::Null })),
    };
    let latest = match um.check_for_updates().map_err(|e| e.to_string())? {
        UpdateCheck::UpdateAvailable(info) => Value::String(info.TargetFullRelease.Version.clone()),
        UpdateCheck::NoUpdateAvailable | UpdateCheck::RemoteIsEmpty => Value::Null,
    };
    Ok(json!({ "installed": true, "current": um.get_current_version_as_string(), "latest": latest }))
}

/// Downloads the newest release, sending `update` events with the percentage, and keeps it for `apply`.
pub fn download(proxy: &EventLoopProxy<UserEvent>) -> Result<Value, String> {
    let um = manager()?;
    let info = match um.check_for_updates().map_err(|e| e.to_string())? {
        UpdateCheck::UpdateAvailable(info) => *info,
        _ => return Ok(json!({ "version": Value::Null })),
    };
    let (tx, rx) = mpsc::channel::<i16>();
    let p = proxy.clone();
    let progress = std::thread::spawn(move || {
        for pct in rx {
            emit(&p, "update", json!({ "percent": pct }));
        }
    });
    let result = um.download_updates(&info, Some(tx)).map_err(|e| e.to_string());
    let _ = progress.join();
    result?;
    let version = info.TargetFullRelease.Version.clone();
    *READY.lock().map_err(|e| e.to_string())? = Some(info);
    Ok(json!({ "version": version }))
}

/// Closes the app, installs the downloaded release and starts it again.
pub fn apply() -> Result<(), String> {
    let info = READY.lock().map_err(|e| e.to_string())?.take().ok_or("no update has been downloaded")?;
    manager()?.apply_updates_and_restart(&info).map_err(|e| e.to_string())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_dev_build_is_not_installed_and_asks_nothing_online() {
        let r = check().unwrap();
        assert_eq!(r["installed"], false);
        assert_eq!(r["current"], env!("CARGO_PKG_VERSION"));
        assert!(r["latest"].is_null());
    }

    #[test]
    fn apply_without_a_download_is_refused() {
        assert!(apply().is_err());
    }
}
