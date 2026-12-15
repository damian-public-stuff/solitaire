using System.Diagnostics;
using System.Text.Json;

namespace SolitaireDesktop;

internal sealed partial class MainForm
{
    // The caller creates an isolated database and an offscreen form before invoking this.
    internal async Task Exercise(bool longRun, string reportDirectory)
    {
        Directory.CreateDirectory(reportDirectory);
        string progressPath = Path.Combine(reportDirectory, "progress.jsonl");
        int round = 0, count = 0, hands = 0, hints = 0, undo = 0, redo = 0, screens = 0;
        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        void Log(string kind, object value)
        {
            var row = new { utc_ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), kind, round, count, hands, hints, undo, redo, screens, value };
            File.AppendAllText(progressPath, JsonSerializer.Serialize(row) + Environment.NewLine);
        }
        void Sample(string kind)
        {
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            Log(kind, new { managed = GC.GetTotalMemory(false), handles = process.HandleCount, cache = ImageCount });
        }
        void ClosePanel()
        {
            if (panel != null) Dismiss();
        }
        void Draw()
        {
            Refresh();
            Check(game.Persistent, "Session persistence failed.");
        }
        void Frame(string name)
        {
            if (longRun) CaptureFrame(Path.Combine(reportDirectory, name + ".png"));
        }
        async Task Collect(string kind)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            await Task.Delay(1200);
            Sample(kind);
        }

        await Task.Delay(500);
        Sample("initial");
        Home();
        Draw();
        Check(home, "Home screen did not open.");
        Frame("lobby");
        Choose("klondike");
        ClosePanel();
        Draw();
        Check(!home && game.State.Mode == "klondike", "Klondike did not open.");
        Frame("klondike");
        if (!longRun)
        {
            int before = game.Count;
            Check(Act(new Move("draw", Count: 3)), "Smoke draw failed.");
            Draw();
            Check(game.Count == before + 1, "Smoke draw did not advance.");
            History(false);
            Draw();
            Check(game.Count == before, "Smoke undo failed.");
            History(true);
            Draw();
            Check(game.Count == before + 1, "Smoke redo failed.");
            string resetNumber = game.State.Number;
            Deal(game.State.Suits, resetNumber);
            Draw();
            Check(game.Count == 0 && game.State.Number == resetNumber, "Smoke reset failed.");
            void Pointer(PointF p,PointF? end=null)
            {
                MouseEventArgs At(PointF point) => new(MouseButtons.Left,1,(int)point.X,(int)point.Y,0);
                OnMouseDown(At(p));
                if(end.HasValue)OnMouseMove(At(end.Value));
                OnMouseUp(At(end??p));
                Draw();
            }
            PointF Top(string name) => Center(pieces.Last(p=>p.Spot.Pile==name).Bounds);
            Pointer(Top("t5"));
            Pointer(Top("t1"));
            Check(game.State.Tableau[1][^1].Rank==12 && game.Count==1,"Tap-to-move failed.");
            Pointer(Top("t3"), Top("f0"));
            Check(game.State.Foundations[0].Count==1 && game.Count==2,"Drag to foundation failed.");
            Open("number"); Draw();
            numberBox.Text="0";Command("submit");
            Check(panel=="number" && game.Count==2,"Invalid deal accepted.");
            numberBox.Text=resetNumber;Command("submit");Draw();
            Check(panel==null && game.Count==0,"Numbered deal did not restart.");
            Pointer(Center(draw1));
            Check(game.Assisted && game.State.Waste.Count==1,"Single draw override failed.");
            ClickSound(false);
            Home();Draw();Choose("klondike");
            Check(game.Count==1 && game.Assisted,"Hand did not resume.");
        }
        foreach (string mode in new[] { "freecell", "spider" })
        {
            ClosePanel();
            Choose(mode);
            Draw();
            Check(game.State.Mode == mode && !home, "Mode selection failed: " + mode);
            Frame(mode);
        }
        if (!longRun)
        {
            Open("deal"); Command("suits:4"); Open("number"); Draw();
            string lastDeal = Rules.Total("spider");
            Check(numberBox.MaxLength > lastDeal.Length, "Spider number input is too short.");
            numberBox.Text = lastDeal + "0"; Command("submit");
            Check(panel == "number", "An out-of-range Spider number was accepted.");
            numberBox.Text = lastDeal; Command("submit"); Draw();
            Check(panel == null && game.State.Number == lastDeal && game.State.Suits == 4,
                "The highest Spider deal did not replay exactly.");
        }
        ClosePanel();
        bool priorFullScreen = fullScreen;
        ToggleFullScreen();
        Check(fullScreen != priorFullScreen, "Fullscreen did not toggle.");
        ToggleFullScreen();
        Check(fullScreen == priorFullScreen, "Fullscreen did not restore.");
        Open("records");
        Draw();
        Check(panel == "records", "Records panel did not open.");
        Frame("records");
        ClosePanel();
        Open("help");
        Draw();
        Check(panel == "help", "Help panel did not open.");
        Frame("help");
        ClosePanel();
        game.Save();
        string savedKey = Rules.Key(game.State);
        int savedCount = game.Count;
        using (var reloaded = new GameSession(dbPath))
        {
            Check(reloaded.Persistent && Rules.Key(reloaded.State) == savedKey && reloaded.Count == savedCount,
                "Saved snapshot did not reload.");
        }
        Sample("smoke_pass");
        if (!longRun) return;

        string[] candidates = [
            Path.Combine(reportDirectory, "hands.json"),
            Path.Combine(Environment.CurrentDirectory, "tests", "memory", "hands.json"),
            Path.Combine(Environment.CurrentDirectory, "dist", "memory-review", "hands.json"),
            Path.Combine(AppContext.BaseDirectory, "hands.json")
        ];
        string handPath = candidates.FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("Memory workload hands.json not found.");
        using var document = JsonDocument.Parse(File.ReadAllText(handPath));
        var deals = document.RootElement.EnumerateArray().Select(e => e.Clone()).ToArray();
        Check(deals.Length == 5 && deals.Sum(d => d.GetProperty("actions").GetArrayLength()) == 214, "Unexpected memory workload.");
        for (round = 1; round <= 12; round++)
        {
            ClosePanel();
            Open("decks");
            ChangeDeck((round - 1) % 4);
            ClosePanel();
            Draw();
            await Task.Delay(260);
            int roundHints = 0, roundHistory = 0;
            foreach (var item in deals)
            {
                string mode = item.GetProperty("mode").GetString() ?? throw new InvalidDataException("Missing mode.");
                string number = item.GetProperty("number").GetString() ?? throw new InvalidDataException("Missing deal number.");
                string expected = item.GetProperty("expect").GetString() ?? throw new InvalidDataException("Missing expected outcome.");
                ClosePanel();
                Choose(mode);
                Deal(1, number);
                Draw();
                Check(game.State.Mode == mode && game.State.Number == number && game.Count == 0, "Deal failed.");
                await Task.Delay(620);
                int step = 0;
                foreach (var action in item.GetProperty("actions").EnumerateArray())
                {
                    if (step == 1 && roundHints < 3 && expected == "won")
                    {
                        ClosePanel();
                        Hint();
                        hints++; roundHints++;
                        Draw();
                        await Task.Delay(200);
                    }
                    ClosePanel();
                    var move = new Move(action.GetProperty("type").GetString() ?? "",
                        action.TryGetProperty("from", out var from) ? from.GetString() : null,
                        action.TryGetProperty("to", out var to) ? to.GetString() : null,
                        action.TryGetProperty("count", out var amount) ? amount.GetInt32() : 0);
                    int previous = game.Count;
                    Check(Act(move), "Workload move failed: " + mode + " step " + step);
                    Draw();
                    Check(game.Count == previous + 1, "Workload move did not advance.");
                    count++; step++;
                    if (step == 11 && roundHistory < 3)
                    {
                        ClosePanel();
                        History(false); Draw();
                        Check(game.Count == previous, "Workload undo failed.");
                        undo++;
                        await Task.Delay(160);
                        History(true); Draw();
                        Check(game.Count == previous + 1, "Workload redo failed.");
                        redo++; roundHistory++;
                    }
                    await Task.Delay(95);
                }
                Check(game.Result == expected, "Unexpected outcome in " + mode + ": " + game.Result);
                hands++;
                await Task.Delay(350);
                Sample("hand");
                ClosePanel();
                Open("records");
                RecordPeriod(7); Draw();
                RecordPeriod(30); Draw();
                if (round == 1 && hands == 5) Frame("trends");
                ClosePanel();
                Home();
                screens++;
                Draw();
                await Task.Delay(190);
            }
            Check(roundHints == 3 && roundHistory == 3, "Workload did not exercise hints and history three times.");
            foreach (string mode in new[] { "freecell", "spider", "klondike" })
            {
                ClosePanel(); Choose(mode); Deal(1, mode == "klondike" ? deals[0].GetProperty("number").GetString() : "1"); Draw();
            }
            Home(); Draw();
            await Task.Delay(2750);
            Sample("settled");
            if (round == 4) await Collect("warm_gc");
        }
        round = 12;
        await Task.Delay(15000); Sample("idle15");
        await Task.Delay(15000); Sample("idle30");
        await Collect("final_gc");
        await Task.Delay(3000);
        Sample("final");
    }
}
