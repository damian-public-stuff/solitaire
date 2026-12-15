# Windows memory measurements

## v2.0.0 · Native Windows

[Open the report file](v2.0.0/report.html) or [download the measurements](v2.0.0/measurements.zip). Download the HTML and open it locally for interactive details. The ZIP includes the executable's SHA-256, sampled memory counters, launch receipts, game outcomes and milestones. It excludes the SQLite profiles and computer-specific paths.

All 20 launch checks and the 60-hand test passed. The release used 87.8% less median private resident memory than the v1.0.4 measurement. Windows reported no children or survivors. The complete working set, which includes shared pages, exceeded 100 MB.

| Measurement | Median during play | Highest sample |
| --- | ---: | ---: |
| Private resident RAM | 45.0 MB | 55.9 MB |
| Private commit | 49.5 MB | 60.5 MB |
| Total working set | 113.0 MB | 124.4 MB |

[Native game chooser](v2.0.0/lobby.png) · [Native Klondike table](v2.0.0/klondike.png)

The release is a self-contained Windows x64 executable. It uses Windows Forms and GDI+ for drawing, the C# engine for all game rules, and SQLite for hands and records. Its first launch lets the .NET host populate a per-user cache from the EXE. That cache uses disk space and does not need to be distributed with the EXE.

Two development runs show the effect of packaging and allocation changes. Neither is the final release measurement.

| Stage | Report | Samples |
| --- | --- | --- |
| First native build, with managed assemblies loaded from the compressed bundle | [Report](experiments/first-native/report.html) | [ZIP](experiments/first-native/measurements.zip) |
| Runtime cached on disk, Windows NLS, leaner finish checks, expanded UI smoke checks | [Report](experiments/cached-runtime/report.html) | [ZIP](experiments/cached-runtime/measurements.zip) |

The runs differed in more than one setting, so the change cannot be attributed to a single switch. Some development runs overlapped in separate processes. Do not compare their elapsed times as CPU benchmarks.

## v1.0.4 · WebView2 baseline

[Download the offline report](v1.0.4/Solitaire-memory-report.html) or [get the measurements and test harnesses](v1.0.4/measurements.zip). Open the HTML file in a browser to see the charts.

The 20 launch tests used the published executable. The sustained test drove the compiled game assembly from the same build through 60 hands and 2,568 moves using isolated profiles. This is an accelerated workload, not a two-hour elapsed-time soak. The archive also includes paired rendering comparisons and a small C# drawing prototype. That prototype did not implement a full game.

Compare private resident memory (USS), private commit and working set separately. Working sets may include shared pages. Results depend on the machine, display size, graphics driver and timing. These are local measurements on Windows x64 with synthetic games.

## Repeat the native test

On Windows, use Python 3.11 or later with psutil and the .NET 10 SDK. Run the commands below from the repository root with a fresh output directory. If using the downloaded EXE, skip the publish command and substitute the path to the download.

```powershell
dotnet publish desktop -c Release -o dist/windows
python -m pip install psutil==7.2.2
python tests/memory/monitor.py --exe dist/windows/Solitaire.exe --out dist/measurement
python tests/memory/report.py dist/measurement
python tests/memory/archive.py dist/measurement dist/shareable dist/windows/Solitaire.exe
```

The monitor launches the exact EXE 20 times with `--smoke-test`, then once with `--memory-test`. All runs use test-only folders. The smoke test checks input, stock draws, undo/redo, numbered deals, mode switching, full screen and reopening the SQLite snapshot. The monitor observes the process tree and checks for survivors after exit.

The sustained run repeats [five deterministic deals](../../tests/memory/hands.json) twelve times. Each round exercises all three games, includes three wins and two losses, cycles through the four deck styles across rounds, and uses records, hints and undo/redo. It returns to the same chooser layout at the end of each round. The run is accelerated and offscreen at 1280 × 820. It does not model prolonged idle time, a large full-screen display or years of saved history.

The report uses decimal MB for the 100 MB target, with binary MiB alongside it. Sampled peaks can miss very short spikes. The comparison to v1.0.4 is an approximate comparison of the same workload, since the old sustained run used a measurement host and its USS sampler began about a minute after launch.
