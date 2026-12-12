use crate::local_server::{
    decode_base64_str, encode_base64_bytes, extract_model_id_from_html, offline_lib_entries,
    register_embedded_model, resolve_model_bytes, rewrite_offline_lib_urls,
    set_active_presentation_dir,
};
use crate::models::{
    EditableWidget, ExportResult, InsertHtmlRequest, InsertHtmlResult, PhysicalRect, PortalWidget,
    SlideShowSnapshot, UpdateWidgetRequest,
};
use std::collections::hash_map::DefaultHasher;
use std::hash::{Hash, Hasher};
use std::path::{Path, PathBuf};

fn hash_str(s: &str) -> u64 {
    let mut h = DefaultHasher::new();
    s.hash(&mut h);
    h.finish()
}

/// Extract optional title from `<!--prena:title=xxx-->` or `<title>...</title>`
fn extract_title(html: &str, fallback: &str) -> String {
    if let Some(pos) = html.find("prena:title=") {
        let rest = &html[pos + "prena:title=".len()..];
        if let Some(end) = rest.find("-->") {
            let t = rest[..end].trim();
            if !t.is_empty() {
                return t.to_string();
            }
        }
    }
    let lower = html.to_lowercase();
    if let Some(start) = lower.find("<title>") {
        let after = start + "<title>".len();
        if let Some(end_rel) = lower[after..].find("</title>") {
            let t = html[after..after + end_rel].trim();
            if !t.is_empty() {
                return t.to_string();
            }
        }
    }
    fallback.to_string()
}

/// Normalize PowerPoint/WPS shape text (PPT uses `\r` or `\x0b` for line breaks)
fn normalize_ppt_text(raw: &str) -> String {
    raw.replace('\x0b', "\n")
        .replace("\r\n", "\n")
        .replace('\r', "\n")
        .trim()
        .to_string()
}

/// Check if text represents inline HTML or a local HTML file reference (`html: path` / `file: path`)
pub fn parse_portal_html(raw: &str, base_dir: Option<&str>) -> Option<String> {
    let text = normalize_ppt_text(raw);
    if text.is_empty() {
        return None;
    }

    let lower = text.to_lowercase();
    if lower.starts_with("<!doctype html")
        || lower.starts_with("<html")
        || lower.starts_with("<!--prena")
        || (lower.contains("<html") && lower.contains("</html>"))
    {
        return Some(text);
    }

    // Support file reference: `html: ./demo.html` or `file: D:\demo.html`
    let file_ref = if let Some(rest) = text
        .strip_prefix("html:")
        .or_else(|| text.strip_prefix("HTML:"))
        .or_else(|| text.strip_prefix("file:"))
        .or_else(|| text.strip_prefix("FILE:"))
    {
        Some(rest.trim().trim_matches('"').trim_matches('\''))
    } else if lower.starts_with("[html:") && text.ends_with(']') {
        Some(text[6..text.len() - 1].trim().trim_matches('"'))
    } else {
        None
    };

    if let Some(path_str) = file_ref {
        if path_str.is_empty() {
            return None;
        }
        let candidate = Path::new(path_str);
        let resolved: PathBuf = if candidate.is_absolute() {
            candidate.to_path_buf()
        } else if let Some(dir) = base_dir {
            Path::new(dir).join(candidate)
        } else {
            candidate.to_path_buf()
        };
        if let Ok(content) = std::fs::read_to_string(&resolved) {
            return Some(content);
        }
    }

    None
}

#[cfg(windows)]
mod win_impl {
    use super::*;
    use windows::Win32::Foundation::{HWND, POINT, RECT};
    use windows::Win32::Graphics::Gdi::{ClientToScreen, GetDC, GetDeviceCaps, ReleaseDC, LOGPIXELSX};
    use windows::Win32::System::Com::{
        CLSIDFromProgID, CoCreateInstance, CoInitializeEx, CoUninitialize, IDispatch,
        CLSCTX_LOCAL_SERVER, COINIT_APARTMENTTHREADED, DISPATCH_FLAGS, DISPATCH_METHOD,
        DISPATCH_PROPERTYGET, DISPATCH_PROPERTYPUT, DISPPARAMS,
    };
    use windows::Win32::System::Ole::{GetActiveObject, DISPID_PROPERTYPUT};
    use windows::Win32::System::Variant::{VARIANT, VT_R4};
    use windows::Win32::UI::WindowsAndMessaging::{FindWindowW, GetClientRect, IsWindowVisible};
    use windows_core::{BSTR, GUID, Interface, PCWSTR, PWSTR};

    const LOCALE_USER_DEFAULT: u32 = 0x0400;

    pub struct ComGuard;

    impl ComGuard {
        pub fn init() -> Self {
            unsafe {
                let _ = CoInitializeEx(None, COINIT_APARTMENTTHREADED);
            }
            Self
        }
    }

    impl Drop for ComGuard {
        fn drop(&mut self) {
            unsafe {
                CoUninitialize();
            }
        }
    }

    fn to_wide(s: &str) -> Vec<u16> {
        s.encode_utf16().chain(std::iter::once(0)).collect()
    }

    fn get_dispid(disp: &IDispatch, name: &str) -> Result<i32, String> {
        let mut wide = to_wide(name);
        let mut name_ptr = PWSTR(wide.as_mut_ptr());
        let mut dispid: i32 = 0;
        unsafe {
            disp.GetIDsOfNames(
                &GUID::zeroed(),
                &mut name_ptr as *mut PWSTR as *const PCWSTR,
                1,
                LOCALE_USER_DEFAULT,
                &mut dispid,
            )
            .map_err(|e| format!("GetIDsOfNames({}) failed: {}", name, e))?;
        }
        Ok(dispid)
    }

    fn invoke(
        disp: &IDispatch,
        name: &str,
        flags: DISPATCH_FLAGS,
        args_forward: Vec<VARIANT>,
    ) -> Result<VARIANT, String> {
        let dispid = get_dispid(disp, name)?;
        // COM DISPPARAMS expects arguments in reverse order
        let mut args: Vec<VARIANT> = args_forward.into_iter().rev().collect();
        let mut named_args = [DISPID_PROPERTYPUT];
        let is_put = flags.contains(DISPATCH_PROPERTYPUT);

        let params = DISPPARAMS {
            rgvarg: if args.is_empty() {
                std::ptr::null_mut()
            } else {
                args.as_mut_ptr()
            },
            rgdispidNamedArgs: if is_put {
                named_args.as_mut_ptr()
            } else {
                std::ptr::null_mut()
            },
            cArgs: args.len() as u32,
            cNamedArgs: if is_put { 1 } else { 0 },
        };

        let mut result = VARIANT::default();
        unsafe {
            disp.Invoke(
                dispid,
                &GUID::zeroed(),
                LOCALE_USER_DEFAULT,
                flags,
                &params,
                Some(&mut result),
                None,
                None,
            )
            .map_err(|e| format!("Invoke({}) failed: {}", name, e))?;
        }
        Ok(result)
    }

    fn get_prop(disp: &IDispatch, name: &str) -> Result<VARIANT, String> {
        invoke(disp, name, DISPATCH_PROPERTYGET, vec![])
    }

    fn call_method(disp: &IDispatch, name: &str, args: Vec<VARIANT>) -> Result<VARIANT, String> {
        invoke(disp, name, DISPATCH_METHOD | DISPATCH_PROPERTYGET, args)
    }

    fn put_prop(disp: &IDispatch, name: &str, value: VARIANT) -> Result<(), String> {
        let _ = invoke(disp, name, DISPATCH_PROPERTYPUT, vec![value])?;
        Ok(())
    }

    fn var_to_dispatch(v: &VARIANT) -> Result<IDispatch, String> {
        IDispatch::try_from(v).map_err(|e| format!("VARIANT -> IDispatch failed: {}", e))
    }

    fn var_to_i32(v: &VARIANT) -> Result<i32, String> {
        if let Ok(val) = i32::try_from(v) {
            return Ok(val);
        }
        if let Ok(val) = i64::try_from(v) {
            return Ok(val as i32);
        }
        if let Ok(val) = var_to_f64(v) {
            return Ok(val as i32);
        }
        Err("VARIANT -> i32 failed".to_string())
    }

    fn var_to_isize(v: &VARIANT) -> Result<isize, String> {
        if let Ok(val) = i64::try_from(v) {
            return Ok(val as isize);
        }
        if let Ok(val) = i32::try_from(v) {
            return Ok(val as isize);
        }
        Err("VARIANT -> isize failed".to_string())
    }

    fn var_to_f64(v: &VARIANT) -> Result<f64, String> {
        unsafe {
            if v.Anonymous.Anonymous.vt == VT_R4 {
                return Ok(v.Anonymous.Anonymous.Anonymous.fltVal as f64);
            }
        }
        if let Ok(val) = f64::try_from(v) {
            return Ok(val);
        }
        if let Ok(val) = i32::try_from(v) {
            return Ok(val as f64);
        }
        if let Ok(val) = i64::try_from(v) {
            return Ok(val as f64);
        }
        Err("VARIANT -> f64 failed".to_string())
    }

    fn var_to_string(v: &VARIANT) -> Result<String, String> {
        BSTR::try_from(v)
            .map(|b| b.to_string())
            .map_err(|e| format!("VARIANT -> BSTR failed: {}", e))
    }

    fn var_to_bool(v: &VARIANT) -> bool {
        if let Ok(b) = bool::try_from(v) {
            return b;
        }
        if let Ok(n) = var_to_i32(v) {
            return n != 0;
        }
        false
    }

    fn find_window_by_class(class_name: &str) -> Option<HWND> {
        let wide = to_wide(class_name);
        let hwnd = unsafe { FindWindowW(PCWSTR(wide.as_ptr()), PCWSTR::null()) }.ok()?;
        if !hwnd.0.is_null() && unsafe { IsWindowVisible(hwnd).as_bool() } {
            Some(hwnd)
        } else {
            None
        }
    }

    fn has_running_powerpoint_window() -> bool {
        find_window_by_class("screenClass").is_some()
            || find_window_by_class("PPTFrameClass").is_some()
    }

    /// Connect to running Microsoft PowerPoint or WPS Presentation
    fn connect_host() -> Option<(String, IDispatch)> {
        let candidates = [
            ("PowerPoint.Application", "Microsoft PowerPoint"),
            ("KWPP.Application", "WPS 演示"),
            ("Wpp.Application", "WPS 演示"),
        ];

        // 1. Try Running Object Table (ROT) first
        for (prog_id, label) in candidates {
            let wide = to_wide(prog_id);
            if let Ok(clsid) = unsafe { CLSIDFromProgID(PCWSTR(wide.as_ptr())) } {
                let mut unk = None;
                if unsafe { GetActiveObject(&clsid, None, &mut unk) }.is_ok() {
                    if let Some(unk) = unk {
                        if let Ok(disp) = unk.cast::<IDispatch>() {
                            return Some((label.to_string(), disp));
                        }
                    }
                }
            }
        }

        // 2. Fallback: modern Office PowerPoint sometimes does not register in ROT until focus changes.
        // Because PowerPoint is a single-instance COM server, CoCreateInstance attaches to the running instance
        // when a PowerPoint window is already visible.
        if has_running_powerpoint_window() {
            let wide = to_wide("PowerPoint.Application");
            if let Ok(clsid) = unsafe { CLSIDFromProgID(PCWSTR(wide.as_ptr())) } {
                if let Ok(disp) =
                    unsafe { CoCreateInstance::<_, IDispatch>(&clsid, None, CLSCTX_LOCAL_SERVER) }
                {
                    return Some(("Microsoft PowerPoint".to_string(), disp));
                }
            }
        }

        None
    }

    fn get_system_dpi() -> f64 {
        unsafe {
            let hdc = GetDC(None);
            if hdc.is_invalid() {
                return 96.0;
            }
            let dpi = GetDeviceCaps(Some(hdc), LOGPIXELSX);
            let _ = ReleaseDC(None, hdc);
            if dpi > 0 {
                dpi as f64
            } else {
                96.0
            }
        }
    }

    fn get_hwnd_client_screen_rect(hwnd: HWND) -> Option<PhysicalRect> {
        if hwnd.0.is_null() {
            return None;
        }
        let mut rect = RECT::default();
        let mut top_left = POINT { x: 0, y: 0 };
        unsafe {
            if GetClientRect(hwnd, &mut rect).is_err() {
                return None;
            }
            if !ClientToScreen(hwnd, &mut top_left).as_bool() {
                return None;
            }
        }
        let width = (rect.right - rect.left).max(0) as u32;
        let height = (rect.bottom - rect.top).max(0) as u32;
        if width < 50 || height < 50 {
            return None;
        }
        Some(PhysicalRect {
            x: top_left.x,
            y: top_left.y,
            width,
            height,
        })
    }

    /// Resolve SlideShow window client area in physical pixels:
    /// 1) Direct Win32 "screenClass" window (Microsoft PowerPoint official slideshow window class)
    /// 2) COM SlideShowWindow.HWND (if exposed by WPS/host)
    /// 3) COM SlideShowWindow.Left/Top/Width/Height (points -> physical pixels)
    fn resolve_slideshow_stage_rect(ssw: &IDispatch) -> Option<PhysicalRect> {
        if let Some(hwnd) = find_window_by_class("screenClass") {
            if let Some(r) = get_hwnd_client_screen_rect(hwnd) {
                return Some(r);
            }
        }

        if let Ok(hwnd_val) = get_prop(ssw, "HWND").and_then(|v| var_to_isize(&v)) {
            if hwnd_val != 0 {
                let hwnd = HWND(hwnd_val as *mut std::ffi::c_void);
                if let Some(r) = get_hwnd_client_screen_rect(hwnd) {
                    return Some(r);
                }
            }
        }

        let left_pt = get_prop(ssw, "Left").and_then(|v| var_to_f64(&v)).ok()?;
        let top_pt = get_prop(ssw, "Top").and_then(|v| var_to_f64(&v)).ok()?;
        let width_pt = get_prop(ssw, "Width").and_then(|v| var_to_f64(&v)).ok()?;
        let height_pt = get_prop(ssw, "Height").and_then(|v| var_to_f64(&v)).ok()?;

        if width_pt < 50.0 || height_pt < 50.0 {
            return None;
        }
        let pt_to_px = get_system_dpi() / 72.0;
        Some(PhysicalRect {
            x: (left_pt * pt_to_px).round() as i32,
            y: (top_pt * pt_to_px).round() as i32,
            width: (width_pt * pt_to_px).round().max(100.0) as u32,
            height: (height_pt * pt_to_px).round().max(100.0) as u32,
        })
    }

    fn read_shape_html(shape: &IDispatch, base_dir: Option<&str>) -> Option<String> {
        // 1. Prefer AlternativeText (Alt Text) so the slide looks clean in edit view
        if let Ok(alt_var) = get_prop(shape, "AlternativeText") {
            if let Ok(alt) = var_to_string(&alt_var) {
                if let Some(html) = parse_portal_html(&alt, base_dir) {
                    return Some(html);
                }
            }
        }

        // 2. Fallback to TextFrame.TextRange.Text (direct paste into rectangle)
        let has_tf = get_prop(shape, "HasTextFrame")
            .map(|v| var_to_bool(&v))
            .unwrap_or(false);
        if has_tf {
            if let Ok(tf_var) = get_prop(shape, "TextFrame") {
                if let Ok(tf) = var_to_dispatch(&tf_var) {
                    let has_text = get_prop(&tf, "HasText")
                        .map(|v| var_to_bool(&v))
                        .unwrap_or(false);
                    if has_text {
                        if let Ok(tr_var) = get_prop(&tf, "TextRange") {
                            if let Ok(tr) = var_to_dispatch(&tr_var) {
                                if let Ok(txt_var) = get_prop(&tr, "Text") {
                                    if let Ok(txt) = var_to_string(&txt_var) {
                                        if let Some(html) = parse_portal_html(&txt, base_dir) {
                                            return Some(html);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        None
    }

    pub fn poll_slideshow_once() -> SlideShowSnapshot {
        let Some((host_app, app)) = connect_host() else {
            return SlideShowSnapshot::default();
        };

        let ssw_coll = match get_prop(&app, "SlideShowWindows").and_then(|v| var_to_dispatch(&v)) {
            Ok(c) => c,
            Err(_) => return SlideShowSnapshot::default(),
        };

        let count = get_prop(&ssw_coll, "Count")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(0);
        if count <= 0 {
            return SlideShowSnapshot {
                active: false,
                host_app: Some(host_app),
                ..Default::default()
            };
        }

        let ssw = match call_method(&ssw_coll, "Item", vec![VARIANT::from(1i32)])
            .and_then(|v| var_to_dispatch(&v))
        {
            Ok(w) => w,
            Err(_) => return SlideShowSnapshot::default(),
        };

        let Some(stage_rect) = resolve_slideshow_stage_rect(&ssw) else {
            return SlideShowSnapshot::default();
        };

        let view = match get_prop(&ssw, "View").and_then(|v| var_to_dispatch(&v)) {
            Ok(v) => v,
            Err(_) => return SlideShowSnapshot::default(),
        };

        let slide = match get_prop(&view, "Slide").and_then(|v| var_to_dispatch(&v)) {
            Ok(s) => s,
            Err(_) => return SlideShowSnapshot::default(),
        };

        let slide_index = get_prop(&slide, "SlideIndex")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(1);

        let pres = get_prop(&ssw, "Presentation")
            .and_then(|v| var_to_dispatch(&v))
            .or_else(|_| get_prop(&app, "ActivePresentation").and_then(|v| var_to_dispatch(&v)));

        let mut pres_name = None;
        let mut pres_dir = None;
        let mut slide_w = 960.0_f64; // Default 16:9 widescreen in points
        let mut slide_h = 540.0_f64;

        if let Ok(pres) = pres {
            if let Ok(n) = get_prop(&pres, "Name").and_then(|v| var_to_string(&v)) {
                if !n.is_empty() {
                    pres_name = Some(n);
                }
            }
            if let Ok(p) = get_prop(&pres, "Path").and_then(|v| var_to_string(&v)) {
                if !p.is_empty() {
                    pres_dir = Some(p);
                }
            }
            set_active_presentation_dir(pres_dir.clone());
            sync_embedded_models_from_pres(&pres);
            if let Ok(ps) = get_prop(&pres, "PageSetup").and_then(|v| var_to_dispatch(&v)) {
                if let Ok(w) = get_prop(&ps, "SlideWidth").and_then(|v| var_to_f64(&v)) {
                    if w > 10.0 {
                        slide_w = w;
                    }
                }
                if let Ok(h) = get_prop(&ps, "SlideHeight").and_then(|v| var_to_f64(&v)) {
                    if h > 10.0 {
                        slide_h = h;
                    }
                }
            }
        }

        // Exact letterbox / aspect-ratio coordinate transform (DPI-safe physical pixels)
        let client_w = stage_rect.width as f64;
        let client_h = stage_rect.height as f64;
        let scale = (client_w / slide_w).min(client_h / slide_h);
        let rendered_w = slide_w * scale;
        let rendered_h = slide_h * scale;
        let offset_x = stage_rect.x as f64 + (client_w - rendered_w) / 2.0;
        let offset_y = stage_rect.y as f64 + (client_h - rendered_h) / 2.0;

        let mut widgets = Vec::new();
        if let Ok(shapes) = get_prop(&slide, "Shapes").and_then(|v| var_to_dispatch(&v)) {
            let shape_count = get_prop(&shapes, "Count")
                .and_then(|v| var_to_i32(&v))
                .unwrap_or(0);

            for i in 1..=shape_count {
                let Ok(shape) = call_method(&shapes, "Item", vec![VARIANT::from(i)])
                    .and_then(|v| var_to_dispatch(&v))
                else {
                    continue;
                };

                let Some(html) = read_shape_html(&shape, pres_dir.as_deref()) else {
                    continue;
                };

                let left = get_prop(&shape, "Left")
                    .and_then(|v| var_to_f64(&v))
                    .unwrap_or(0.0);
                let top = get_prop(&shape, "Top")
                    .and_then(|v| var_to_f64(&v))
                    .unwrap_or(0.0);
                let width = get_prop(&shape, "Width")
                    .and_then(|v| var_to_f64(&v))
                    .unwrap_or(300.0);
                let height = get_prop(&shape, "Height")
                    .and_then(|v| var_to_f64(&v))
                    .unwrap_or(200.0);

                if width < 10.0 || height < 10.0 {
                    continue;
                }

                let shape_name = get_prop(&shape, "Name")
                    .and_then(|v| var_to_string(&v))
                    .unwrap_or_else(|_| format!("Shape{}", i));

                let px_x = (offset_x + left * scale).round() as i32;
                let px_y = (offset_y + top * scale).round() as i32;
                let px_w = (width * scale).round().max(60.0) as u32;
                let px_h = (height * scale).round().max(60.0) as u32;

                let title = extract_title(&html, &shape_name);
                let id = format!("s{}_{}", slide_index, i);

                widgets.push(PortalWidget {
                    id,
                    title,
                    slide_index,
                    shape_name,
                    content_hash: hash_str(&html),
                    html,
                    rect: PhysicalRect {
                        x: px_x,
                        y: px_y,
                        width: px_w,
                        height: px_h,
                    },
                    stage_rect: stage_rect.clone(),
                    base_dir: pres_dir.clone(),
                });
            }
        }

        SlideShowSnapshot {
            active: true,
            host_app: Some(host_app),
            presentation_name: pres_name,
            presentation_dir: pres_dir,
            slide_index,
            stage_rect: Some(stage_rect),
            widgets,
        }
    }

    pub fn navigate_slideshow(action: &str) -> Result<(), String> {
        let _guard = ComGuard::init();
        let (_, app) = connect_host().ok_or("未检测到正在运行的 PowerPoint 或 WPS 演示")?;
        let ssw_coll = get_prop(&app, "SlideShowWindows")
            .and_then(|v| var_to_dispatch(&v))?;
        let count = get_prop(&ssw_coll, "Count")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(0);
        if count <= 0 {
            return Err("当前未处于放映状态".to_string());
        }
        let ssw = call_method(&ssw_coll, "Item", vec![VARIANT::from(1i32)])
            .and_then(|v| var_to_dispatch(&v))?;
        let view = get_prop(&ssw, "View").and_then(|v| var_to_dispatch(&v))?;

        match action {
            "next" => {
                let _ = call_method(&view, "Next", vec![])?;
            }
            "prev" => {
                let _ = call_method(&view, "Previous", vec![])?;
            }
            "exit" => {
                let _ = call_method(&view, "Exit", vec![])?;
            }
            other => return Err(format!("不支持的导航动作: {}", other)),
        }
        Ok(())
    }

    fn decode_base64(input: &str) -> Result<Vec<u8>, String> {
        let b64 = match input.find("base64,") {
            Some(idx) => &input[idx + 7..],
            None => input,
        };
        let mut out = Vec::with_capacity(b64.len() * 3 / 4);
        let mut buf: u32 = 0;
        let mut bits: u8 = 0;
        for byte in b64.bytes() {
            let val = match byte {
                b'A'..=b'Z' => byte - b'A',
                b'a'..=b'z' => byte - b'a' + 26,
                b'0'..=b'9' => byte - b'0' + 52,
                b'+' => 62,
                b'/' => 63,
                b'=' | b'\r' | b'\n' | b' ' | b'\t' => continue,
                _ => return Err("封面图片 Base64 格式无效".to_string()),
            };
            buf = (buf << 6) | (val as u32);
            bits += 6;
            if bits >= 8 {
                bits -= 8;
                out.push(((buf >> bits) & 0xFF) as u8);
            }
        }
        Ok(out)
    }

    const MAX_EMBEDDED_GLB_BYTES: usize = 2_621_440; // 2.5 MB single-PPTX embed threshold

    fn extract_xml_attr(xml: &str, attr_name: &str) -> Option<String> {
        let token = format!("{}=\"", attr_name);
        let start = xml.find(&token)? + token.len();
        let end = xml[start..].find('"')?;
        Some(xml[start..start + end].to_string())
    }

    fn extract_xml_inner_text(xml: &str, tag_name: &str) -> Option<String> {
        let open = xml.find(&format!("<{}", tag_name))?;
        let gt = xml[open..].find('>')? + open + 1;
        let close = xml[gt..].find(&format!("</{}>", tag_name))? + gt;
        Some(xml[gt..close].to_string())
    }

    fn sync_embedded_models_from_pres(pres: &IDispatch) {
        let Ok(parts) = get_prop(pres, "CustomXMLParts").and_then(|v| var_to_dispatch(&v)) else {
            return;
        };
        let count = get_prop(&parts, "Count")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(0);
        for i in 1..=count {
            let Ok(part) = call_method(&parts, "Item", vec![VARIANT::from(i)])
                .and_then(|v| var_to_dispatch(&v))
            else {
                continue;
            };
            let Ok(xml) = get_prop(&part, "XML").and_then(|v| var_to_string(&v)) else {
                continue;
            };
            if !xml.contains("PrenaModel") {
                continue;
            }
            if let (Some(id), Some(b64)) = (
                extract_xml_attr(&xml, "id"),
                extract_xml_inner_text(&xml, "PrenaModel"),
            ) {
                if let Ok(bytes) = decode_base64_str(b64.trim()) {
                    register_embedded_model(&id, bytes);
                }
            }
        }
    }

    fn persist_model_asset(pres: &IDispatch, model_id: Option<&str>, html: &str) {
        let id = model_id
            .filter(|s| !s.trim().is_empty())
            .map(|s| s.to_string())
            .or_else(|| extract_model_id_from_html(html));
        let Some(id) = id else {
            return;
        };
        let Some(bytes) = resolve_model_bytes(&id) else {
            return;
        };

        // 1. Save sidecar copy beside .pptx when saved
        if let Ok(pres_dir) = get_prop(pres, "Path").and_then(|v| var_to_string(&v)) {
            if !pres_dir.is_empty() {
                set_active_presentation_dir(Some(pres_dir.clone()));
                let sidecar_dir = Path::new(&pres_dir).join("prena_models");
                let _ = std::fs::create_dir_all(&sidecar_dir);
                let _ = std::fs::write(sidecar_dir.join(&id), &bytes);
            }
        }

        // 2. Embed into Presentation.CustomXMLParts for single-PPTX portability (<= 2.5 MB)
        register_embedded_model(&id, bytes.clone());
        if bytes.len() <= MAX_EMBEDDED_GLB_BYTES {
            if let Ok(parts) = get_prop(pres, "CustomXMLParts").and_then(|v| var_to_dispatch(&v)) {
                let count = get_prop(&parts, "Count")
                    .and_then(|v| var_to_i32(&v))
                    .unwrap_or(0);
                for i in (1..=count).rev() {
                    if let Ok(part) = call_method(&parts, "Item", vec![VARIANT::from(i)])
                        .and_then(|v| var_to_dispatch(&v))
                    {
                        if let Ok(xml) = get_prop(&part, "XML").and_then(|v| var_to_string(&v)) {
                            if xml.contains("PrenaModel")
                                && extract_xml_attr(&xml, "id").as_deref() == Some(id.as_str())
                            {
                                let _ = call_method(&part, "Delete", vec![]);
                            }
                        }
                    }
                }
                let b64 = encode_base64_bytes(&bytes);
                let model_xml = format!(
                    "<PrenaModel xmlns=\"urn:prena:model\" id=\"{}\">{}</PrenaModel>",
                    id, b64
                );
                let _ = call_method(
                    &parts,
                    "Add",
                    vec![VARIANT::from(BSTR::from(model_xml.as_str()))],
                );
            }
        }
    }

    pub fn insert_html_to_active_slide(req: &InsertHtmlRequest) -> Result<InsertHtmlResult, String> {
        let _guard = ComGuard::init();
        let (host_app, app) = connect_host()
            .ok_or("请先打开 Microsoft PowerPoint 或 WPS 演示，并定位到要插入的幻灯片")?;

        let active_win = get_prop(&app, "ActiveWindow")
            .and_then(|v| var_to_dispatch(&v))
            .map_err(|_| "未找到活动演示文稿窗口，请先打开一份 PPT 文件")?;
        let view = get_prop(&active_win, "View")
            .and_then(|v| var_to_dispatch(&v))
            .map_err(|_| "无法获取当前编辑视图")?;
        let slide = get_prop(&view, "Slide")
            .and_then(|v| var_to_dispatch(&v))
            .map_err(|_| "请先在左侧选中一页幻灯片")?;
        let slide_index = get_prop(&slide, "SlideIndex")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(1);

        let pres = get_prop(&app, "ActivePresentation").and_then(|v| var_to_dispatch(&v))?;
        persist_model_asset(&pres, req.model_id.as_deref(), &req.html);
        let mut slide_w = 960.0_f32;
        let mut slide_h = 540.0_f32;
        if let Ok(ps) = get_prop(&pres, "PageSetup").and_then(|v| var_to_dispatch(&v)) {
            if let Ok(w) = get_prop(&ps, "SlideWidth").and_then(|v| var_to_f64(&v)) {
                slide_w = w as f32;
            }
            if let Ok(h) = get_prop(&ps, "SlideHeight").and_then(|v| var_to_f64(&v)) {
                slide_h = h as f32;
            }
        }

        // Place a clean 58% x 72% rectangle on the right-center area
        let rect_w = slide_w * 0.56;
        let rect_h = slide_h * 0.72;
        let rect_left = slide_w * 0.39;
        let rect_top = slide_h * 0.16;

        let tagged_html = if req.html.contains("prena:title=") {
            req.html.clone()
        } else {
            format!("<!--prena:title={}-->\n{}", req.title, req.html)
        };

        let shapes = get_prop(&slide, "Shapes").and_then(|v| var_to_dispatch(&v))?;

        // Picture cover mode (preferred when a cover screenshot / custom image is provided)
        if let Some(ref b64) = req.cover_image_base64 {
            if !b64.trim().is_empty() {
                let bytes = decode_base64(b64)?;
                let ext = if b64.starts_with("data:image/jpeg") || b64.starts_with("data:image/jpg") {
                    "jpg"
                } else {
                    "png"
                };
                let temp_path = std::env::temp_dir().join(format!(
                    "prena_cover_{}.{}",
                    std::time::SystemTime::now()
                        .duration_since(std::time::UNIX_EPOCH)
                        .unwrap_or_default()
                        .as_millis(),
                    ext
                ));
                std::fs::write(&temp_path, &bytes)
                    .map_err(|e| format!("写入临时封面图失败: {}", e))?;

                let path_str = temp_path.to_string_lossy().to_string();
                // AddPicture(FileName, LinkToFile=msoFalse(0), SaveWithDocument=msoTrue(-1), Left, Top, Width, Height)
                let pic_res = call_method(
                    &shapes,
                    "AddPicture",
                    vec![
                        VARIANT::from(BSTR::from(path_str.as_str())),
                        VARIANT::from(0i32),
                        VARIANT::from(-1i32),
                        VARIANT::from(rect_left),
                        VARIANT::from(rect_top),
                        VARIANT::from(rect_w),
                        VARIANT::from(rect_h),
                    ],
                )
                .and_then(|v| var_to_dispatch(&v));

                let _ = std::fs::remove_file(&temp_path);
                let shape = pic_res?;

                put_prop(
                    &shape,
                    "AlternativeText",
                    VARIANT::from(BSTR::from(tagged_html.as_str())),
                )?;

                let shape_name = get_prop(&shape, "Name")
                    .and_then(|v| var_to_string(&v))
                    .unwrap_or_else(|_| "轻呈封面图".to_string());

                return Ok(InsertHtmlResult {
                    host_app,
                    slide_index,
                    shape_name,
                });
            }
        }

        // Fallback: rectangle placeholder shape (msoShapeRectangle = 1)
        let shape = call_method(
            &shapes,
            "AddShape",
            vec![
                VARIANT::from(1i32),
                VARIANT::from(rect_left),
                VARIANT::from(rect_top),
                VARIANT::from(rect_w),
                VARIANT::from(rect_h),
            ],
        )
        .and_then(|v| var_to_dispatch(&v))?;

        let shape_name = get_prop(&shape, "Name")
            .and_then(|v| var_to_string(&v))
            .unwrap_or_else(|_| "轻呈互动框".to_string());

        // Style placeholder box fill & border nicely
        if let Ok(fill) = get_prop(&shape, "Fill").and_then(|v| var_to_dispatch(&v)) {
            if let Ok(fc) = get_prop(&fill, "ForeColor").and_then(|v| var_to_dispatch(&v)) {
                // Dark slate blue BGR: #1e293b -> R=30, G=41, B=59 => 0x3b291e
                let _ = put_prop(&fc, "RGB", VARIANT::from(0x003B291Ei32));
            }
        }
        if let Ok(line) = get_prop(&shape, "Line").and_then(|v| var_to_dispatch(&v)) {
            if let Ok(fc) = get_prop(&line, "ForeColor").and_then(|v| var_to_dispatch(&v)) {
                // Indigo accent BGR: #38bdf8 -> R=56, G=189, B=248 => 0xf8bd38
                let _ = put_prop(&fc, "RGB", VARIANT::from(0x00F8BD38i32));
            }
            let _ = put_prop(&line, "Weight", VARIANT::from(2.0f32));
        }

        if req.storage_mode == "text_frame" {
            if let Ok(tf) = get_prop(&shape, "TextFrame").and_then(|v| var_to_dispatch(&v)) {
                if let Ok(tr) = get_prop(&tf, "TextRange").and_then(|v| var_to_dispatch(&v)) {
                    put_prop(&tr, "Text", VARIANT::from(BSTR::from(tagged_html.as_str())))?;
                    if let Ok(font) = get_prop(&tr, "Font").and_then(|v| var_to_dispatch(&v)) {
                        let _ = put_prop(&font, "Size", VARIANT::from(7.0f32));
                    }
                }
            }
        } else {
            // Store HTML in AlternativeText and show a clean readable placeholder label in the box
            put_prop(
                &shape,
                "AlternativeText",
                VARIANT::from(BSTR::from(tagged_html.as_str())),
            )?;
            if let Ok(tf) = get_prop(&shape, "TextFrame").and_then(|v| var_to_dispatch(&v)) {
                if let Ok(tr) = get_prop(&tf, "TextRange").and_then(|v| var_to_dispatch(&v)) {
                    let placeholder = format!(
                        "轻呈 交互课件\r\n「{}」\r\n\r\n按 F5 放映时自动激活交互画面",
                        req.title
                    );
                    let _ = put_prop(&tr, "Text", VARIANT::from(BSTR::from(placeholder.as_str())));
                    if let Ok(font) = get_prop(&tr, "Font").and_then(|v| var_to_dispatch(&v)) {
                        let _ = put_prop(&font, "Size", VARIANT::from(16.0f32));
                        if let Ok(color) = get_prop(&font, "Color").and_then(|v| var_to_dispatch(&v)) {
                            let _ = put_prop(&color, "RGB", VARIANT::from(0x00F8FAFCi32));
                        }
                    }
                }
            }
        }

        Ok(InsertHtmlResult {
            host_app,
            slide_index,
            shape_name,
        })
    }

    pub fn get_selected_widget() -> Result<Option<EditableWidget>, String> {
        let _guard = ComGuard::init();
        let (_, app) = connect_host()
            .ok_or("请先打开 Microsoft PowerPoint 或 WPS 演示中的课件文件")?;
        let pres = get_prop(&app, "ActivePresentation")
            .and_then(|v| var_to_dispatch(&v))
            .map_err(|_| "未找到已打开的演示文稿")?;
        let pres_dir = get_prop(&pres, "Path")
            .and_then(|v| var_to_string(&v))
            .ok()
            .filter(|s| !s.is_empty());
        set_active_presentation_dir(pres_dir.clone());
        sync_embedded_models_from_pres(&pres);

        let active_win = get_prop(&app, "ActiveWindow")
            .and_then(|v| var_to_dispatch(&v))
            .map_err(|_| "未找到活动演示文稿窗口")?;
        let sel = get_prop(&active_win, "Selection")
            .and_then(|v| var_to_dispatch(&v))
            .map_err(|_| "无法读取当前选中内容")?;
        let sel_type = get_prop(&sel, "Type")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(0);
        // ppSelectionShapes = 2
        if sel_type != 2 {
            return Ok(None);
        }

        let shape_range = match get_prop(&sel, "ShapeRange").and_then(|v| var_to_dispatch(&v)) {
            Ok(sr) => sr,
            Err(_) => return Ok(None),
        };
        let count = get_prop(&shape_range, "Count")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(0);
        if count < 1 {
            return Ok(None);
        }

        let shape = call_method(&shape_range, "Item", vec![VARIANT::from(1i32)])
            .and_then(|v| var_to_dispatch(&v))?;
        let Some(html) = read_shape_html(&shape, pres_dir.as_deref()) else {
            return Ok(None);
        };

        let slide_index = get_prop(&active_win, "View")
            .and_then(|v| var_to_dispatch(&v))
            .and_then(|view| get_prop(&view, "Slide"))
            .and_then(|v| var_to_dispatch(&v))
            .and_then(|s| get_prop(&s, "SlideIndex"))
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(1);

        let shape_id = get_prop(&shape, "Id")
            .and_then(|v| var_to_i32(&v))
            .map(|id| id.to_string())
            .unwrap_or_default();
        let shape_name = get_prop(&shape, "Name")
            .and_then(|v| var_to_string(&v))
            .unwrap_or_else(|_| "轻呈封面图".to_string());
        let title = extract_title(&html, &shape_name);

        Ok(Some(EditableWidget {
            shape_id,
            shape_name,
            slide_index,
            title,
            html,
        }))
    }

    pub fn update_selected_widget(req: &UpdateWidgetRequest) -> Result<InsertHtmlResult, String> {
        let _guard = ComGuard::init();
        let (host_app, app) = connect_host()
            .ok_or("请先打开 Microsoft PowerPoint 或 WPS 演示")?;
        let pres = get_prop(&app, "ActivePresentation")
            .and_then(|v| var_to_dispatch(&v))
            .map_err(|_| "未找到已打开的演示文稿")?;
        persist_model_asset(&pres, req.model_id.as_deref(), &req.html);
        let active_win = get_prop(&app, "ActiveWindow")
            .and_then(|v| var_to_dispatch(&v))
            .map_err(|_| "未找到活动演示文稿窗口")?;

        let slide = if req.target_slide_index > 0 {
            get_prop(&pres, "Slides")
                .and_then(|v| var_to_dispatch(&v))
                .and_then(|slides| {
                    call_method(&slides, "Item", vec![VARIANT::from(req.target_slide_index)])
                })
                .and_then(|v| var_to_dispatch(&v))
                .ok()
        } else {
            None
        }
        .or_else(|| {
            get_prop(&active_win, "View")
                .and_then(|v| var_to_dispatch(&v))
                .and_then(|view| get_prop(&view, "Slide"))
                .and_then(|v| var_to_dispatch(&v))
                .ok()
        })
        .ok_or("未能定位目标幻灯片，请先选中对应页面")?;

        let slide_index = get_prop(&slide, "SlideIndex")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(req.target_slide_index.max(1));
        let shapes = get_prop(&slide, "Shapes").and_then(|v| var_to_dispatch(&v))?;
        let count = get_prop(&shapes, "Count")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(0);

        let mut target_shape = None;
        for i in 1..=count {
            let Ok(s) = call_method(&shapes, "Item", vec![VARIANT::from(i)])
                .and_then(|v| var_to_dispatch(&v))
            else {
                continue;
            };
            let sid = get_prop(&s, "Id")
                .and_then(|v| var_to_i32(&v))
                .map(|id| id.to_string())
                .unwrap_or_default();
            let sname = get_prop(&s, "Name")
                .and_then(|v| var_to_string(&v))
                .unwrap_or_default();
            if !req.target_shape_id.is_empty() && sid == req.target_shape_id {
                target_shape = Some(s);
                break;
            }
            if !req.target_shape_name.is_empty() && sname == req.target_shape_name {
                target_shape = Some(s);
            }
        }

        if target_shape.is_none() {
            if let Ok(sel) = get_prop(&active_win, "Selection").and_then(|v| var_to_dispatch(&v)) {
                if get_prop(&sel, "Type").and_then(|v| var_to_i32(&v)).unwrap_or(0) == 2 {
                    if let Ok(sr) = get_prop(&sel, "ShapeRange").and_then(|v| var_to_dispatch(&v)) {
                        if let Ok(s) = call_method(&sr, "Item", vec![VARIANT::from(1i32)])
                            .and_then(|v| var_to_dispatch(&v))
                        {
                            target_shape = Some(s);
                        }
                    }
                }
            }
        }

        let old_shape =
            target_shape.ok_or("未在目标幻灯片中找到要更新的轻呈图形（可能已被删除）")?;
        let old_name = get_prop(&old_shape, "Name")
            .and_then(|v| var_to_string(&v))
            .unwrap_or_else(|_| "轻呈封面图".to_string());

        let tagged_html = if req.html.contains("prena:title=") {
            req.html.clone()
        } else {
            format!("<!--prena:title={}-->\n{}", req.title, req.html)
        };

        let has_new_cover = !req.keep_existing_cover
            && req
                .cover_image_base64
                .as_ref()
                .map(|s| !s.trim().is_empty())
                .unwrap_or(false);

        if !has_new_cover {
            put_prop(
                &old_shape,
                "AlternativeText",
                VARIANT::from(BSTR::from(tagged_html.as_str())),
            )?;
            return Ok(InsertHtmlResult {
                host_app,
                slide_index,
                shape_name: old_name,
            });
        }

        let left = get_prop(&old_shape, "Left")
            .and_then(|v| var_to_f64(&v))
            .unwrap_or(100.0) as f32;
        let top = get_prop(&old_shape, "Top")
            .and_then(|v| var_to_f64(&v))
            .unwrap_or(80.0) as f32;
        let width = get_prop(&old_shape, "Width")
            .and_then(|v| var_to_f64(&v))
            .unwrap_or(500.0) as f32;
        let height = get_prop(&old_shape, "Height")
            .and_then(|v| var_to_f64(&v))
            .unwrap_or(360.0) as f32;
        let old_z = get_prop(&old_shape, "ZOrderPosition")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(0);

        let b64 = req.cover_image_base64.as_deref().unwrap_or("");
        let bytes = decode_base64(b64)?;
        let ext = if b64.starts_with("data:image/jpeg") || b64.starts_with("data:image/jpg") {
            "jpg"
        } else {
            "png"
        };
        let temp_path = std::env::temp_dir().join(format!(
            "prena_cover_upd_{}.{}",
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap_or_default()
                .as_millis(),
            ext
        ));
        std::fs::write(&temp_path, &bytes).map_err(|e| format!("写入临时封面图失败: {}", e))?;

        let path_str = temp_path.to_string_lossy().to_string();
        let pic_res = call_method(
            &shapes,
            "AddPicture",
            vec![
                VARIANT::from(BSTR::from(path_str.as_str())),
                VARIANT::from(0i32),
                VARIANT::from(-1i32),
                VARIANT::from(left),
                VARIANT::from(top),
                VARIANT::from(width),
                VARIANT::from(height),
            ],
        )
        .and_then(|v| var_to_dispatch(&v));
        let _ = std::fs::remove_file(&temp_path);
        let new_shape = pic_res?;

        put_prop(
            &new_shape,
            "AlternativeText",
            VARIANT::from(BSTR::from(tagged_html.as_str())),
        )?;

        if old_z > 0 {
            for _ in 0..200 {
                let cur_z = get_prop(&new_shape, "ZOrderPosition")
                    .and_then(|v| var_to_i32(&v))
                    .unwrap_or(0);
                if cur_z <= old_z {
                    break;
                }
                let _ = call_method(&new_shape, "ZOrder", vec![VARIANT::from(3i32)]);
            }
        }

        let _ = call_method(&old_shape, "Delete", vec![]);
        let new_name = get_prop(&new_shape, "Name")
            .and_then(|v| var_to_string(&v))
            .unwrap_or(old_name);

        Ok(InsertHtmlResult {
            host_app,
            slide_index,
            shape_name: new_name,
        })
    }

    pub fn export_all_html_widgets() -> Result<ExportResult, String> {
        let _guard = ComGuard::init();
        let (_, app) = connect_host()
            .ok_or("请先打开 Microsoft PowerPoint 或 WPS 演示中的课件文件")?;
        let pres = get_prop(&app, "ActivePresentation")
            .and_then(|v| var_to_dispatch(&v))
            .map_err(|_| "未找到已打开的演示文稿")?;

        let pres_name = get_prop(&pres, "Name")
            .and_then(|v| var_to_string(&v))
            .unwrap_or_else(|_| "轻呈课件".to_string());
        let pres_dir = get_prop(&pres, "Path")
            .and_then(|v| var_to_string(&v))
            .ok()
            .filter(|s| !s.is_empty());

        let base_out = pres_dir
            .as_deref()
            .map(PathBuf::from)
            .or_else(|| std::env::var("USERPROFILE").ok().map(|p| PathBuf::from(p).join("Desktop")))
            .unwrap_or_else(|| PathBuf::from("."));

        let clean_stem = pres_name
            .trim_end_matches(".pptx")
            .trim_end_matches(".ppt")
            .trim_end_matches(".dps");
        let out_dir = base_out.join(format!("{}_应急网页版", clean_stem));
        std::fs::create_dir_all(&out_dir).map_err(|e| format!("创建导出目录失败: {}", e))?;

        // Write all K12 offline libraries alongside exported pages
        let libs_dir = out_dir.join("libs");
        std::fs::create_dir_all(&libs_dir).map_err(|e| format!("创建 libs 目录失败: {}", e))?;
        for (name, _, content) in offline_lib_entries() {
            std::fs::write(libs_dir.join(name), content)
                .map_err(|e| format!("写入 {} 失败: {}", name, e))?;
        }

        let slides = get_prop(&pres, "Slides").and_then(|v| var_to_dispatch(&v))?;
        let slide_count = get_prop(&slides, "Count")
            .and_then(|v| var_to_i32(&v))
            .unwrap_or(0);

        let mut exported_items: Vec<(i32, String, String)> = Vec::new();

        for s_idx in 1..=slide_count {
            let Ok(slide) = call_method(&slides, "Item", vec![VARIANT::from(s_idx)])
                .and_then(|v| var_to_dispatch(&v))
            else {
                continue;
            };
            let Ok(shapes) = get_prop(&slide, "Shapes").and_then(|v| var_to_dispatch(&v)) else {
                continue;
            };
            let shape_count = get_prop(&shapes, "Count")
                .and_then(|v| var_to_i32(&v))
                .unwrap_or(0);

            let mut local_n = 0;
            for i in 1..=shape_count {
                let Ok(shape) = call_method(&shapes, "Item", vec![VARIANT::from(i)])
                    .and_then(|v| var_to_dispatch(&v))
                else {
                    continue;
                };
                let Some(raw_html) = read_shape_html(&shape, pres_dir.as_deref()) else {
                    continue;
                };
                local_n += 1;
                let shape_name = get_prop(&shape, "Name")
                    .and_then(|v| var_to_string(&v))
                    .unwrap_or_else(|_| format!("第{}页互动{}", s_idx, local_n));
                let title = extract_title(&raw_html, &shape_name);

                let mut final_html = rewrite_offline_lib_urls(&raw_html, true, "./libs/");
                if let Some(model_id) = extract_model_id_from_html(&raw_html) {
                    if let Some(model_bytes) = resolve_model_bytes(&model_id) {
                        if model_bytes.len() <= 4_194_304
                            && final_html.contains("MODEL_INLINE_B64 = \"\"")
                        {
                            let b64 = encode_base64_bytes(&model_bytes);
                            final_html = final_html.replace(
                                "MODEL_INLINE_B64 = \"\"",
                                &format!("MODEL_INLINE_B64 = \"{}\"", b64),
                            );
                        } else {
                            let models_dir = out_dir.join("models");
                            let _ = std::fs::create_dir_all(&models_dir);
                            let _ = std::fs::write(models_dir.join(&model_id), &model_bytes);
                            final_html = final_html.replace(
                                &format!("/models/{}", model_id),
                                &format!("./models/{}", model_id),
                            );
                        }
                    }
                }

                let filename = format!("slide_{:02}_{}.html", s_idx, local_n);
                std::fs::write(out_dir.join(&filename), final_html)
                    .map_err(|e| format!("写入 {} 失败: {}", filename, e))?;
                exported_items.push((s_idx, title, filename));
            }
        }

        // Generate an offline index launcher HTML
        let mut cards = String::new();
        for (s_idx, title, filename) in &exported_items {
            cards.push_str(&format!(
                r#"<a class="card" href="./{file}" target="_blank">
                  <div class="badge">第 {idx} 页</div>
                  <div class="title">{title}</div>
                  <div class="sub">{file}</div>
                </a>"#,
                file = filename,
                idx = s_idx,
                title = title
            ));
        }

        if exported_items.is_empty() {
            cards.push_str(r#"<div class="empty">当前 PPT 中未检测到包含 HTML 代码的矩形框。</div>"#);
        }

        let index_html = format!(
            r#"<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8" />
<meta name="viewport" content="width=device-width,initial-scale=1.0" />
<title>{name} - 轻呈（Prena）离线应急网页版</title>
<style>
  body {{ margin:0; font-family: "Microsoft YaHei", system-ui, sans-serif; background:#0f172a; color:#f8fafc; padding:40px; }}
  h1 {{ margin:0 0 8px; font-size:26px; }}
  p {{ color:#94a3b8; margin:0 0 28px; }}
  .grid {{ display:grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap:16px; }}
  .card {{ display:block; text-decoration:none; background:#1e293b; border:1px solid #334155; border-radius:12px; padding:20px; color:#f8fafc; transition:.2s; }}
  .card:hover {{ border-color:#38bdf8; transform:translateY(-2px); }}
  .badge {{ display:inline-block; font-size:12px; background:#0284c7; padding:3px 10px; border-radius:99px; margin-bottom:10px; }}
  .title {{ font-size:18px; font-weight:600; margin-bottom:6px; }}
  .sub {{ font-size:12px; color:#64748b; }}
  .empty {{ color:#94a3b8; padding:24px; background:#1e293b; border-radius:12px; }}
</style>
</head>
<body>
  <h1>{name}</h1>
  <p>轻呈（Prena）离线应急导出包（共 {count} 个交互课件，无需安装任何软件，断网可直接点击打开）</p>
  <div class="grid">{cards}</div>
</body>
</html>"#,
            name = pres_name,
            count = exported_items.len(),
            cards = cards
        );

        let index_path = out_dir.join("index.html");
        std::fs::write(&index_path, index_html)
            .map_err(|e| format!("写入 index.html 失败: {}", e))?;

        Ok(ExportResult {
            output_dir: out_dir.to_string_lossy().to_string(),
            index_path: index_path.to_string_lossy().to_string(),
            count: exported_items.len(),
            presentation_name: pres_name,
        })
    }
}

#[cfg(not(windows))]
mod win_impl {
    use super::*;
    pub struct ComGuard;
    impl ComGuard {
        pub fn init() -> Self {
            Self
        }
    }
    pub fn poll_slideshow_once() -> SlideShowSnapshot {
        SlideShowSnapshot::default()
    }
    pub fn navigate_slideshow(_action: &str) -> Result<(), String> {
        Err("当前操作系统暂未实现原生 PPT 导航".to_string())
    }
    pub fn insert_html_to_active_slide(_req: &InsertHtmlRequest) -> Result<InsertHtmlResult, String> {
        Err("当前操作系统暂未实现一键插入".to_string())
    }
    pub fn get_selected_widget() -> Result<Option<EditableWidget>, String> {
        Err("当前操作系统暂未实现读取选中图形".to_string())
    }
    pub fn update_selected_widget(_req: &UpdateWidgetRequest) -> Result<InsertHtmlResult, String> {
        Err("当前操作系统暂未实现原地更新".to_string())
    }
    pub fn export_all_html_widgets() -> Result<ExportResult, String> {
        Err("当前操作系统暂未实现批量导出".to_string())
    }
}

pub use win_impl::{
    export_all_html_widgets, get_selected_widget, insert_html_to_active_slide, navigate_slideshow,
    poll_slideshow_once, update_selected_widget, ComGuard,
};
