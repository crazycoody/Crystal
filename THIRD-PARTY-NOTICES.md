# Third-party notices

The component licences in [LICENSE](LICENSE) apply to original Crystal material.
They do not relicense third-party dependencies or assets.

This repository includes or references third-party software, including binaries
under `Components/` and packages declared in project files. Examples include
SlimDX, Squish, Ionic.Zlib, Microsoft Visual Basic PowerPacks, WebView2, NAudio
and log4net. This list is not a complete dependency or licence audit.

Retain upstream copyright and licence notices and include the notices and
licence texts required for the versions you redistribute. Check dependency
licence compatibility, including for the GPL-covered server; this document
does not grant exceptions or establish that every bundled binary is compatible.

Game artwork, sounds, maps, logos and other third-party content are not licensed
under MIT or GPL merely because they are included in, or used with, Crystal.
Obtain the permissions required for the content you redistribute.

## Crystal portable client

The net8.0 target in Client uses [Avalonia](https://github.com/AvaloniaUI/Avalonia) and
[SkiaSharp](https://github.com/mono/SkiaSharp), including their native runtime
dependencies, and publishes a self-contained .NET 8 runtime. Check the NuGet
package licences and third-party notices before redistributing a build.
The separate MacWorld process uses the GPL-3.0-only server. See
[the local server notes](Tests/MacWorld/README.md). No Jev or client artwork
is bundled. Previews, databases and libraries are read at runtime from local files.
