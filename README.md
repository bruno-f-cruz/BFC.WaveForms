# BFC.WaveForms

.NET bindings and Bonsai operators for Digilent WaveForms devices (Analog Discovery 2/3, ADP3450, Digital Discovery, ...).

- **WaveForms.Net**: .NET wrapper for the WaveForms SDK (`dwf`), targeting `netstandard2.0` and `net8.0`.
- **BFC.WaveForms**: Bonsai operators built on WaveForms.Net (in progress).

> **Unofficial project.** This project is not affiliated with, endorsed by, or supported by Digilent.
> Please don't contact Digilent about it; report issues on this repository instead.
> "Digilent", "WaveForms" and "Analog Discovery" are trademarks of their respective owners.

## Requirements

Digilent WaveForms must be installed. It provides
the `dwf` runtime and the USB drivers. These packages do not redistribute any Digilent binaries.
Bindings are currently generated from WaveForms 3.25.1.

## Regenerating the bindings

The raw P/Invoke layer (`src/WaveForms.Net/Interop/NativeMethods.g.cs`) is generated from the SDK header `dwf.h`
with [ClangSharpPInvokeGenerator](https://github.com/dotnet/ClangSharp), which uses libclang to parse the header.

```powershell
./codegen/Generate-Bindings.ps1                      # uses the installed SDK header
./codegen/Generate-Bindings.ps1 -HeaderPath <dwf.h>  # or a specific header
./codegen/Generate-Bindings.ps1 -RefreshObsoleteList # also rebuild codegen/obsolete.txt
```

Requires the .NET 10 SDK (the generator is pinned in `codegen/.config/dotnet-tools.json`). Commit the
regenerated file, then build and run the tests.

## License

MIT. See [LICENSE](LICENSE).
