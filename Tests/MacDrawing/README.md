# Portable client drawing tests

From the Crystal repository root on macOS with .NET 8, run

```sh
dotnet build Tests/MacDrawing -c Release -p:UsedAvaloniaProducts=
dotnet Tests/MacDrawing/bin/Release/net8.0/MacDrawing.dll
```

The tests reference the portable client. They check BGRA texture memory, premultiplied alpha, row pitch, gradients, paths, clipping, text alignment, wrapping, and Chinese font fallback. They also instantiate the original login and character selection scenes in an empty directory, verify menu hit testing, try password-first login input, and exercise character and class selection. No network, game assets or open window are needed.

Pass `--preview /path/to/output` to the DLL to save PNGs of its scene frames with test data. Avalonia input controls render in a separate window layer and are omitted from these frame captures.

A successful run prints `PASS MacDrawing` with the resolved typefaces and sample glyph size. The drawing layer targets English and Chinese. Shop totals honor right alignment while keeping numeric digits in reading order. It does not implement a full bidirectional text layout engine. Font metrics depend on installed fonts and may differ from Windows GDI.
