<p align="left">
  <img src="app/Assets/Sator.svg" width="64" height="64" alt="Sator icon" />
</p>

# Sator

A blazing-fast, ultra-lightweight, genuinely native **Windows 11** BitTorrent client built with **WinUI 3 (Windows App SDK)** + a **100% Rust BitTorrent core engine** (`sator_core.dll`).

Every functional BitTorrent feature is **100% free, ad-free, and open-source forever**. Optional cosmetic visual themes & customization (**Sator Supporter**) exist solely to support independent development.

## Highlights

- **100% Native Windows 11 Fluent UI (`app/`)**:
  - Genuine `MicaBackdrop`, integrated Windows 11 titlebar, smooth Composition page transitions, zero WebView2, zero Electron, zero Win2D bloat.
  - Full qBittorrent-grade workflow: Filter sidebar (Status, Categories with custom save paths, Tags, Trackers), sortable in-place-patched transfer table, drag-and-drop `.torrent` / `magnet:` support, keyboard shortcuts, and collapsible 5-tab Inspector (**General + Pieces Map**, **Trackers**, **Peers**, **Content / Selective Files**, **Live Speed Graph**).
  - Native Windows 11 System Tray, completion notifications, single-instance `.torrent` & `magnet:` forwarding, and 20 languages (including RTL Arabic).
- **100% Pure Rust Core Engine (`core/` → `sator_core.dll`)**:
  - Powered by `librqbit` (TCP + uTP, DHT, PEX, LSD, UPnP/NAT-PMP, fastresume persistence, SOCKS5 proxy, IP blocklists).
  - Built-in **Torrent Creator**, **Watch Folder** auto-importer, **RSS Reader & Regex Auto-Downloader**, **Alternative Speed Limits & Scheduler**, **Share Ratio / Seeding Time Limits**, **Queue Priority**, and **Execution Log**.
- **Optional Cosmetic Personalization (`Sator Supporter`)**:
  - Pure OLED Black mode, Mica / Mica Alt / Acrylic / Solid window materials, 7 Accent Color palettes, 4 Progress Bar styles, 4 Speed Graph palettes, Compact/Comfortable density, and status badge styling.

## Building & Testing

```powershell
# Runs Rust tests, Rust release build (-D warnings), WinUI 3 Release x64 build (TreatWarningsAsErrors=true), and xUnit + FFI tests:
.\scripts\build-release.ps1
```

## License

MIT License — see [LICENSE](LICENSE).
