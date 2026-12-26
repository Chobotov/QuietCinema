# QuietCinema

QuietCinema makes the gap between a whispered line and a loud action scene smaller. It measures the signal level, adjusts gain gradually and caps peaks. Audio stays on the playback device. The algorithm responds to signal energy and does not identify speech.

## Three parts of the project

| Component | Purpose | Where to start |
| --- | --- | --- |
| [Windows player](Videoplayer/Videoplayer.Desktop/) | Avalonia UI, LibVLC playback, stereo PCM processing and WASAPI output | [Audio callback](Videoplayer/Videoplayer/Views/MainView.axaml.cs) |
| [Chromium extension](Videoplayer/DevBrowserExtension/) | One selected tab, live before/after graphs, Free and Pro settings | [AudioWorklet](Videoplayer/DevBrowserExtension/balance-processor.js) |
| [Pro licensing service](Videoplayer/QuietCinema.Licensing/) | Payment notifications, SQLite order records, email delivery and key validation | [HTTP service](Videoplayer/QuietCinema.Licensing/server.mjs) |

The desktop entry point selects Windows audio and cursor APIs. The Android, iOS and WebAssembly projects are experimental. The browser extension runs independently of the WebAssembly project. The licensing service supports the extension. Desktop playback and Free mode do not require a server installation.

## Explore the design

1. Follow the [audio signal](docs/AUDIO_PROCESSING.md) to see how stereo gain, response time and peak limits interact.
2. Trace a [purchase and a retry](docs/ARCHITECTURE.md) from the webhook to the cached Pro status.
3. Review the [security boundaries](docs/SECURITY.md) and [dependency inventory](docs/DEPENDENCIES.md).
4. See [verification instructions](docs/BUILDING.md) and the [release checklist](docs/RELEASE_CHECKLIST.md).

## Local verification for authorized maintainers

From the repository root with Node.js 24, run the offline test suite. It uses a simulated AudioWorklet, in-memory SQLite, loopback HTTP and a fake mail sender. No payment, mail credentials or installation step is required.

```sh
node --test Videoplayer/DevBrowserExtension/tests/audio-settings.test.cjs Videoplayer/DevBrowserExtension/tests/balance-processor.test.cjs Videoplayer/QuietCinema.Licensing/server.test.mjs
```

## Rights

Copyright (c) 2026 Chebotov Nikita/Chobotov. All rights reserved.

This project is presented for demonstration. The [proprietary terms](LICENSE) apply to the original QuietCinema code, including the licensing service. This repository does not grant an open-source license. Third-party components retain their own terms.
