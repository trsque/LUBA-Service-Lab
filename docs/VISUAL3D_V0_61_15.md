# LUBA Service Lab — Visual Mode v0.61.15 (experimental)
Visual-only Three.js + WebView2CompositionControl inside the existing WPF diagnostic view.

## Architecture
- Existing C# BLE, hardware commands, log storage, validators and node diagnostics are unchanged.
- One `NodesWindow.Visual3D.cs` exists per robot workspace. It sends a read-only JSON snapshot every ~850 ms **only while Visual Mode is displayed**.
- BMS voltage/SOC, LF/RF/LB/RB wheel speeds and both cutter mechanical RPM come exclusively from the existing per-field RX caches and timestamps.
- The renderer uses an additional 2.7s heartbeat timeout; stale values never drive the 3D motors, even if the UI thread stalls.
- Dashboard model is a procedural approximation, **not** manufacturer CAD or a safety certification.
- WebView2 accepts no robot commands from JavaScript. Only a `ready` handshake is handled.
- Assets load locally from `Visual3D.index.html` and `Visual3D.app.js` embedded in the EXE. Node.js and Internet are NOT needed on the customer PC, but the Edge WebView2 Runtime is required.
- If WebView2 cannot start, the existing Professional WPF dashboard remains usable.

## Build
Windows CI installs Node.js 22, runs `npm install && npm run build` from `src/LubaLinkInspector/Visual3D` before starting .NET 8 build/tests. The Vite configuration writes stable `dist/index.html` and `dist/app.js` files, embedded via MSBuild resources.
For a local developer build, run the same npm commands first; then `dotnet publish` the original WPF project.

## Acceptance criteria
1. Initial mode remains Professional. Switching to 3D must not disconnect the robot or change any control command.
2. Source RX speed is zero = wheels visually stopped. Unknown/stale speed = no wheel motion. Same for cutting RPM.
3. BMS fields are independent: new voltage RX never revives old SOC.
4. Inactive/hidden 3D view stops updating. Returning to Professional shows the old dashboard.
5. No remote CDN fetch, no runtime npm dependency, no external navigation.
6. Test LUBA 2 and LUBA 3 physically for orientation/geometry; the generated model is a design placeholder.
7. Validate on 1366×768 and 1920×1080, with WebView2 Runtime missing and GPU-disabled fallback.

## Limitations
- No official CAD meshes/GLB assets yet; the chassis is a lightweight custom Three.js geometry.
- RTK currently displays freshness only, not sensor quality; LiDAR is N/A on models without it.
- Tests cannot replace validation on a physical mower. v0.61.15 is a preview, not certified for field use.
