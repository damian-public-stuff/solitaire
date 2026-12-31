# Solitaire

[Play online](https://damian-public-stuff.github.io/solitaire/) · [Download for Windows x64](https://github.com/damian-public-stuff/solitaire/releases/latest/download/Solitaire.exe) · [Download the offline HTML game](https://github.com/damian-public-stuff/solitaire/releases/latest/download/Solitaire.html)

The Windows edition draws the cards directly with C# and GDI+. Download the single EXE and run it without installing a browser runtime or .NET. The web edition is still available as the hosted game or a single offline HTML file. See the [Windows memory measurements](benchmarks/windows/README.md).

![Choose Klondike, FreeCell or Spider](previews/home.jpg)

Pick a game to start or resume it. The question mark beside each game opens its illustrated guide. During play, **?** explains the current board and **Hint** highlights a legal move. Select the Solitaire logo to return to the game choices.

- **Klondike** draws three by default. Right-click the stock, press **1**, or choose **Draw 1** to take just one card this time. Any use of this override moves the hand to separate Draw 1 records, even if you undo it. A short final packet from the normal draw still counts as Draw 3.
- **FreeCell** lets you move a group when there is room to move the cards individually. Every free cell adds room for one card, and every spare empty column doubles that capacity. An empty destination cannot also be used for parking cards.
- **Spider** lets you build down across suits. Only a descending run of the same suit moves as a unit. Fill all columns before dealing the next row. If fewer than ten cards remain on the table, click the stock or press **Space** to deal even with gaps. Choose one, two, or four suits in **New deal**.

Drag a card, tap a card and its destination, or double-click for an automatic move. Use **Ctrl+Z** and **Ctrl+Y** for undo and redo, **H** for a hint, **N** for a new deal and **Space** to draw. Decks offers four card backs, large print, four felt colors, and flat or 3D viewing.

The full-screen button requests the entire display and keeps the game menu visible. Use the same button or **Esc** to leave full screen. The game remembers a successful request and tries again when you choose Play or Resume. If Chrome limits a request to the current tab, use **F11** to toggle browser full screen. The Windows app can restore native full screen directly.

## Records and privacy

There is no account or synchronization service. The app keeps a separate in-progress game for each mode. Records are local to each installation, browser profile, and site. The clock starts on the first legal move and pauses on the game chooser, while menus are open, or when the document is hidden.

When a position repeats, on resume, or when you request a hint, the game checks for an exit from the loop. Klondike hints and loop checks use Draw 3 only. If every reachable position is exhausted without finding a way forward, you can undo, keep playing, or record a loss. An inconclusive check never records a loss. Running out of legal moves entirely ends the hand automatically.

Replacing a started hand records an abandonment, breaks the streak, and leaves the win/loss ratio unchanged. Merely switching games preserves the hand. Hints, undos and single-card draws count even after you undo an action. The game chooser and default Klondike scores use only Draw 3 results. Choose **Used Draw 1** in Records to review other deals.

The Records screen shows lifetime, 7-day and 30-day performance, including both fastest results, streaks, averages, and individual deals. Date filters count local calendar days including today. Earlier versions' aggregate records are retained on the original browser and file path, without inventing dated results.

Deal numbers give the one-based lexicographic position of the original shuffle. FreeCell ranks all 52! orders, with suits ordered clubs, diamonds, hearts, spades and ranks ace through king. Spider ranks labeled copies. The CRC-32 checksum of the ordered card IDs is a short reference. Use the full number to replay a shuffle in this game.

- **Windows** uses the existing SQLite database at `%LOCALAPPDATA%\Solitaire\Solitaire.db`. Close the old app before replacing the EXE. On first upgrade the native app creates a backup named `Solitaire.db.pre-native`. Appearance preferences start fresh in `appearance.json`. The EXE includes .NET, SQLite and the artwork. The .NET host extracts the bundled runtime into its per-user cache on first launch. This cache is separate from saved games.
- **Web** runs SQLite in the browser using [sql.js](https://github.com/sql-js/sql.js). The database lives in IndexedDB. A localStorage checkpoint preserves hands and pending results between writes. Clearing site data removes browser records. For offline play, download the HTML file, keep it at a stable location and use the same browser profile.

## Build from source

For the Windows build, install the .NET 10 SDK on Windows and run this from the project root.

```sh
dotnet publish desktop -c Release -o dist/windows
```

The output is `dist/windows/Solitaire.exe`. The included `desktop/Art.zip` contains the original card faces, backs, and icons rasterized for the Windows renderer. Building Windows does not require Node.js. To regenerate the artwork after a design change, run `npm ci` and then `npm run build` inside `desktop/artwork`.

For the browser build, use Node.js 22 or later and npm. From the project root run the following.

```sh
npm ci
npm test
npm run build
```

Open `Solitaire.html` directly. The same standalone document goes to `docs/index.html` for GitHub Pages. The development entry point is `index.html` after installing dependencies.

## Verify the Windows build

Run `Solitaire.exe --smoke-test` from a fresh, writable folder for an isolated native UI, maximum Spider deal, full-screen and SQLite check. The test creates a disposable profile and writes `result.json` in that folder. See [the benchmark guide](benchmarks/windows/README.md) for the longer workload.

To compare the native engine with the browser implementation, run these commands with Node.js and .NET installed. The fixtures are generated from the current web rules and include full games, partial hands, saved history, action sets and large deal numbers.

```sh
node tests/native/fixtures.js native-fixtures.json
dotnet run --project tests/native/NativeChecks.csproj -- native-fixtures.json
```

## Author and license

Solitaire is written by [damian-public-stuff](https://github.com/damian-public-stuff) and released under the [MIT License](LICENSE).

The browser build includes the sql.js license. The Windows build includes [notices for its runtime and libraries](desktop/THIRD-PARTY-NOTICES.txt).
