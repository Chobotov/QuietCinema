# Dependency inventory

This inventory covers the versions in [Directory.Packages.props](../Videoplayer/Directory.Packages.props) and the [npm lockfile](../Videoplayer/QuietCinema.Licensing/package-lock.json). Each NuGet link points to the specific version. The extension has no package installation step.

| Package | Version | Upstream license information |
| --- | --- | --- |
| [Avalonia](https://www.nuget.org/packages/Avalonia/11.3.12) | 11.3.12 | MIT |
| [Avalonia.Themes.Fluent](https://www.nuget.org/packages/Avalonia.Themes.Fluent/11.3.12) | 11.3.12 | MIT |
| [Avalonia.Fonts.Inter](https://www.nuget.org/packages/Avalonia.Fonts.Inter/11.3.12) | 11.3.12 | MIT |
| [Avalonia.Diagnostics](https://www.nuget.org/packages/Avalonia.Diagnostics/11.3.12) | 11.3.12 | MIT |
| [Avalonia.Desktop](https://www.nuget.org/packages/Avalonia.Desktop/11.3.12) | 11.3.12 | MIT |
| [Avalonia.Android](https://www.nuget.org/packages/Avalonia.Android/11.3.12) | 11.3.12 | MIT |
| [Avalonia.Browser](https://www.nuget.org/packages/Avalonia.Browser/11.3.12) | 11.3.12 | MIT |
| [Avalonia.iOS](https://www.nuget.org/packages/Avalonia.iOS/11.3.12) | 11.3.12 | MIT |
| [CommunityToolkit.Mvvm](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.0) | 8.4.0 | MIT |
| [NAudio](https://www.nuget.org/packages/NAudio/2.3.0) | 2.3.0 | MIT |
| [LibVLCSharp](https://www.nuget.org/packages/LibVLCSharp/3.9.6) | 3.9.6 | LGPL v2.1, commercial option described upstream |
| [LibVLCSharp.Avalonia](https://www.nuget.org/packages/LibVLCSharp.Avalonia/3.9.6) | 3.9.6 | LGPL v2.1, commercial option described upstream |
| [VideoLAN.LibVLC.Windows](https://www.nuget.org/packages/VideoLAN.LibVLC.Windows/3.0.23) | 3.0.23 | LGPL-2.1-or-later |
| [VideoLAN.LibVLC.Android](https://www.nuget.org/packages/VideoLAN.LibVLC.Android/3.6.5) | 3.6.5 | LGPL-2.1-or-later |
| [Xamarin.AndroidX.Core.SplashScreen](https://www.nuget.org/packages/Xamarin.AndroidX.Core.SplashScreen/1.0.1.15) | 1.0.1.15 | MIT AND Apache-2.0 |
| [nodemailer](../Videoplayer/QuietCinema.Licensing/package-lock.json) | 10.6.1 | MIT-0 per lockfile |

## Before distributing binaries

- Restore each shipping target and record the actual dependency graph. Run `dotnet list Videoplayer/Videoplayer.Desktop/Videoplayer.Desktop.csproj package --include-transitive` after the desktop build. In the service directory run `npm ls --all` after a clean install.
- Review license texts and notices from the exact artifacts. Check native VLC modules, fonts, platform assets and codec components individually. The table covers package declarations only. Include the required notices and review any obligations regarding component sources, changes and replacement before packaging.
- Verify permission to show the cover image, extension icons, template logos, splash screens and favicon separately. Package declarations alone do not establish artwork rights.
- Record runtime support status and audit the restored graph for known advisories. This list is neither an advisory scan nor a complete software bill of materials.
