# Windows memory measurements

## v1.0.4 · WebView2 baseline

[Download the offline report](v1.0.4/Solitaire-memory-report.html) or [get the measurements and test harnesses](v1.0.4/measurements.zip). Open the HTML file in a browser to see the charts.

The 20 launch tests used the published executable. The sustained test drove the compiled game assembly from the same build through 60 hands and 2,568 moves using isolated profiles. This is an accelerated workload, not a two-hour elapsed-time soak. The archive also includes paired rendering comparisons and a small C# drawing prototype. That prototype did not implement a full game.

Compare private resident memory (USS), private commit and working set separately. Working sets may include shared pages. Results depend on the machine, display size, graphics driver and timing. These are local measurements on Windows x64 with synthetic games.
