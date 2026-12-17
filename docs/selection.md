# Selection record

Paths relative to the supplied reference material. Source and manifest review only. No external project code, media or model weights vendored. License column describes the root file, not every dependency. Selections are design patterns for independent implementations.

|Snapshot and license|Source examined|Decision|
|---|---|---|
|aguvis-main · no root license|src/aguvis/serve/cli.py|Qwen2VLProcessor + Transformers image conversation. Keep multimodal parts separate, avoid Python training stack.|
|cua-cua-spaces-v0.41.76 · MIT|apps/cua-spaces-desktop/src/capture.ts and overlay.ts|Electron capture and display overlay split. Local process boundary for inference only, no remote guest isolation claimed.|
|DeskDive-0.3.0 · Apache/MIT|src/models/motor/grounding.rs and src/desktop/macos/screen.rs|Keep normalized model coordinates separate from physical target space. Quartz capture is platform specific.|
|freefall-0.3.0 · MIT|src/freefall/live/interactions.py, clients/windows/src/win/capture.rs and clients/windows/src/background.rs|Interrupt streamed turns independently of input. Avoid network voice dependency and blind background SendInput.|
|icode-dive-0.3.1 · Apache|desktop/src/renderer/PillApp.tsx and desktop/src/main/overlay.ts|Compact state display and mouse-transparent overlay. Replace Electron IPC with dispatcher events.|
|localdive-0.2.2 · Apache|src/localdive/agent/decision.py, src/localdive/grounding/grounder.py and src/localdive/overlay/pill.py|Separate decision and grounding requests. Use existing GGUF files directly instead of Ollama import.|
|MiniSkydive-main · Apache|app/Sources/MiniSkydiveKit/Capture/ScreenCaptureEngine.swift and Overlay/OverlayCoordinator.swift under the same kit|SCStream and display scale mapping. Use Windows window capture and physical bounds.|
|NanoSkydive-0.1.0 · MIT|nano.py and desktop.py|Small interruptible loop, separate desktop backend. Avoid continuous mss image submission.|
|opensky-0.9.1 · MIT|app/providers.js, app/realtime.js and app/overlay.js|Isolate provider wire formats and delta handling from presentation. No bundled Electron or whisper.|
|openSkydive-main · Apache|bridge/openskydive_bridge/screen_stream.py, src/core/overlayState.ts|Separate frame state from the overlay lifecycle. Avoid Tauri/Python bridge.|
|Parachuting-main · MIT|windows/CaptureSafety.cs, Controls.cs and Voice.cs|Primary Windows reference. Recheck physical bounds and sensitive controls, interrupt speech and require explicit action review.|
|ShowUI-main · Apache|app.py, data/template/screenspot.py|ScreenSpot coordinate tasks suggest synthetic known-target tests. No Gradio runtime.|
|spacedive-0.1.0 · no root license|Sources/Spacedive/CommandBar.swift, AudioIO.swift and LiveClient.swift|Compact stop surface, distinct capture and response events. AVAudioEngine and WebSocket are platform/provider specific.|
|UFO-3.0.10 · MIT|ufo/automator/ui_control/ui_tree.py and screenshot.py|Prefer native control bounds before pixel fallback. Bound traversal and avoid retaining the whole tree.|
|Windows-MCP-0.9.1 · MIT|src/windows_mcp/desktop/control_overlay.py and screenshot.py|Exclude indicators from capture with display affinity. Keep input consent local to desktop instead of exposing an MCP listener.|

Interaction reference [Skydive introduction](https://community.openai.com/t/meet-skydive-use-your-computer-at-the-speed-of-thought/1431315) informed voice/text switching, interruption and annotation. Original interface and vector artwork.
