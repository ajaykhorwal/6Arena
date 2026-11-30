# 6Arena — LAN & Dedicated Server Setup Guide

*(This guide will be updated with exact executable paths and verified test outputs once builds are generated in Phase 10.)*

## 1. Network Topology
- **Dedicated Server PC (Laptop):** Runs `6ArenaServer.exe` only (no graphical window, 0 player slots occupied).
- **Player PCs (2 to 6 Windows 10/11 machines):** Run `6Arena.exe` on the same LAN (Wi-Fi, Ethernet, or mixed Wi-Fi + Ethernet).
- **No internet required** during LAN gameplay.

## 2. Default Ports & Protocols
| Service | Protocol | Default Port | Direction | Purpose |
|---|---|---|---|---|
| Game Transport (Unity Transport) | **UDP** | `7777` (configurable) | Inbound on Server | Real-time gameplay, movement, combat, NGO replication |
| LAN Discovery | **UDP Broadcast** | `47777` | Bidirectional on LAN | Automatic server discovery in `Join LAN` menu |

## 3. Windows Defender Firewall Configuration (Server Laptop)
Run these commands in an **Administrator PowerShell** on the dedicated server laptop before hosting:

```powershell
# Allow 6Arena Dedicated Server inbound UDP traffic
New-NetFirewallRule -DisplayName "6Arena Dedicated Server (UDP 7777)" -Direction Inbound -Protocol UDP -LocalPort 7777 -Action Allow -Profile Private,Domain
New-NetFirewallRule -DisplayName "6Arena LAN Discovery (UDP 47777)" -Direction Inbound -Protocol UDP -LocalPort 47777 -Action Allow -Profile Private,Domain
```

> **Important:** Ensure the Windows network profile on both the server laptop and all player PCs is set to **Private** (Settings → Network & Internet → Properties → Network profile type = Private). Public Wi-Fi profiles often block peer-to-peer UDP broadcasts and inbound connections.

## 4. Router / Wi-Fi Checklist
- Disable **AP/Client Isolation** ("Guest Wi-Fi isolation") on your router if Wi-Fi clients cannot see Ethernet clients or each other.
- If UDP broadcast discovery is blocked on a managed router, use **Direct Connect** in the `Join LAN` menu and enter the server laptop's local IPv4 address (check via `ipconfig`, e.g., `192.168.1.50`) and port (`7777`).

## 5. Launching the Dedicated Server (Preview)
```bat
6ArenaServer.exe -batchmode -nographics -server --port 7777 --name "6Arena LAN Match" --maxPlayers 6 --duration 600
```
