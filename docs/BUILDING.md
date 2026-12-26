# Verification for authorized maintainers

Run commands from the repository root unless a directory is specified. The test service imports extension modules through relative paths. Preserve both sibling directories under `Videoplayer/`.

## JavaScript and licensing

Use Node.js 24 for local verification. The service declares Node.js 22.13 or newer for built-in SQLite. The workflow exercises the 22.x and 24.x lines.

```sh
node --experimental-test-coverage --test Videoplayer/DevBrowserExtension/tests/audio-settings.test.cjs Videoplayer/DevBrowserExtension/tests/balance-processor.test.cjs Videoplayer/QuietCinema.Licensing/server.test.mjs
```

All cases should pass with no external credentials. Coverage describes the modules loaded by these tests. The browser UI, real capture, SMTP adapter and deployment still need separate checks.

To check the mail dependency in an environment with registry access, run the following in [the service directory](../Videoplayer/QuietCinema.Licensing/).

```sh
npm ci --ignore-scripts --no-audit --no-fund
node --input-type=module -e "import 'nodemailer'"
node --check start.mjs
```

For isolated integration work, use the [configuration template](../Videoplayer/QuietCinema.Licensing/.env.example) with private test values, a disposable database and a mail sink supporting TLS. The template is intentionally incomplete. The [operator notes in Russian](../Videoplayer/QuietCinema.Licensing/README.md) cover configuration. The Ubuntu installer modifies a host and is outside this verification flow.

## Windows player

The desktop and shared projects currently target net8.0. Use an isolated Windows build environment with the .NET 8 SDK to reproduce this revision. [.NET 8 support ended on 10 November 2026](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core). Plan a supported runtime migration and repeat playback checks before shipping a new binary.

```powershell
dotnet build Videoplayer/Videoplayer.Desktop/Videoplayer.Desktop.csproj -c Release
dotnet run --project Videoplayer/Videoplayer.Desktop/Videoplayer.Desktop.csproj -c Release --no-build
```

Building the desktop project avoids the mobile and WebAssembly workload requirements of the full solution. Open a local clip and compare playback with smart audio enabled and disabled. Check seeking, volume, fullscreen controls, channel balance and sync on the same device.

## Browser extension

Use a fresh browser profile with no saved Pro status. In Chrome 116+ or a compatible desktop Edge build, enable developer mode on the extensions page and load `Videoplayer/DevBrowserExtension` unpacked. Open a regular media tab, turn capture on, observe both graphs, close the popup and switch capture to another tab. Turn it off and confirm normal audio returns. See the [Russian guide](../Videoplayer/DevBrowserExtension/README.md).

For a Pro integration test, use a separate staging configuration for both the API URL and the matching host permission. Never submit trial purchases or test keys to a live service.
