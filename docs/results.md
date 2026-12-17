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

## Voice-first revision

The new voice test uses two synthesized turns through the same PCM detector. A silent Windows output stream runs concurrently, without recording the physical microphone. The test suppresses identical echo, cancels playback and retains the incoming speech. A generated female Windows utterance passed through local LFM3 transcription as “Open YouTube”. Both typed and spoken requests reached the same fixed URL. The test intercepted the browser launch. Negative and lookalike-domain commands were rejected.

In the final test, the first 100 ms audio packet of a warm female LFM3 response reached waveOut in 602 ms. The stream finished in 3835 ms. A separate neural response was interrupted in 177 ms from the start of simulated microphone input, including the three-frame onset detector. These are single measurements. The audio samples were silenced for device tests, so these timings do not measure physical sound or room acoustics. The UI and isolated desktop tests also passed with the keyboard hidden and expanded.

## Silver desktop revision

The isolated Chrome regression ran on the compiled executable with a local HTML fixture and its own profile under cache. Windows synthesized “Open YouTube” and “Minimize the tab”. LFM3 transcribed both, planned a website and a window operation, and selected youtube.com. The test replaced the network destination with the local fixture. Chrome exposed a caption target at (995,101) with size 57 × 49. The app moved there and verified the minimized window, then restored it on a follow-up request. The browser test approved a click on the fixture's Save button. Cursor displacement, the new label Saved and a changed page title were verified. The desktop fixture also passed rejection and approval paths. Separate synthetic voice testing measured 170 ms to interrupt a neural stream.

With Lunalo closed, use the optional executable arguments --plans for planner-only probes or --browser-test for a Chrome test using the real pointer. The latter requires Chrome at its standard 64-bit Program Files path. Do not interact with the mouse during that test. The log goes to cache/browser-test.txt. It does not verify navigation to a live website.

The planner can misinterpret indirect wording. In standalone probes it sometimes confused hover, scroll and window state, and proposed an action for a how-to question. The engine checks request type separately, requires confirmation for ambiguous actions and restricts click targets. These checks do not guarantee model accuracy. Review before granting input.

## Adaptive navigation run

With automatic screenshots disabled, the Chrome fixture initially hid Notifications inside Preferences. The user goal named only Notifications. The model chose Preferences using live accessibility labels. Lunalo verified the selection, read the newly visible controls and selected Notifications. A separate page-title assertion confirmed the result. No approval was requested for navigation. Save still required review and the test approved it automatically only inside the fixture.

One warm run measured 751 ms for minimize including synthetic voice creation and local transcription, 70 ms for typed restore, 1123 ms for nested navigation and 410 ms for Save with automated approval. This excludes physical speech, microphone endpoint detection, spoken acknowledgement and any human review time. The browser destination was a local test page. General web navigation and arbitrary multi-step goals remain limited.

## Boundaries

* Audio input and output run concurrently with speech interruption. There is no incremental ASR, native continuous speech-to-speech or full acoustic echo cancellation. Responses wait for an utterance boundary. Loud speakers, music or background voices may trigger interruption. Physical mic, speaker quality and end-to-end latency need real-world testing. Cold starts can take several seconds.
* Single-window CPU capture. No GPU desktop duplication, full monitor feed, OCR fallback or crop planner. Protected, elevated, minimized or nonstandard apps may yield an error or stale content. Sampling can miss small changes. Matching UI names can be ambiguous. Test real multi-monitor DPI transitions before relying on precise targeting.
* No unrestricted agent loop, background browser control, arbitrary keyboard macros, clipboard, terminal, file tools, MCP host or autonomous external messages. Use reviewed foreground commands. Live browser handoff, the desktop launch allowlist, drag, scroll, typing, multi-step sequences and global shortcuts need further real-application testing. Windows can deny focus changes. Stop cannot reverse a completed action or forcibly unwind a blocked native call.
* Vulkan and CPU only. No CUDA-specific runtime, guaranteed memory reservation, simultaneous model scheduler or model downloader. First load, peak VRAM and inference quality depend on your system. A model load failure surfaces as an error. Select CPU in Settings if needed.
* Provider support is at the protocol level. No live external credentials, remote providers or agents tested. Unauthenticated or third-party endpoints should not be trusted with sensitive data. No background synchronization.
* Notes are explicit. Retrieval is heuristic, with encrypted files instead of SQLite. No automatic long-term conversation mining. The program is unsigned. No installer or auto-update service.
