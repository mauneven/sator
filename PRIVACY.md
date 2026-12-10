# Privacy Policy — Sator

**Effective Date:** December 2026

Sator is a free, ad-free, open-source native Windows 11 BitTorrent client.

## 1. Zero Developer Telemetry or Analytics
- Sator collects **zero** telemetry, usage analytics, crash tracking, or advertising identifiers.
- Sator does not communicate with any developer-operated server.

## 2. Local Data Storage
- Application settings (`settings.json`), categories/tags/RSS rules (`metadata.json`), visual preferences (`personalization.json`), and BitTorrent fastresume session files are stored strictly locally in `%LOCALAPPDATA%\Sator\`.
- You can inspect or delete all local data at any time by removing `%LOCALAPPDATA%\Sator\`.

## 3. Peer-to-Peer BitTorrent Network Activity
- When you add a torrent or magnet link, Sator connects directly to the BitTorrent peers, DHT nodes, and trackers specified by that torrent (or your configured SOCKS5 proxy).
- Like all BitTorrent clients, peers in a swarm can see your IP address unless you use a VPN or SOCKS5 proxy.

## 4. Microsoft Store Purchases (`Sator Supporter`)
- Optional visual personalization add-ons are processed exclusively by Microsoft through the Microsoft Store (`StoreContext`). Sator never sees or stores payment details or personal account data.
