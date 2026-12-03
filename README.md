# BFC.WaveForms

.NET bindings and Bonsai operators for Digilent WaveForms devices (Analog Discovery 2/3, Analog Discovery Pro,
Digital Discovery, ...).

| Package | Target | Contents |
|---|---|---|
| **WaveForms.Net** | `netstandard2.0`, `net8.0` | .NET wrapper for the WaveForms SDK (`dwf`). No Bonsai or OpenCV dependency. |
| **BFC.WaveForms** | `net472`, `net8.0` | Bonsai operators built on WaveForms.Net. |
| **BFC.WaveForms.Design** | `net472` | Bonsai visualizers and interactive panels (Dear ImGui / ImPlot). |

> **Unofficial project.** This project is not affiliated with, endorsed by, or supported by Digilent.
> Please don't contact Digilent about it; report issues on this repository instead.
> "Digilent", "WaveForms" and "Analog Discovery" are trademarks of their respective owners.

## Requirements

Digilent WaveForms 3.x must be installed. It provides the `dwf` runtime and the USB drivers. These packages do not
redistribute any Digilent binaries. Bindings are generated from, and tested with, WaveForms 3.25.1.

Nothing is loaded until a device is used, so workflows and code using these packages build, open and can be
edited on machines without WaveForms. Using a device without WaveForms installed fails with a message saying so.

## Bonsai operators

Every operator has a `SerialNumber` property (pick from the connected devices; empty selects the first device).
Operators with the same serial number share one opened device, so a workflow can use several devices at once.

| Operator | Kind | Description |
|---|---|---|
| `AnalogInput` | Source | Acquires `AnalogInputFrame`s: `Data` is a `Mat` with one row per channel. `Continuous` mode streams samples (each frame holds the next `BufferLength` samples); `Triggered` mode captures one buffer per trigger. Samples in volts or raw 16-bit. |
| `OscilloscopeVisualizer` (in `BFC.WaveForms.Design`) | Sink | Shows `AnalogInputFrame`s on an oscilloscope-style display, or `DigitalInputFrame`s as one lane per pin like a logic analyzer (graticule, per-channel traces, time base, display trigger, cursors, measurements) and passes them through. Settings are properties and can also be changed in the visualizer. The optional second input is a software trigger, used when `TriggerType` is `Software`. |
| `DigitalInput` | Source | Acquires `DigitalInputFrame`s from the logic analyzer, like `AnalogInput`: `Data` is a one-row `Mat` of 32-bit integers, one per sample, where bit N is DIO N. `Continuous` mode streams; `Triggered` mode captures one buffer per trigger, optionally on a pin pattern (low / high / rising / falling masks) with pre-trigger samples. |
| `DigitalChanges` | Transform | Reduces `DigitalInputFrame`s to the samples where a pin changed: emits an `IList<DigitalChange>` per frame (skipping frames without changes), each with the sample `Timestamp` and a `bool[] Pins`. Remembers the last sample across frames. |
| `DigitalOutput` | Sink | Drives all output pins of the device from an `int` (bit N is DIO N) or from a `Mat` with one element per pin (non-zero is high). |
| `AnalogOutputFunctionGenerator` | Source | Generates a waveform (with optional AM and FM) on an analog output channel while the workflow runs; properties apply live. |
| `AnalogOutput` | Sink | Plays each `double[]` or `Mat` as one period of a waveform repeated at `Frequency`. |
| `DigitalOutputPatternGenerator` | Source | Pulse train, repeating bit pattern or random bits on one pin while the workflow runs. |
| `DigitalSpi` | Combinator | SPI master: one `SpiResult` (request, response, `TimedOut`) per request, in order. |
| `DigitalI2c` | Combinator | I2C master: one `I2cResult` (request, data, `Acknowledged`, `TimedOut`) per `I2cTransfer`. |
| `DigitalUart` | Combinator | UART: transmits input `byte[]`, emits received bytes. |
| `DigitalCan` | Combinator | CAN: transmits input `CanFrame`, emits received frames. |
| `TriggerDevice` | Sink | Software trigger for instruments whose trigger source is `PC`. |

**Timing.** The WaveForms SDK has no callbacks, so the operators poll the device. In `Continuous` mode the device
clocks the samples: the poll interval only affects latency. Each frame carries `SampleIndex` (counting lost samples),
`Frequency` and `StartTime`, so the time of sample *i* is `StartTime + (SampleIndex + i) / Frequency`. `StartTime`
comes from the device: newer devices (Analog Discovery 3, ADP3000, Digital Discovery) report a device counter, the
Analog Discovery 2 reports host time.

**Metadata.** Each frame has a `Metadata` object holding the settings the device actually applied: `SerialNumber`, `SampleFormat`, `Frequency`, and the `Channels`, `Ranges`, `Offsets` and `RawScales` of each row. Raw samples convert to volts as `raw * RawScales[row] + Offsets[row]`. `GetTimestamps()` returns the device time of every sample in the frame.

**Data loss.** If the PC falls behind, `Lost` and `Corrupted` report the affected samples on the next frame. Set
`ThrowOnDataLoss` to raise an error instead.

See [`samples/`](samples) for example workflows.

## Using WaveForms.Net directly

```csharp
using WaveForms.Net;

using var device = DwfDevice.Open();               // or DwfDevice.Open("SN:...")
var analogIn = device.AnalogIn!;                    // null if the device has no AnalogIn
analogIn.Frequency = 100_000;
analogIn.AcquisitionMode = AcquisitionMode.Record;
analogIn.Channels[0].Range = 5;

var reader = new AnalogInReader<double[][], double>(analogIn, new[] { 0, 1 }, 1000, ArrayFrameAllocator.Instance);
reader.Start();
while (reader.TryRead(out var frame, out var info))
{
    // frame[channel][sample], info.SampleIndex, info.Lost ...
}
```

The reader writes samples directly into memory supplied by an `IFrameAllocator`, which is how `BFC.WaveForms` fills
`Mat` frames without copies. Device limits come from the device (`analogIn.Capabilities`, `device.DigitalIO.PinCount`).
Functions without a managed wrapper yet are available in `WaveForms.Net.Interop.NativeMethods`.

## Tests

```powershell
dotnet test
```

Tests that need WaveForms or a device are skipped when they are missing. The loopback tests also need wiring on an
Analog Discovery 2/3 (W1 to 1+, 1- to GND, DIO 0 to DIO 1) and `WAVEFORMS_LOOPBACK=1`.

## Regenerating the bindings

The raw P/Invoke layer (`src/WaveForms.Net/Interop/NativeMethods.g.cs`) is generated from the SDK header `dwf.h`
with ClangSharpPInvokeGenerator, a tool from the [ClangSharp](https://github.com/dotnet/ClangSharp) project that
parses the header with libclang.

```powershell
./codegen/Generate-Bindings.ps1                      # uses the installed SDK header
./codegen/Generate-Bindings.ps1 -HeaderPath <dwf.h>  # or a specific header
./codegen/Generate-Bindings.ps1 -RefreshObsoleteList # also rebuild codegen/obsolete.txt
```

Requires the .NET 10 SDK (the generator is pinned in `codegen/.config/dotnet-tools.json`). Commit the regenerated
file, then build and run the tests: `EnumDriftTests` fails if a constant used by the managed enums changed.

## License

MIT. See [LICENSE](LICENSE).
