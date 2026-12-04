//! PureFX desktop app: one window around the PureFX engine.
//!
//! The window shows the app's own interface (HTML, CSS and JavaScript compiled into the program) in WebView2. The
//! interface asks this shell for what a web page cannot do: folder and file pickers, reading and writing files in the
//! folders the user picked, and running the engine (a separate process per job) with its output streamed back line by
//! line. The engine does the heavy work (optimising packs, shirts and torsos, glove layers, item pictures).

#![windows_subsystem = "windows"]

mod fsops;
mod jobs;
mod migrate;
mod report;
mod syscheck;
mod system;
mod updates;

use std::borrow::Cow;
use std::path::PathBuf;

use serde_json::{json, Value};
use tao::dpi::LogicalSize;
use tao::event::{Event, WindowEvent};
use tao::event_loop::{ControlFlow, EventLoopBuilder, EventLoopProxy};
use tao::platform::windows::WindowBuilderExtWindows;
use tao::window::{Icon, ResizeDirection, Window, WindowBuilder};
use wry::http::{header::CONTENT_TYPE, Request, Response};
use wry::{DragDropEvent, WebViewBuilder};

/// Messages into the main thread: a request from the interface, or a line of script to run in it.
pub enum UserEvent {
    Ipc(String),
    Js(String),
}

static INDEX_HTML: &[u8] = include_bytes!("../ui/index.html");
static APP_CSS: &[u8] = include_bytes!("../ui/app.css");
static APP_JS: &[u8] = include_bytes!("../ui/app.js");
static LIBRARY_JS: &[u8] = include_bytes!("../ui/library.js");
static COMPARE_JS: &[u8] = include_bytes!("../ui/compare.js");
static VIEWER_JS: &[u8] = include_bytes!("../ui/viewer.js");
static SHAPE_JS: &[u8] = include_bytes!("../ui/shape.js");
static SHAPETOOL_JS: &[u8] = include_bytes!("../ui/shapetool.js");
static PF_ICONS_JS: &[u8] = include_bytes!("../../resource/purefx_wardrobe/html/pf-icons.js");
// three.js 0.187.0 (MIT, ui/vendor/three/LICENSE), for the live 3D view
static THREE_MODULE: &[u8] = include_bytes!("../ui/vendor/three/build/three.module.js");
static THREE_CORE: &[u8] = include_bytes!("../ui/vendor/three/build/three.core.js");
static THREE_ORBIT: &[u8] = include_bytes!("../ui/vendor/three/addons/controls/OrbitControls.js");
static THREE_GLTF: &[u8] = include_bytes!("../ui/vendor/three/addons/loaders/GLTFLoader.js");
static THREE_BUFGEO: &[u8] = include_bytes!("../ui/vendor/three/addons/utils/BufferGeometryUtils.js");
static THREE_SKEL: &[u8] = include_bytes!("../ui/vendor/three/addons/utils/SkeletonUtils.js");
static FONT_MEDIUM: &[u8] = include_bytes!("../ui/fonts/Poppins-Medium.ttf");
static FONT_BOLD: &[u8] = include_bytes!("../ui/fonts/Poppins-Bold.ttf");

macro_rules! picks {
    ($($n:literal),*) => { &[$(($n, include_bytes!(concat!("../ui/picks/", $n, ".webp")) as &[u8])),*] };
}
// one picture per in-game menu choice, shown in Export
static PICKS: &[(&str, &[u8])] = picks!(
    "inventory_belt", "inventory_rail", "inventory_stack", "inventory_wings", "inventory_mat", "inventory_screen",
    "clothing_mirror", "clothing_tags",
    "store_catalogue", "store_look", "store_boutique", "store_body", "store_mirror", "store_boards", "store_prices",
    "admin_window", "admin_sides"
);

fn appdata() -> PathBuf {
    std::env::var_os("APPDATA").map(PathBuf::from).unwrap_or_else(|| PathBuf::from("."))
}

/// The app's data folder (settings): %APPDATA%\PureFX.
pub fn data_dir() -> PathBuf {
    let d = appdata().join("PureFX");
    let _ = std::fs::create_dir_all(&d);
    d
}

/// Where the program itself lies (the engine and its data are looked for next to it).
pub fn exe_dir() -> PathBuf {
    std::env::current_exe().ok().and_then(|p| p.parent().map(|p| p.to_path_buf())).unwrap_or_else(|| PathBuf::from("."))
}

/// A string as a JavaScript literal.
pub fn js_str(s: &str) -> String {
    serde_json::to_string(s).unwrap_or_else(|_| "\"\"".into())
}

/// Sends a reply for request `id` back into the interface.
pub fn reply(proxy: &EventLoopProxy<UserEvent>, id: &Value, ok: bool, data: Value) {
    let msg = json!({ "id": id, "ok": ok, "data": data });
    let _ = proxy.send_event(UserEvent::Js(format!("window.armfit && window.armfit.onReply({})", msg)));
}

/// Sends an event (job output, job end) into the interface.
pub fn emit(proxy: &EventLoopProxy<UserEvent>, kind: &str, data: Value) {
    let msg = json!({ "kind": kind, "data": data });
    let _ = proxy.send_event(UserEvent::Js(format!("window.armfit && window.armfit.onEvent({})", msg)));
}

fn asset(path: &str) -> Option<(&'static [u8], &'static str)> {
    if let Some(n) = path.strip_prefix("/picks/").and_then(|n| n.strip_suffix(".webp")) {
        return PICKS.iter().find(|p| p.0 == n).map(|p| (p.1, "image/webp"));
    }
    match path {
        "/" | "/index.html" => Some((INDEX_HTML, "text/html; charset=utf-8")),
        "/app.css" => Some((APP_CSS, "text/css; charset=utf-8")),
        "/app.js" => Some((APP_JS, "text/javascript; charset=utf-8")),
        "/library.js" => Some((LIBRARY_JS, "text/javascript; charset=utf-8")),
        "/compare.js" => Some((COMPARE_JS, "text/javascript; charset=utf-8")),
        "/viewer.js" => Some((VIEWER_JS, "text/javascript; charset=utf-8")),
        "/shape.js" => Some((SHAPE_JS, "text/javascript; charset=utf-8")),
        "/shapetool.js" => Some((SHAPETOOL_JS, "text/javascript; charset=utf-8")),
        "/pf-icons.js" => Some((PF_ICONS_JS, "text/javascript; charset=utf-8")),
        "/vendor/three/build/three.module.js" => Some((THREE_MODULE, "text/javascript; charset=utf-8")),
        "/vendor/three/build/three.core.js" => Some((THREE_CORE, "text/javascript; charset=utf-8")),
        "/vendor/three/addons/controls/OrbitControls.js" => Some((THREE_ORBIT, "text/javascript; charset=utf-8")),
        "/vendor/three/addons/loaders/GLTFLoader.js" => Some((THREE_GLTF, "text/javascript; charset=utf-8")),
        "/vendor/three/addons/utils/BufferGeometryUtils.js" => Some((THREE_BUFGEO, "text/javascript; charset=utf-8")),
        "/vendor/three/addons/utils/SkeletonUtils.js" => Some((THREE_SKEL, "text/javascript; charset=utf-8")),
        "/fonts/Poppins-Medium.ttf" => Some((FONT_MEDIUM, "font/ttf")),
        "/fonts/Poppins-Bold.ttf" => Some((FONT_BOLD, "font/ttf")),
        _ => None,
    }
}

/// Serves the interface's own files, and pictures from disk under /file/<percent-encoded path> (item pictures and
/// flag pictures in the user's output folder).
fn serve(req: Request<Vec<u8>>) -> Response<Cow<'static, [u8]>> {
    let path = req.uri().path().to_string();
    if let Some((bytes, mime)) = asset(&path) {
        return Response::builder().header(CONTENT_TYPE, mime).body(Cow::Borrowed(bytes)).unwrap();
    }
    if let Some(rest) = path.strip_prefix("/file/") {
        let p = percent_encoding::percent_decode_str(rest).decode_utf8_lossy().to_string();
        let mime = match p.rsplit('.').next().map(|e| e.to_ascii_lowercase()).as_deref() {
            Some("webp") => "image/webp",
            Some("png") => "image/png",
            Some("jpg") | Some("jpeg") => "image/jpeg",
            Some("json") => "application/json",
            Some("glb") => "model/gltf-binary",
            _ => "application/octet-stream",
        };
        if let Ok(b) = std::fs::read(&p) {
            return Response::builder().header(CONTENT_TYPE, mime).header("Cache-Control", "no-cache").body(Cow::Owned(b)).unwrap();
        }
    }
    Response::builder().status(404).body(Cow::Borrowed(&b""[..])).unwrap()
}

/// The window and taskbar icon: the PureFX "fx" mark, 64x64 raw RGBA.
fn icon() -> Option<Icon> {
    Icon::from_rgba(include_bytes!("../assets/icon-64.rgba").to_vec(), 64, 64).ok()
}

fn dialog(window: &Window, args: &Value) -> rfd::FileDialog {
    let mut d = rfd::FileDialog::new().set_parent(window);
    if let Some(t) = args.get("title").and_then(|v| v.as_str()) { d = d.set_title(t); }
    if let Some(s) = args.get("start").and_then(|v| v.as_str()).filter(|s| !s.is_empty()) { d = d.set_directory(s); }
    d
}

fn many(args: &Value) -> bool {
    args.get("many").and_then(|v| v.as_bool()).unwrap_or(false)
}

fn main() {
    velopack::VelopackApp::build().run();
    let _ = migrate::migrate_data(&appdata().join("ArmFit"), &data_dir());
    let event_loop = EventLoopBuilder::<UserEvent>::with_user_event().build();
    let proxy = event_loop.create_proxy();
    let window = WindowBuilder::new()
        .with_title("PureFX Clothing System")
        .with_inner_size(LogicalSize::new(1400.0, 880.0))
        .with_min_inner_size(LogicalSize::new(980.0, 640.0))
        .with_window_icon(icon())
        .with_taskbar_icon(icon())
        // the interface draws its own title bar (see the "win" command)
        .with_decorations(false)
        .build(&event_loop)
        .expect("window");

    let ipc_proxy = proxy.clone();
    let drop_proxy = proxy.clone();
    let data = data_dir().join("webview");
    let mut ctx = wry::WebContext::new(Some(data));
    let webview = WebViewBuilder::new_with_web_context(&mut ctx)
        .with_custom_protocol("armfit".into(), |_id, req| serve(req))
        .with_url("http://armfit.localhost/index.html")
        .with_background_color((17, 18, 21, 255))
        .with_devtools(cfg!(debug_assertions))
        .with_ipc_handler(move |req: Request<String>| {
            let _ = ipc_proxy.send_event(UserEvent::Ipc(req.body().clone()));
        })
        // files and folders dropped on the window go to the Library's "Add clothing" (a web page only gets their names)
        .with_drag_drop_handler(move |ev| {
            match ev {
                DragDropEvent::Enter { .. } => emit(&drop_proxy, "drag", json!({ "on": true })),
                DragDropEvent::Leave => emit(&drop_proxy, "drag", json!({ "on": false })),
                DragDropEvent::Drop { paths, .. } => {
                    let list: Vec<String> = paths.iter().map(|p| p.to_string_lossy().to_string()).collect();
                    emit(&drop_proxy, "drop", json!({ "paths": list }));
                }
                _ => {}
            }
            true
        })
        .build(&window)
        .expect("webview");

    let mut runner = jobs::Runner::default();

    event_loop.run(move |event, _, control_flow| {
        *control_flow = ControlFlow::Wait;
        match event {
            Event::WindowEvent { event: WindowEvent::CloseRequested, .. } => {
                runner.cancel();
                *control_flow = ControlFlow::Exit;
            }
            Event::WindowEvent { event: WindowEvent::Resized(_), .. } => {
                let _ = webview.evaluate_script(&format!("window.pfxWin && window.pfxWin({})", window.is_maximized()));
            }
            Event::UserEvent(UserEvent::Js(js)) => {
                let _ = webview.evaluate_script(&js);
            }
            Event::UserEvent(UserEvent::Ipc(body)) => {
                let msg: Value = serde_json::from_str(&body).unwrap_or(Value::Null);
                let id = msg.get("id").cloned().unwrap_or(Value::Null);
                let cmd = msg.get("cmd").and_then(|c| c.as_str()).unwrap_or("").to_string();
                let args = msg.get("args").cloned().unwrap_or(Value::Null);
                match cmd.as_str() {
                    "runEngine" => match runner.start(&args, proxy.clone()) {
                        Ok(()) => reply(&proxy, &id, true, Value::Null),
                        Err(e) => reply(&proxy, &id, false, json!(e)),
                    },
                    "cancelJob" => {
                        runner.cancel();
                        reply(&proxy, &id, true, Value::Null)
                    }
                    "keepAwake" => {
                        system::keep_awake(args.get("on").and_then(|v| v.as_bool()).unwrap_or(false));
                        reply(&proxy, &id, true, Value::Null)
                    }
                    "busyCheck" => reply(&proxy, &id, true, system::busy()),
                    "win" => match args.get("do").and_then(|v| v.as_str()).unwrap_or("") {
                        "min" => window.set_minimized(true),
                        "max" => window.set_maximized(!window.is_maximized()),
                        "drag" => {
                            let _ = window.drag_window();
                        }
                        "close" => {
                            runner.cancel();
                            *control_flow = ControlFlow::Exit;
                        }
                        "resize" => {
                            let dir = match args.get("dir").and_then(|v| v.as_str()).unwrap_or("") {
                                "n" => Some(ResizeDirection::North),
                                "s" => Some(ResizeDirection::South),
                                "e" => Some(ResizeDirection::East),
                                "w" => Some(ResizeDirection::West),
                                "ne" => Some(ResizeDirection::NorthEast),
                                "nw" => Some(ResizeDirection::NorthWest),
                                "se" => Some(ResizeDirection::SouthEast),
                                "sw" => Some(ResizeDirection::SouthWest),
                                _ => None,
                            };
                            if let Some(d) = dir {
                                let _ = window.drag_resize_window(d);
                            }
                        }
                        _ => {}
                    },
                    "sysCheck" => {
                        let exe = args.get("exe").and_then(|v| v.as_str()).unwrap_or("").to_string();
                        let (p, rid) = (proxy.clone(), id.clone());
                        std::thread::spawn(move || match syscheck::run(&exe) {
                            Ok(v) => reply(&p, &rid, true, v),
                            Err(e) => reply(&p, &rid, false, json!(e)),
                        });
                    }
                    "updateCheck" | "updateDownload" => {
                        let (p, rid, which) = (proxy.clone(), id.clone(), cmd.clone());
                        std::thread::spawn(move || {
                            let r = if which == "updateCheck" { updates::check() } else { updates::download(&p) };
                            match r {
                                Ok(v) => reply(&p, &rid, true, v),
                                Err(e) => reply(&p, &rid, false, json!(e)),
                            }
                        });
                    }
                    "updateApply" => {
                        runner.cancel();
                        match updates::apply() {
                            Ok(()) => *control_flow = ControlFlow::Exit,
                            Err(e) => reply(&proxy, &id, false, json!(e)),
                        }
                    }
                    "makeReport" => {
                        let text = report::from_request(&args, env!("CARGO_PKG_VERSION"), &data_dir().join("logs"));
                        reply(&proxy, &id, true, json!({ "text": text }))
                    }
                    "pickFolder" => {
                        let d = dialog(&window, &args);
                        let r = if many(&args) {
                            json!(d.pick_folders().unwrap_or_default().iter().map(|p| p.to_string_lossy().to_string()).collect::<Vec<_>>())
                        } else {
                            json!(d.pick_folder().map(|p| p.to_string_lossy().to_string()))
                        };
                        reply(&proxy, &id, true, r)
                    }
                    "pickFile" => {
                        let mut d = dialog(&window, &args);
                        if let Some(ext) = args.get("ext").and_then(|v| v.as_array()) {
                            let e: Vec<String> = ext.iter().filter_map(|x| x.as_str().map(String::from)).collect();
                            let name = args.get("extName").and_then(|v| v.as_str()).unwrap_or("Files");
                            d = d.add_filter(name, &e);
                        }
                        let r = if many(&args) {
                            json!(d.pick_files().unwrap_or_default().iter().map(|p| p.to_string_lossy().to_string()).collect::<Vec<_>>())
                        } else {
                            json!(d.pick_file().map(|p| p.to_string_lossy().to_string()))
                        };
                        reply(&proxy, &id, true, r)
                    }
                    _ => match fsops::handle(&cmd, &args) {
                        Ok(v) => reply(&proxy, &id, true, v),
                        Err(e) => reply(&proxy, &id, false, json!(e)),
                    },
                }
            }
            _ => {}
        }
    });
}

#[cfg(test)]
mod tests {
    #[test]
    fn every_menu_choice_has_a_picture() {
        let js = include_str!("../ui/app.js");
        let block = js.split("const MENUS = [").nth(1).unwrap().split("\n];").next().unwrap();
        let mut n = 0;
        for line in block.lines().filter(|l| l.trim_start().starts_with("['")) {
            let parts: Vec<&str> = line.split("['").skip(1).collect();
            let menu = parts[0].split('\'').next().unwrap();
            for c in &parts[1..] {
                let name = format!("{}_{}", menu, c.split('\'').next().unwrap());
                let (b, t) = super::asset(&format!("/picks/{name}.webp")).unwrap_or_else(|| panic!("no picture {name}"));
                assert!(t == "image/webp" && &b[..4] == b"RIFF" && &b[8..12] == b"WEBP", "{name}");
                n += 1;
            }
        }
        assert_eq!(n, super::PICKS.len());
        assert!(super::asset("/picks/nothing.webp").is_none());
    }
}
