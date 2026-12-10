use std::path::Path;

#[cfg(windows)]
pub fn free_disk_space_bytes(path: &Path) -> u64 {
    use std::os::windows::ffi::OsStrExt;
    use windows::core::PCWSTR;
    use windows::Win32::Storage::FileSystem::GetDiskFreeSpaceExW;

    let candidate = if path.exists() {
        path.to_path_buf()
    } else if let Some(parent) = path.parent() {
        if parent.exists() {
            parent.to_path_buf()
        } else {
            Path::new("C:\\").to_path_buf()
        }
    } else {
        Path::new("C:\\").to_path_buf()
    };

    let wide: Vec<u16> = candidate
        .as_os_str()
        .encode_wide()
        .chain(std::iter::once(0))
        .collect();
    let mut free_avail: u64 = 0;
    let ok = unsafe {
        GetDiskFreeSpaceExW(
            PCWSTR(wide.as_ptr()),
            Some(&mut free_avail),
            None,
            None,
        )
    };
    if ok.is_ok() {
        free_avail
    } else {
        0
    }
}

#[cfg(not(windows))]
pub fn free_disk_space_bytes(_path: &Path) -> u64 {
    0
}
