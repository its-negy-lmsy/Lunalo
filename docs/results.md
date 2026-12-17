# Windows validation

Tested on Windows 11 with an RTX 4050 Laptop GPU and driver 621.14. Run `./tests/run.ps1` with Lunalo closed. It builds the application, renders the UI, opens a temporary fixture and launches the five GGUF adapters. Let the test window retain focus. Logs and synthetic images go to cache. The UI test uses separate note and history files. The model probe reports raw answers. Check answer quality separately from HTTP success.

## 18 December 2026

Elapsed milliseconds measured inside the compiled application. First request includes server startup, loading and initial computation. Warm tests repeat the same short prompts, with the first sample excluded. Nearest-rank percentiles on small samples are indicative. They are not representative of long or varied prompts.

|Path|First ms|Warm n|Median ms|p95 ms|
|---|---:|---:|---:|---:|
|Window capture, 638 × 375 fixture, PNG + comparison|—|20|14.0|20.5|
|D1 text classification|10964|20|23.0|25.8|
|FunctionGemma calculator suggestion|1224|10|76.8|84.4|
|EmbeddingGemma document vector|1498|20|24.8|28.8|
|Omni short arithmetic, after vision|157|20|76.6|78.5|

* Omni read SAVE on an 800 × 480 synthetic image. First call including load took 26236 ms, second 100 ms. Arithmetic returned 19 for 12 + 7.
* Generated 76844 bytes of speech in 2707 ms, then transcribed “The sky is blue.” in 4023 ms. An earlier name test mistranscribed Lunalo. Windows voice generated a 58450-byte WAV. Enumerated three input and five output devices plus system defaults. Physical microphone capture, speaker quality, acoustic echo and real conversation latency were not verified.
* Cancellation at the first streamed text delta returned to the caller in 0.77 ms in one trial. This does not measure GPU drain, hotkey latency, OS actions already dispatched or audio stop.
* Embeddings returned 768 values. Dog-name query cosine similarity was 0.796 for the matching note versus 0.577 for a planet fact. Encrypted explicit note reload separately passed.
* Holo returned (700,500) in 40011 ms including load and 103 ms warm. The true center was (750,750) in normalized units. **Grounding failed** even with a 1024-token image minimum. Estimates can be shown, never used as click authorization.
* GPU-wide free memory reported by nvidia-smi was 5370 MiB before the decision server, 4128 before Tools, 4097 before Omni, 1870 before swapping D1 for Holo and 2031 after Holo. These snapshots include Windows and other applications. They are not dedicated per-process allocations.
* The desktop test verified negative-origin coordinate math, a separate-process PrintWindow capture, duplicate matching, an exclusion, an accessible button, cancellation at review, an approved UI Automation invocation, the changed label and the fixture title. Rendered and inspected bar, settings, review and overlay. No private user windows or microphone recordings used for the tests.

## Boundaries

* No full-duplex voice, acoustic echo cancellation, noise suppression, incremental ASR or native continuous speech-to-speech. Windows voice and LFM3 are buffered. Voice and actions share a turn. Cold starts and speech miss the real-time target.
* Single-window CPU capture. No GPU desktop duplication, full monitor feed, OCR fallback or crop planner. Protected, elevated, minimized or nonstandard apps may yield an error or stale content. Sampling can miss small changes. Matching UI names can be ambiguous. Test real multi-monitor DPI transitions before relying on precise targeting.
* No unrestricted agent loop, background browser control, arbitrary keyboard macros, clipboard, terminal, file tools, MCP host or autonomous external messages. Use reviewed foreground commands. The launch allowlist, drag, scroll, typing, multi-step sequences and global shortcuts need further real-application testing. Windows can deny focus changes. Stop cannot reverse a completed action or forcibly unwind a blocked native call.
* Vulkan and CPU only. No CUDA-specific runtime, guaranteed memory reservation, simultaneous model scheduler or model downloader. First load, peak VRAM and inference quality depend on your system. A model load failure surfaces as an error. Select CPU in Settings if needed.
* Provider support is at the protocol level. No live external credentials, remote providers or agents tested. Unauthenticated or third-party endpoints should not be trusted with sensitive data. No background synchronization.
* Notes are explicit. Retrieval is heuristic, with encrypted files instead of SQLite. No automatic long-term conversation mining. The program is unsigned. No installer or auto-update service.
