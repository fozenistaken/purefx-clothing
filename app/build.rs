// Puts the PureFX icon and the product name into PureFX.exe, for Explorer, shortcuts and the taskbar.
fn main() {
    println!("cargo:rerun-if-changed=assets/purefx.ico");
    if std::env::var("CARGO_CFG_TARGET_OS").as_deref() == Ok("windows") {
        let mut res = winresource::WindowsResource::new();
        res.set_icon("assets/purefx.ico")
            .set("ProductName", "PureFX Clothing System")
            .set("FileDescription", "PureFX Clothing System");
        res.compile().expect("Windows resources");
    }
}
