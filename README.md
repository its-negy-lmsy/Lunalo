# Lunalo

A local-first Windows desktop companion. A small floating bar handles typed questions, voice turns, window questions, guided pointing and reviewed actions. Early Windows build for x64. The application uses your own models. No sign-in or hosted API required.

![Lunalo desktop bar](docs/bar.png)

## Start

Open **app/Lunalo.exe** from the project folder. To pin it, right-click the running icon on the Windows taskbar and choose **Pin to taskbar**. Keep the executable in app so it can find the adjacent models, cache and lib directories. The minus button hides Lunalo. Use the tray menu to quit and release models.

Choose **Enable voice** once to start listening now and at future launches. **Stay muted** leaves the mic off. In duplex mode Lunalo warms the local Omni model while listening. You can begin speaking during warm-up. Speak over a reply to interrupt it. For best results use headphones. The keyboard button opens or hides the optional text field.

* **Ctrl + Alt + Space** brings the bar back. Drag the title to move it. Double-click the title to collapse.
* **Ctrl + Alt + M** toggles voice. Tap the mic to mute. In manual mode hold the shortcut longer than 430 ms to send on release. Under Settings → Voice turn off LFM3 for a faster female Windows voice.
* **Ctrl + Alt + X** cancels the current turn and stops listening. Escape works with the bar focused. Already delivered input cannot be undone.
* Open **Settings → Models → Warm up local chat** to load Omni and optionally D1 ahead of a conversation. First loads can take tens of seconds. Settings changes release models and clear the active chat.
* Open **Settings → Diagnostics** to check model residency, last request time, desktop memory, free GPU memory and recent activity.

## Try it

|Request|What it does|
|---|---|
|Open YouTube|Sends the fixed YouTube homepage to the default browser for either voice or text. No general desktop control grant is needed.|
|What time is it?|Reads the system clock without a model.|
|Remember my dog is called Pepper|Saves an explicit encrypted note. Try “recall dog” after restarting.|
|What is on my screen?|Enable the monitor button and focus a regular app before returning to Lunalo. Only the last active window is used.|
|Where is Save?|With window access, finds a matching accessible control or shows an experimental visual estimate.|
|Open calculator|Enable desktop actions in Settings → Window & tools. Approve the launch.|
|Click Save|Requires both permissions. Check the target before selecting Allow once.|
|Move to 180,90|Move to a window-relative physical pixel. Raw points are explicit user input.|
|Scroll down, right click File, double click 80,120, drag 60,80 to 120,150|Use one command per request.|
|Type hello|Replaces the whole value of a focused, writable UI Automation field after approval.|
|Open notepad then maximize|A bounded sequence of up to four distinct typed commands. Each action needs approval. Stops on an unverified step. Window operations also require window access.|

## Build from source

Use Windows 11 x64 with the Windows .NET Framework 4.8 desktop assemblies, Windows PowerShell or PowerShell 7, and the .NET 8 SDK. Run from the project root. No package restore or Python environment is needed.

~~~powershell
./runtime.ps1
./build.ps1
./run.ps1
~~~

The first script is only needed when the server is absent. It fetches the [official llama.cpp b13435 Windows Vulkan archive](https://github.com/ggml-org/llama.cpp/releases/tag/b13435), checks SHA-256, extracts the server and supporting libraries under lib and removes the zip. The Windows GPU driver supplies Vulkan. No CUDA toolkit is installed. The build calls Roslyn directly. Close the app through its tray menu before rebuilding.

Supply models under models as described in [model notes](docs/models.md). Private state, encrypted settings, notes, activity, test output and temporary files live under cache. Project scripts use local temporary directories. Windows still manages its system runtimes, account encryption, drivers and OS caches.

## Privacy and scope

The default provider is Local. Window and desktop-action grants reset on restart. The explicit listen-on-launch setting persists until disabled. Stop mutes the current session. Hiding the bar via the minus button stops voice. While window sharing is on, the expanded visible bar samples the last active eligible window and keeps its latest distinct frame in RAM. A question or action takes a fresh snapshot. Review exclusions before sharing. Title and process filters and password focus checks cannot detect all sensitive content. Pause capture before visiting private pages. Do not use the assistant to approve payments, enter credentials or operate elevated windows.

Only typed chat and its recent conversational context can use an explicitly configured external provider. The provider selector accepts OpenAI-compatible streaming chat and Anthropic Messages. Use trusted endpoints only. User-controlled text entered into chat may itself contain secrets. The desktop prevents observed content and model answers from executing commands. A model may suggest one of three allowlisted launches. Review every desktop action independently. “Open YouTube” is a direct shortcut. Anyone within earshot can trigger it while listening. It only opens the homepage and accepts no additional URL or search terms.

This is a supervised early release. See [measured results and limits](docs/results.md), [implementation notes](docs/models.md) and [reference selections](docs/selection.md). Original source and artwork are under [Apache 2.0](LICENSE). Weights and third-party binaries are excluded from Git.
