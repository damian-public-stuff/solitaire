# Solitaire

[Play online](https://damian-public-stuff.github.io/solitaire/) · [Download for Windows x64](https://github.com/damian-public-stuff/solitaire/releases/latest/download/Solitaire.exe) · [Download the offline HTML game](https://github.com/damian-public-stuff/solitaire/releases/latest/download/Solitaire.html)

![Choose Klondike, FreeCell or Spider](previews/home.jpg)

Pick a game to start or resume it. The question mark beside each game opens its illustrated guide. During play, **?** explains the current board and **Hint** highlights a legal move. Select the Solitaire logo to return to the game choices.

- **Klondike** draws three by default. Right-click the stock, press **1**, or choose **Draw 1** to take just one card this time. Any use of this override moves the hand to separate Draw 1 records, even if you undo it. A short final packet from the normal draw still counts as Draw 3.
- **FreeCell** lets you move a group when there is room to move the cards individually. Every free cell adds room for one card, and every spare empty column doubles that capacity. An empty destination cannot also be used for parking cards.
- **Spider** lets you build down across suits. Only a descending run of the same suit moves as a unit. Fill all columns before dealing the next row. Choose one, two, or four suits in **New deal**.

Drag a card, tap a card and its destination, or double-click for an automatic move. Use **Ctrl+Z** and **Ctrl+Y** for undo and redo, **H** for a hint, **N** for a new deal and **Space** to draw. Decks offers four card backs, large print, four felt colors, and flat or 3D viewing.

The full-screen button requests the entire display and keeps the game menu visible. Use the same button or **Esc** to leave full screen. The game remembers a successful request and tries again when you choose Play or Resume. If Chrome limits a request to the current tab, use **F11** to toggle browser full screen. The Windows app can restore native full screen directly.

## Records and privacy

There is no account or synchronization service. The app keeps a separate in-progress game for each mode. Records are local to each installation, browser profile, and site. The clock starts on the first legal move and pauses on the game chooser, while menus are open, or when the document is hidden.

When a position repeats, on resume, or when you request a hint, the game checks for an exit from the loop. Klondike hints and loop checks use Draw 3 only. If every reachable position is exhausted without finding a way forward, you can undo, keep playing, or record a loss. An inconclusive check never records a loss. Running out of legal moves entirely ends the hand automatically.

Replacing a started hand records an abandonment, breaks the streak, and leaves the win/loss ratio unchanged. Merely switching games preserves the hand. Hints, undos and single-card draws count even after you undo an action. The game chooser and default Klondike scores use only Draw 3 results. Choose **Used Draw 1** in Records to review other deals.

The Records screen shows lifetime, 7-day and 30-day performance, including both fastest results, streaks, averages, and individual deals. Date filters count local calendar days including today. Earlier versions' aggregate records are retained on the original browser and file path, without inventing dated results.

Deal numbers give the one-based lexicographic position of the original shuffle. FreeCell ranks all 52! orders, with suits ordered clubs, diamonds, hearts, spades and ranks ace through king. Spider ranks labeled copies. The CRC-32 checksum of the ordered card IDs is a short reference. Use the full number to replay a shuffle in this game.

- **Windows** stores the current hands and results in `%LOCALAPPDATA%\Solitaire\Solitaire.db` using SQLite. Close the app before copying the database for backup. The single EXE bundles .NET and native libraries and extracts runtime files at launch. It uses the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).
- **Web** runs SQLite in the browser using [sql.js](https://github.com/sql-js/sql.js). The database lives in IndexedDB. A localStorage checkpoint preserves hands and pending results between writes. Clearing site data removes browser records. For offline play, download the HTML file, keep it at a stable location and use the same browser profile.

## Build from source

Use Node.js 22 or later and npm. From the project root, run each command in order.

```sh
npm ci
npm test
npm run build
```

Open `Solitaire.html` directly. The same standalone document goes to `docs/index.html` for GitHub Pages. The development entry point is `index.html` after installing dependencies.

On Windows with the .NET 10 SDK, run `npm run desktop` to build `dist/windows/Solitaire.exe`. Run `dist/windows/Solitaire.exe --smoke-test` from a writable directory for an isolated WebView2 and SQLite check. This writes a uniquely named JSON report and uses disposable game data.

## Author and license

Solitaire is written by [damian-public-stuff](https://github.com/damian-public-stuff) and released under the [MIT License](LICENSE).

The browser build includes the sql.js license. The Windows build includes [notices for its runtime and libraries](desktop/THIRD-PARTY-NOTICES.txt).
