fn main() {
    println!("cargo:rerun-if-changed=icons/icon.ico");
    println!("cargo:rerun-if-changed=icons/32x32.png");
    println!("cargo:rerun-if-changed=icons/128x128.png");
    println!("cargo:rerun-if-changed=../../shared/offline-libs");
    println!("cargo:rerun-if-changed=../../shared/scripts");
    println!("cargo:rerun-if-changed=../../studio-ui/dist/index.html");
    tauri_build::build()
}
