#[cfg(windows)]
pub fn is_auto_start_enabled() -> bool {
    use winreg::enums::HKEY_CURRENT_USER;
    use winreg::RegKey;
    let hkcu = RegKey::predef(HKEY_CURRENT_USER);
    if let Ok(run_key) = hkcu.open_subkey(r"Software\Microsoft\Windows\CurrentVersion\Run") {
        let val: Result<String, _> = run_key.get_value("PrenaClient");
        return val.is_ok();
    }
    false
}

#[cfg(windows)]
pub fn set_auto_start(enabled: bool) -> Result<(), String> {
    use winreg::enums::HKEY_CURRENT_USER;
    use winreg::RegKey;
    let hkcu = RegKey::predef(HKEY_CURRENT_USER);
    let (run_key, _) = hkcu
        .create_subkey(r"Software\Microsoft\Windows\CurrentVersion\Run")
        .map_err(|e| format!("打开启动项注册表失败: {}", e))?;

    if enabled {
        let exe_path = std::env::current_exe()
            .map_err(|e| format!("获取程序路径失败: {}", e))?;
        let cmd = format!("\"{}\"", exe_path.to_string_lossy());
        run_key
            .set_value("PrenaClient", &cmd)
            .map_err(|e| format!("写入开机自启失败: {}", e))?;
    } else {
        let _ = run_key.delete_value("PrenaClient");
    }
    Ok(())
}

#[cfg(not(windows))]
pub fn is_auto_start_enabled() -> bool {
    false
}

#[cfg(not(windows))]
pub fn set_auto_start(_enabled: bool) -> Result<(), String> {
    Ok(())
}
