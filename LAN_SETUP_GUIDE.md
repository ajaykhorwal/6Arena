# 6Arena — 6-PC LAN & WebSocket Multiplayer Setup Guide

## 1. Network Topology (6 PCs on a Single LAN)
There are two supported ways to play with 6 PCs on the same LAN (Wi-Fi or Ethernet, no internet required):

1. **Host + 5 Clients (6 PCs total — Fastest Setup):**
   - **PC 1 (Host + Player 1):** Opens `6Arena.exe` (or Unity Editor Play Mode in `MainMenu.unity`), selects Fighter & 2 Guns, goes to the Squad Lobby, and clicks **`HOST 6P`**.
   - **PCs 2–6 (Players 2–6):** Open `6Arena.exe`, select Fighter & 2 Guns, go to the Squad Lobby, enter PC 1's LAN IP in the **`SERVER IP`** input box (e.g. `192.168.1.42`), and click **`JOIN (IP)`** (or click the auto-discovered **`LAN ROOM FOUND`** banner / **`QUICK LAN`**).
2. **Optional Headless Dedicated Server + 6 Client PCs:**
   - Launch one instance with:
     ```bat
     6Arena.exe -batchmode -nographics -server --port 7777 --ws --maxPlayers 6 --name "6Arena LAN"
     ```
   - All 6 PCs enter the server's LAN IP in the **`SERVER IP`** input box and click **`JOIN (IP)`**.

## 2. Ports & Real-Time Protocols
| Service | Protocol | Default Port | Direction | Purpose |
|---|---|---|---|---|
| Game Transport (WebSockets, 60 Hz) | **TCP (WebSocket `ws://.../6arena`)** | `7777` | Inbound on Host/Server | Real-time 60 Hz movement, lag-compensated combat, hit/damage feedback, NGO sync |
| LAN Discovery | **UDP Broadcast** | `47777` | Bidirectional on LAN | Automatic room discovery in Lobby (`LAN ROOM FOUND` / `QUICK LAN`) |

## 3. Windows Defender Firewall Configuration (Host / Server PC)
Run these commands in an **Administrator PowerShell** on the Host/Server PC (or allow `6Arena.exe` when Windows Firewall prompts on first launch):

```powershell
# Allow 6Arena WebSocket Server (TCP 7777) & LAN Discovery (UDP 47777)
New-NetFirewallRule -DisplayName "6Arena WebSocket Server (TCP 7777)" -Direction Inbound -Protocol TCP -LocalPort 7777 -Action Allow -Profile Private,Domain
New-NetFirewallRule -DisplayName "6Arena LAN Discovery (UDP 47777)" -Direction Inbound -Protocol UDP -LocalPort 47777 -Action Allow -Profile Private,Domain
```

> **Important:** Set the Windows network profile on all 6 PCs to **Private** (Settings → Network & Internet → Properties → Network profile type = Private). Public Wi-Fi profiles block inbound connections and LAN discovery.

## 4. Router / Wi-Fi Checklist
- Disable **AP/Client Isolation** ("Guest Wi-Fi isolation") if wireless PCs cannot reach each other.
- If UDP broadcast discovery is blocked on a managed router, use the **`SERVER IP`** input box and click **`JOIN (IP)`** with the host's IPv4 address shown on the Host's Lobby banner (or `ipconfig`).
