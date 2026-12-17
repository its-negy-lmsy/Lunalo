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
|Open YouTube|The local model resolves a website name to an HTTPS homepage. It also accepts other sites, including explicit public domains.|
|Minimize the tab|Minimizes the previous browser window without closing tabs. Say “restore it” to bring it back.|
|Move your mouse over Save|Locates an accessible control by name or meaning. Approve the target before the pointer moves.|
|What time is it?|Reads the system clock without a model.|
|Remember my dog is called Pepper|Saves an explicit encrypted note. Try “recall dog” after restarting.|
|What is on my screen?|Enable the monitor button and focus a regular app before returning to Lunalo. Only the last active window is used.|
|Where is Save?|With window access, finds a matching accessible control or shows an experimental visual estimate.|
|Open calculator|Explicit requests for supported apps launch directly.|
|Go to the Notifications tab|Finds a navigation control in the active window. If it is nested, Lunalo can select a parent tab and inspect the newly visible controls. Stops after four selections.|
|Click Save|Review the label and highlight once. On approval Lunalo moves the pointer and physically clicks. Move the mouse to take over.|
|Move to 180,90|Move to a window-relative physical pixel. Raw points are explicit user input.|
|Scroll down, right click File, double click 80,120, drag 60,80 to 120,150|Use one command per request.|
|Type hello|Replaces the whole value of a focused, writable UI Automation field after approval.|
|Open notepad then maximize|The local planner can propose up to four distinct steps from typed or spoken requests. Execution stops on an unverified step.|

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

The default provider is Local. Window sharing resets on restart. The silver appearance is the default. Toggle it under Settings → General. The explicit listen-on-launch setting persists until disabled. Stop mutes the current session. Hiding the bar via the minus button stops voice. While window sharing is on, the expanded visible bar samples the last active eligible window and keeps its latest distinct frame in RAM. A question or action takes a fresh snapshot. Review exclusions before sharing. Title and process filters and password focus checks cannot detect all sensitive content. Pause capture before visiting private pages. Do not use the assistant to approve payments, enter credentials or operate elevated windows.

Only typed chat and its recent conversational context can use an explicitly configured external provider. The provider selector accepts OpenAI-compatible streaming chat and Anthropic Messages. Use trusted endpoints only. User-controlled text entered into chat may itself contain secrets. Control labels are untrusted. Only user requests go to the local action planner. The app checks each proposed operation and only opens public-style HTTPS hostnames, without paths or queries. Explicit matching domains and simple matching .com names can open directly. Model guesses about other destinations require approval. Check the hostname carefully. Name matching does not verify site ownership.

Anyone within earshot may trigger voice commands, including website navigation and reversible window changes. Mute before playing untrusted audio. Named navigation can read accessibility labels and bounds locally without screenshots. Tab and tree navigation, scrolling, pointer movement, explicit supported launches and matching window switches work without a separate prompt. Other clicks, typing, pixel targets and uncertain operations still require review. If you switch to a different task, check the target before you approve. Use Ctrl + Alt + X to stop.

This is a supervised early release. See [measured results and limits](docs/results.md), [implementation notes](docs/models.md) and [reference selections](docs/selection.md). Original source and artwork are under [Apache 2.0](LICENSE). Weights and third-party binaries are excluded from Git.
