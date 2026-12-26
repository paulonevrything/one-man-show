# One Man Show

A self-hosted tablet control desk for a single live operator and a standby tablet. This is a development preview. Rehearse on isolated equipment before using it in a live production.

## Try the tablet dashboard

Download [OneManShow.html](docs/OneManShow.html) using **Download raw file** on GitHub. Open the saved file in a browser with JavaScript enabled. Everything runs locally with simulated inputs and sample images. The standalone file has no live device or multi-tablet connections.

![Simulator dashboard](docs/dashboard.png)

To regenerate the single-file demo, run `npm ci` and `npm run offline` from `Web`. The Windows build script also regenerates it. The portable repository archive includes the Windows preview in `out/OneManShow-win-x64.zip`. For a source-only checkout, use the build instructions below.

## Windows quick start

1. Extract the entire Windows x64 ZIP. Run **OneManShow.Tray.exe**. The build is unsigned.
2. Leave **This computer only** and the empty configuration `{}` selected. Click **Apply and restart bridge**, then **Open dashboard**. Local mode binds to http://127.0.0.1:5080. It trusts local clients, so use it only on a trusted workstation.
3. The amber **Simulator** badge identifies simulated controls. The photographs are local sample images. Tap a camera to make it live. Tap **Direct** to switch to preview-first mode. Select an input, then Cut or Auto (Fade in vMix).
4. Choose one to four panels in the toolbar, or expand an individual panel. **Edit dashboard** shows all four for arrangement. Move the apps you want into the first positions, pick controls, and use Customize for aliases and widths. Save writes the current layout and switching modes to the bridge. Save as creates a separate profile. Choose saved profiles from the menu next to the logo.
5. Closing the settings window hides it. Double-click the tray icon to restore it. Use its Exit menu to stop the bridge. Applying settings interrupts all clients. There is no automatic restart of the bridge.

## Pair tablets without internet

Use a trusted private LAN with client isolation turned off. Wire the production PCs and switcher to the router. Reserve a stable address for the bridge. Allow inbound TCP 8443 on that private interface only. Keep control APIs off the public internet. Other device control protocols may be plaintext.

* Choose the PC's LAN IPv4 address in the tray and restart. Use **Show certificate folder**. Transfer only **OneManShow.cer** from the PC to each tablet using a trusted method. Verify the fingerprint against the original. Keep the **authority.pfx**, pairing files and database private. The CA key is protected with Windows DPAPI for the current account.
* Install the certificate as a trusted CA. On iPadOS install the profile, then enable full trust under General → About → Certificate Trust Settings. On Android use the security settings for installing a CA certificate. Only do this on tablets that you administer. A trusted CA can authenticate other sites. Remove it when decommissioning the bridge.
* Scan the tray QR or enter the displayed HTTPS URL. Enter a tablet name and the six-digit code. Codes rotate on use and expire after five minutes or eight attempts. Select **New pairing code** if needed. You can save the page to the home screen.
* Connect the primary tablet first. The first session has control. Additional sessions subscribe read-only. **Take control** requires confirmation and immediately demotes the former controller. A three-second missed heartbeat releases the lease. A backup requires manual takeover. Unsaved edits are local. Reopen a saved profile on the backup after editing on the primary.
* Revoke all tablets from the tray when a tablet is lost. Trust is separate from pairing. Revoke sessions and remove the CA from affected devices when retiring an installation.
* No external service, CDN, STUN or cloud account is required at runtime. The dashboard requires the bridge to be reachable.

## Live setup

In the tray replace `{}` with a JSON object and restart. **Any configured endpoint enables live mode for the entire bridge**. Omitted devices remain offline. Restoring `{}` and restarting returns to simulation. Command buttons send real actions immediately. Recording and streaming stop require confirmation in the dashboard.

```json
{
  "vmix": {"host":"127.0.0.1","port":8099},
  "easy": {"host":"192.168.1.11"},
  "free": {"host":"192.168.1.12","port":5505},
  "atem": {"host":"192.168.1.13"}
}
```

The tray writes `devices.json` under the current user's LocalApplicationData/OneManShow directory. Command-line options include `--data <folder>`, `--lan <private-ip>`, and `--port <number>`. Each adapter reconnects separately. The server stores dashboard profiles and approved credentials in SQLite. Never publish that folder.

| Integration | Current implementation and prerequisites |
| --- | --- |
| vMix | Enable TCP API. Persistent connection, tally subscription, XML refresh every 650 ms. Uses input keys, explicit recording and streaming commands, Cut, Fade and fade to black. No HTTP fallback yet. |
| EasyWorship | Target 7.3+ with remote enabled. Resolve the named host by Bonjour/mDNS or specify both address and remote TCP port to bypass discovery. Approve the remote in EasyWorship. Slide and schedule navigation, play and pause. Slide position is unavailable. |
| FreeShow | Enable API, usually port 5505. Socket.IO over WebSocket. Configure Smart speech recognition, microphone, Bible and automatic scripture detection on the PC. The listener control uses smart_toggle_stt if advertised. This affects listening for Smart features and cannot independently enable Bible detection. Without state feedback use explicit Listen / Stop mic. Scripture sends a reference live. |
| Blackmagic ATEM | Requires optional SDK build. First mix/effects block, external inputs, preview, program, cut and auto. The standard portable build leaves live ATEM offline. |
| NDI | Requires optional worker. One silent monitor, with 720p15 target and reduced quality under processing pressure. Only sources advertised via NDI are listed. An ATEM needs a separate NDI sender such as vMix. Live input tiles show names and tally, not independent video thumbnails. |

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

### Optional ATEM integration

Install the Blackmagic ATEM software and Windows Switchers SDK with its COM type library registered. Generate or supply the SDK's BMDSwitcherAPI interop assembly and run `./build.ps1 -AtemInterop C:\SDK\BMDSwitcherAPI.dll`. The adapter implements SDK callbacks on a dedicated MTA thread and periodically reconciles bus state. Verify the generated interop signatures and firmware with your particular SDK before relying on it. This conditional build has not been compiled against Blackmagic binaries here.

### Optional NDI worker

Use Visual Studio 2022 C++ tools, CMake 3.24+, x64 NDI SDK and runtime, GStreamer MSVC x64 runtime and development components 1.22+ including webrtcbin, libnice, videoconvertscale, h264parse, RTP and Media Foundation H.264 encoder. Install nlohmann-json via vcpkg. Put pkg-config and GStreamer bin on PATH, set PKG_CONFIG_PATH to GStreamer's lib/pkgconfig and NDI_SDK_DIR to the SDK root.

```powershell
cmake -S Video -B Video/build -A x64 "-DCMAKE_TOOLCHAIN_FILE=$env:VCPKG_ROOT/scripts/buildsystems/vcpkg.cmake"
cmake --build Video/build --config Release
Copy-Item Video/build/Release/OneManShow.Video.exe out/win-x64/
```

The tray launches the worker if installed alongside it. Standalone users start the worker separately. The browser sends the SDP offer through the bridge and receives WebRTC media directly from the PC. Allow private-network UDP for the worker. No audio is captured. The worker requests lower-bandwidth UYVY frames and uses Media Foundation H.264. Confirm encoder support, codecs, NDI format, firewall, resource use and WebRTC negotiation on actual equipment. The optional source is experimental and uncompiled here. Restart the worker if it fails. Check vendor licenses and redistribution rights before shipping any vendor-enabled package.

## Tests and commissioning

* Run `dotnet test tests` and `npm test` in Web for the frontend suite. Run `dotnet build Bridge`, install Python 3.12 with websockets 16, then `python tests/protocols.py` from the root. The protocol test starts isolated TCP and WebSocket doubles and checks trusted HTTPS, pairing and duplicate prevention on loopback.
* Start a fresh simulator on port 5080 with a temporary data folder. In Web run `npx playwright install chromium` and `npx playwright test`. The tests change simulator state and save a profile. Use a fresh folder for each run. The performance test reports DOM click to live indication over loopback.
* Commission on a rehearsal network. Confirm every input name, program and preview tally against the switcher and vMix. Verify start/stop with disposable media and a private stream destination. Verify slide and item navigation, mic state and Bible display. Confirm manually operated desk changes appear on the tablet. Disconnect each application and the Wi-Fi in turn. Verify no replay, then take over from the backup.
* Before production run four hours with all apps active. Compare dropped frames, CPU and memory with preview on/off. Measure tablet-to-device command p95 under 50 ms, event feedback under 100 ms, preview under 300 ms. Poll-only feedback can be slower. These are targets, not certified measurements.

## Extension points

Implement IMediaAdapter or derive from Adapter, register the device in Program.cs, then provide its labels, action rendering and defaults in Web/src. Device state is authoritative. WebSocket /ws/v1 sends snapshot, role, per-device delta, sent, error and pong. Send command messages with unique id, device, action, optional value and bus. A sent acknowledgement confirms dispatch only. The bridge never replays commands on reconnect. Profiles use GET /api/v1/profiles and PUT /api/v1/profiles/{id}. Other routes under /api/v1 include health, devices, controls, pair, ndi/sources and ndi/offer.
