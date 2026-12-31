# StageBraid

**[Download the StageBraid Windows x64 installer](https://github.com/paulonevrything/stagebraid/releases/latest/download/StageBraid-Setup.exe)** · [Portable ZIP](https://github.com/paulonevrything/stagebraid/releases/latest/download/StageBraid-win-x64.zip) · [Release notes and checksums](https://github.com/paulonevrything/stagebraid/releases/latest) · [Website and simulator](https://paulonevrything.github.io/stagebraid/)

This unsigned preview includes the .NET runtime. Run the installer and launch **StageBraid** from the Start menu, or extract the entire ZIP and run **StageBraid.Tray.exe**.

A self-hosted tablet control desk for a single live operator and a standby tablet. This is a development preview. Rehearse on isolated equipment before using it in a live production.

## Try the tablet dashboard

Download [StageBraid.html](docs/StageBraid.html) using **Download raw file** on GitHub. Open the saved file in a browser with JavaScript enabled. Everything runs locally with simulated inputs and sample images. The standalone file has no live device or multi-tablet connections.

![Simulator dashboard](docs/dashboard.png)

To regenerate the single-file demo, run `npm ci` and `npm run offline` from `Web`. The Windows build script also regenerates it. The portable repository archive includes the Windows preview in `out/StageBraid-win-x64.zip`. For a source-only checkout, use the build instructions below.

## Windows quick start

The installer is `StageBraid-Setup.exe`. It installs the app under `%LOCALAPPDATA%\Programs\StageBraid` and creates a StageBraid Start menu shortcut. The ZIP also works without installation.

**Upgrading from an earlier preview** — Exit the old tray app before starting StageBraid. To keep profiles, device settings and pairings, back up the previous data folder and copy its contents into an empty `%LOCALAPPDATA%\StageBraid` folder under the same Windows account before first launch. Use the old tray’s **Show certificate folder** to locate that data. Keep the database and keys private. The new bridge exports `StageBraid.cer` on LAN startup. The standalone simulator uses new browser storage, so recreate offline layouts after switching files.

1. Extract the entire Windows x64 ZIP. Run **StageBraid.Tray.exe**. The build is unsigned.
2. Leave **This computer only** and the empty configuration `{}` selected. Click **Apply and restart bridge**, then **Open dashboard**. Local mode binds to http://127.0.0.1:5080. It trusts local clients, so use it only on a trusted workstation.
3. The amber **Simulator** badge identifies simulated controls. The photographs are local sample images. Tap a camera to make it live. Tap **Direct** to switch to preview-first mode. Select an input, then Cut or Auto (Fade in vMix).
4. Choose one to four panels in the toolbar, or expand an individual panel. **Edit dashboard** shows all four for arrangement. Move the apps you want into the first positions, pick controls, and use Customize for aliases and widths. Save writes the current layout and switching modes to the bridge. Save as creates a separate profile. Choose saved profiles from the menu next to the logo.
5. Closing the settings window hides it. Double-click the tray icon to restore it. Use its Exit menu to stop the bridge. Applying settings interrupts all clients. There is no automatic restart of the bridge.

## Pair tablets without internet

Use a trusted private LAN with client isolation turned off. Wire the production PCs and switcher to the router. Reserve a stable address for the bridge. Allow inbound TCP 8443 on that private interface only. Keep control APIs off the public internet. Other device control protocols may be plaintext.

* Choose the PC's LAN IPv4 address in the tray and restart. Use **Show certificate folder**. Transfer only **StageBraid.cer** from the PC to each tablet using a trusted method. Verify the fingerprint against the original. Keep the **authority.pfx**, pairing files and database private. The CA key is protected with Windows DPAPI for the current account.
* Install the certificate as a trusted CA. On iPadOS install the profile, then enable full trust under General → About → Certificate Trust Settings. On Android use the security settings for installing a CA certificate. Only do this on tablets that you administer. A trusted CA can authenticate other sites. Remove it when decommissioning the bridge.
* Scan the tray QR or enter the displayed HTTPS URL. Enter a tablet name and the six-digit code. Codes rotate on use and expire after five minutes or eight attempts. Select **New pairing code** if needed. You can save the page to the home screen.
* Connect the primary tablet first. The first session has control. Additional sessions subscribe read-only. **Take control** requires confirmation and immediately demotes the former controller. A three-second missed heartbeat releases the lease. A backup requires manual takeover. Unsaved edits are local. Reopen a saved profile on the backup after editing on the primary.
* Revoke all tablets from the tray when a tablet is lost. Trust is separate from pairing. Revoke sessions and remove the CA from affected devices when retiring an installation.
* No external service, CDN, STUN or cloud account is required at runtime. The dashboard requires the bridge to be reachable.

## Live setup

### Apps on separate computers

Run one Windows bridge. In its tray, choose **Edit app addresses and ports**, check the apps you use and enter each computer’s LAN IP or hostname. Use the switcher’s IPv4 address for ATEM. Select **Use these addresses**, then **Apply and restart bridge** when a brief interruption is safe. **This computer only** limits dashboard access. It still permits outbound connections to other computers. Phones and tablets connect to the bridge.

For example, the bridge could run on 192.168.1.10, vMix on .11, EasyWorship on .12, FreeShow on .13 and ATEM on .14. Use stable addresses. Enable each remote API on its own machine and permit access from the bridge on the trusted LAN. Leave the port blank for vMix TCP 8099, FreeShow TCP 5505, ATEM UDP 9910 or EasyWorship discovery. If multicast discovery is unavailable, enter the current EasyWorship Remote TCP port alongside its host. Approve pairing on that computer.

Check each destination in **Connections**. Remote controls and slide text work independently of video. For remote video, enable NDI output on the source machine and select its feed under **Video sources**. Window capture and vMix snapshots require the application to run on the bridge PC.

Open **Connections** from the dashboard header. **Reconnect** restarts only the selected app’s connection. The same button appears in its panel header (a circular arrow on narrow screens). A successful retry shows a green status dot. EasyWorship may require approval in its Remote menu.

**Load on startup** is saved per app on the bridge. Changes take effect at the next bridge start and leave the current show running. Unchecked apps remain available via **Connect** in Connections. This loads the app for this session without changing its startup choice. The bridge connects to running applications and does not launch their desktop executables. Only the active controller can make changes. Profiles still determine panel order and how many panels are visible.

On Windows, set `"easy": {"host":"127.0.0.1"}` without a port to detect the local EasyWorship process’s single listening port on each connection attempt. An explicit port stays fixed. Other hosts use the existing network discovery settings.

Alternatively, edit the tray JSON directly and restart. **Any configured endpoint enables live mode for the entire bridge**. Omitted devices remain offline unless configured separately in the dashboard. Restoring `{}` and restarting returns to simulation. Command buttons send real actions immediately. Recording and streaming stop require confirmation in the dashboard.

```json
{
  "vmix": {"host":"192.168.1.11","port":8099},
  "easy": {"host":"192.168.1.12"},
  "free": {"host":"192.168.1.13","port":5505},
  "atem": {"host":"192.168.1.14"}
}
```

The tray writes `devices.json` under the current user's LocalApplicationData/StageBraid directory. Command-line options include `--data <folder>`, `--lan <private-ip>`, and `--port <number>`. Each adapter reconnects separately. The server stores dashboard profiles and approved credentials in SQLite. Never publish that folder.

| Integration | Current implementation and prerequisites |
| --- | --- |
| vMix | Enable TCP API. Persistent connection, tally subscription, XML refresh every 650 ms. Uses input keys, explicit recording and streaming commands, Cut, Fade and fade to black. No HTTP fallback yet. |
| EasyWorship | Target 7.3+ with remote enabled. Resolve the named host by Bonjour/mDNS or specify both address and remote TCP port to bypass discovery. Approve the remote in EasyWorship. The Windows helper displays the actual main output from EasyWorship 8. The Remote connection provides current and next slide text and position when available. |
| FreeShow | Enable API, usually port 5505. Socket.IO over WebSocket. Configure Smart speech recognition, microphone, Bible and automatic scripture detection on the PC. The listener control uses smart_toggle_stt if advertised. This affects listening for Smart features and cannot independently enable Bible detection. Without state feedback use explicit Listen / Stop mic. Scripture sends a reference live. |
| Blackmagic ATEM | The standard bridge supports four-input ATEM Mini switching and live and preview tally over Ethernet. USB video works independently. |
| NDI | Video sources can use advertised NDI feeds through the local Windows runtime. The separate WebRTC monitor requires the optional C++ worker. |

### ATEM Mini controls

Connect the Mini to the same local network as the bridge PC over Ethernet (UDP 9910). Find the switcher's IPv4 address in ATEM Setup. In live mode open **ATEM Mini**, enter the private IPv4 address and choose **Connect**. If the Mini is your only device, first configure the `atem` entry shown above to leave simulator mode.

The saved address overrides the standard build's JSON address. **Forget IP** disconnects and clears the saved destination, including on restart. Enter the address again to reconnect. Use **Connections** to choose whether to load the switcher on startup.

- **Live** selects HDMI 1–4 directly on program. It changes the output immediately.
- **Preview** cues a source. **Cut** takes it live immediately and **Auto** uses the switcher's current transition.
- Red and green selections follow switcher feedback, including physical button changes. The controls work without video capture. Check both buses and transitions off air before your first production. The Ethernet adapter has been tested with a simulated switcher only.

### ATEM Mini video

In live mode, open **ATEM Mini** on the dashboard, even if its switcher control connection is offline. These preview assignments never change the switcher's routing.

1. Connect the four-input ATEM Mini to this PC over USB-C using a data cable. From the local dashboard, select **Refresh sources** and choose the Blackmagic video device under **Program**. If vMix already uses the USB device, select its vMix input instead.
2. The original Mini's USB feed carries a single switched program. To also monitor its HDMI output here, connect that output to an HDMI capture device and select it under **HDMI monitor**. A passthrough capture device can keep a physical monitor connected.
3. The four HDMI slots each need a separate camera feed via capture hardware, vMix or NDI. They cannot extract four isolated cameras from a single program signal. Leave missing sources unassigned. See the [Blackmagic ATEM Mini manual](https://documents.blackmagicdesign.com/UserManuals/ATEM_Mini_Manual.pdf).
4. Enlarge any assigned view or pick it from **Preview** beside the dashboard controls. Assignments persist on this bridge. Video is silent and available to paired tablets. USB devices can only be selected on the local bridge dashboard. Windows camera access must be available for hardware capture.

### Motion previews on Windows

The Windows build includes a helper in the Capture subfolder. For manual development builds run `dotnet publish Capture -c Release -o Bridge/bin/Release/net10.0/Capture` alongside a Release bridge build. The helper reads Windows Graphics Capture frames from the local vMix window or EasyWorship main output. Windows may display a capture border. Keep vMix unminimized with unique input names and the input tiles visible. Use the same PC and loopback host. Automatic detection depends on the apps' Windows layouts. If a tile cannot be matched, the dashboard uses snapshots. EasyWorship falls back to text if rendered output is unavailable. Next-slide previews are text.

Open **Connections → Video sources** for a connected app to select a dedicated NDI feed, including [FreeShow NDI output](https://freeshow.app/docs/ndi) or individual ATEM cameras. Refresh after enabling the sender. On Windows the bridge looks for the x64 NDI runtime in standard NDI 6 and EasyWorship installation directories. No vendor runtime is redistributed. Only the current controller can assign sources.

Visible previews share a single helper per local app or capture device and a receiver per NDI feed. Changed JPEG frames travel over independent WebSockets. The local helper targets up to 30 fps for motion and slows down for still-only vMix sessions. Actual frame rate depends on source, GPU, CPU and network capacity. Use dedicated feeds for critical inputs and verify them at rehearsal.

### vMix snapshot fallback

Run the Windows bridge on the same PC as vMix and use `127.0.0.1` as the vMix host. Visible tiles request JPEG snapshots with vMix’s SnapshotInput function, independently of the optional NDI monitor. Still images refresh about every four seconds. Other inputs request a frame every half second after the last response. The bridge limits total capture rate, so more inputs can reduce each tile’s update rate. These are silent thumbnails for identification, not frame-accurate returns. vMix needs write access to the bridge data folder for temporary JPEGs. The bridge resizes and deletes each file after capture. Input snapshots add load to vMix and local storage. Check performance before a production show.

## Build and self-host

Use Node 24, npm, .NET SDK 10 and PowerShell on Windows x64. Run `./build.ps1` from the project root for a self-contained ZIP. Add `-Installer` with Inno Setup 6 installed under Program Files (x86). CI also builds and tests source. The default build omits vendor SDK bindings. Restore requires internet or populated package caches.

For a simulator build on Linux, macOS or Windows run from the project root:

```sh
cd Web
npm ci
npm run build
cd ..
dotnet run --project Bridge
```

Open http://127.0.0.1:5080. Run the published executable from its own directory. The Windows tray is optional. The source is MIT licensed except third-party code, runtime components, sample photography and vendor dependencies. See NOTICES.md and PHOTOS.md.

### Optional ATEM SDK build

Install the Blackmagic ATEM software and Windows Switchers SDK with its COM type library registered. Generate or supply the SDK's BMDSwitcherAPI interop assembly and run `./build.ps1 -AtemInterop C:\SDK\BMDSwitcherAPI.dll`. The adapter implements SDK callbacks on a dedicated MTA thread and periodically reconciles bus state. Verify the generated interop signatures and firmware with your particular SDK before relying on it. This conditional build has not been compiled against Blackmagic binaries here.

### Optional NDI worker

Use Visual Studio 2022 C++ tools, CMake 3.24+, x64 NDI SDK and runtime, GStreamer MSVC x64 runtime and development components 1.22+ including webrtcbin, libnice, videoconvertscale, h264parse, RTP and Media Foundation H.264 encoder. Install nlohmann-json via vcpkg. Put pkg-config and GStreamer bin on PATH, set PKG_CONFIG_PATH to GStreamer's lib/pkgconfig and NDI_SDK_DIR to the SDK root.

```powershell
cmake -S Video -B Video/build -A x64 "-DCMAKE_TOOLCHAIN_FILE=$env:VCPKG_ROOT/scripts/buildsystems/vcpkg.cmake"
cmake --build Video/build --config Release
Copy-Item Video/build/Release/StageBraid.Video.exe out/win-x64/
```

The tray launches the worker if installed alongside it. Standalone users start the worker separately. The browser sends the SDP offer through the bridge and receives WebRTC media directly from the PC. Allow private-network UDP for the worker. No audio is captured. The worker requests lower-bandwidth UYVY frames and uses Media Foundation H.264. Confirm encoder support, codecs, NDI format, firewall, resource use and WebRTC negotiation on actual equipment. The optional source is experimental and uncompiled here. Restart the worker if it fails. Check vendor licenses and redistribution rights before shipping any vendor-enabled package.

## Tests and commissioning

* Run `dotnet test tests` and `npm test` in Web for the frontend suite. Run `dotnet build Bridge`, install Python 3.12 with websockets 16, then `python tests/protocols.py` from the root. The protocol test starts isolated TCP and WebSocket doubles and checks trusted HTTPS, pairing and duplicate prevention on loopback.
* Start a fresh simulator on port 5080 with a temporary data folder. In Web run `npx playwright install chromium` and `npx playwright test`. The tests change simulator state and save a profile. Use a fresh folder for each run. The performance test reports DOM click to live indication over loopback.
* Commission on a rehearsal network. Confirm every input name, program and preview tally against the switcher and vMix. Verify start/stop with disposable media and a private stream destination. Verify slide and item navigation, mic state and Bible display. Confirm manually operated desk changes appear on the tablet. Disconnect each application and the Wi-Fi in turn. Verify no replay, then take over from the backup.
* Before production run four hours with all apps active. Compare dropped frames, CPU and memory with preview on/off. Measure tablet-to-device command p95 under 50 ms, event feedback under 100 ms, preview under 300 ms. Poll-only feedback can be slower. These are targets, not certified measurements.

## Extension points

Implement IMediaAdapter or derive from Adapter, register the device in Program.cs, then provide its labels, action rendering and defaults in Web/src. Device state is authoritative. WebSocket /ws/v1 sends snapshot, role, per-device delta, sent, error and pong. Send command messages with unique id, device, action, optional value and bus. A sent acknowledgement confirms dispatch only. The bridge never replays commands on reconnect. Profiles use GET /api/v1/profiles and PUT /api/v1/profiles/{id}. Other routes under /api/v1 include health, devices, controls, pair, ndi/sources and ndi/offer.
