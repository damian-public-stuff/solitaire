using System.Drawing;
using System.Globalization;

namespace SolitaireDesktop;

internal sealed partial class MainForm
{
    private string recordMode = "klondike", recordVariant = "standard";
    private int recordDays, recordLimit = 12, recordExpanded = -1;
    private Summary? recordSummary;

    private void ResetRecords()
    {
        recordMode = game.State.Mode; recordVariant = recordMode == "klondike" ? "standard" : "all";
        recordDays = 0; recordLimit = 12; recordExpanded = -1; recordSummary = null;
    }

    private void RecordPeriod(int days)
    {
        if (days is not (0 or 7 or 30)) return;
        recordDays = days; recordLimit = 12; recordExpanded = -1; recordSummary = null; panelScroll = 0; Invalidate();
    }

    private bool RecordCommand(string key)
    {
        if (!key.StartsWith("rec:", StringComparison.Ordinal)) return false;
        var part = key[4..];
        if (part.StartsWith("mode:", StringComparison.Ordinal))
        {
            var mode = part[5..];
            if (mode is "klondike" or "freecell" or "spider") { recordMode = mode; recordVariant = mode == "klondike" ? "standard" : "all"; recordLimit = 12; recordExpanded = -1; recordSummary = null; panelScroll = 0; }
        }
        else if (part.StartsWith("days:", StringComparison.Ordinal) && int.TryParse(part[5..], out int days)) RecordPeriod(days);
        else if (part.StartsWith("variant:", StringComparison.Ordinal))
        {
            var variant = part[8..];
            bool valid = recordMode switch { "klondike" => variant is "standard" or "override", "spider" => variant is "all" or "1" or "2" or "4", _ => false };
            if (valid) { recordVariant = variant; recordLimit = 12; recordExpanded = -1; recordSummary = null; panelScroll = 0; }
        }
        else if (part == "more") recordLimit += 12;
        else if (part.StartsWith("row:", StringComparison.Ordinal) && int.TryParse(part[4..], out int row)) recordExpanded = recordExpanded == row ? -1 : row;
        else if (part.StartsWith("replay:", StringComparison.Ordinal) && int.TryParse(part[7..], out int replay) && recordSummary is not null && replay >= 0 && replay < recordSummary.Rows.Count) AskReplay(recordSummary.Rows[replay]);
        else if (part.StartsWith("copy:", StringComparison.Ordinal) && int.TryParse(part[5..], out int copy) && recordSummary is not null && copy >= 0 && copy < recordSummary.Rows.Count) CopyNumber(recordSummary.Rows[copy].Number);
        Invalidate(); return true;
    }

    private void DrawRecords(float x, float y, float w)
    {
        float top = y;
        var info = recordSummary ??= Trends.Summarize(game.Events, recordMode, recordVariant, recordDays);
        bool lifetime = recordDays == 0 && (recordVariant is "all" or "standard");
        var legacy = game.Stats(recordMode);
        int wins = lifetime ? legacy.Wins : info.Wins, losses = lifetime ? legacy.Losses : info.Losses;
        Color tile = Color.FromArgb(32, 68, 55), selected = Color.FromArgb(54, 98, 75), lossColor = Color.FromArgb(183, 115, 100);
        void Button(string label, string key, float bx, float by, float bw, bool active = false)
        {
            var r = new RectangleF(bx, by, bw, 32); Box(r, 6, active || Hot(key) ? selected : tile, active ? Gold : Edge);
            Label(label, r, 14, active ? Ink : Muted, active); Hit(key, r);
        }
        var modes = new[] { "klondike", "freecell", "spider" };
        float third = (w - 12) / 3;
        for (int i = 0; i < modes.Length; i++) Button(NameOf(modes[i]), "rec:mode:" + modes[i], x + i * (third + 6), y, third, recordMode == modes[i]);
        y += 40;
        string[] periodLabels = ["Lifetime", "7 days", "30 days"]; int[] periods = [0, 7, 30];
        for (int i = 0; i < 3; i++) Button(periodLabels[i], "rec:days:" + periods[i], x + i * (third + 6), y, third, recordDays == periods[i]);
        y += 40;
        if (recordMode != "freecell")
        {
            string[] values = recordMode == "klondike" ? ["standard", "override"] : ["all", "1", "2", "4"];
            string[] labels = recordMode == "klondike" ? ["Draw 3 only", "Used Draw 1"] : ["All suits", "1 suit", "2 suits", "4 suits"];
            float width = (w - 6 * (values.Length - 1)) / values.Length;
            for (int i = 0; i < values.Length; i++) Button(labels[i], "rec:variant:" + values[i], x + i * (width + 6), y, width, recordVariant == values[i]);
            y += 40;
        }
        string rate = wins + losses == 0 ? "—" : Math.Round(100.0 * wins / (wins + losses), MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture) + "%";
        string[] scores = [wins.ToString(), losses.ToString(), rate], scoreLabels = ["Wins", "Losses", "Win rate"];
        for (int i = 0; i < 3; i++)
        {
            float sx = x + i * (third + 6); Box(new RectangleF(sx, y, third, 66), 7, tile, Edge);
            Label(scores[i], new RectangleF(sx, y + 5, third, 30), 20, Ink, true);
            Label(scoreLabels[i], new RectangleF(sx, y + 36, third, 22), 13, Muted);
        }
        y += 76;
        void DataRow(string label, string value)
        {
            Label(label, new RectangleF(x, y, w * .48f, 30), 14, Muted, align: StringAlignment.Near);
            Label(value, new RectangleF(x + w * .48f, y, w * .52f, 30), 14, Ink, true, align: StringAlignment.Far);
            Line(x, y + 30, x + w, y + 30, Edge); y += 32;
        }
        if (recordMode == "freecell") DataRow("Win/loss ratio", wins + " : " + losses);
        long? fastWin = lifetime ? legacy.FastWin?.Ms : info.FastWin?.Ms;
        long? fastLoss = lifetime ? legacy.FastLoss?.Ms : info.FastLoss?.Ms;
        DataRow("Fastest win", fastWin.HasValue ? Clock(fastWin.Value,true) : "—");
        DataRow("Fastest loss", fastLoss.HasValue ? Clock(fastLoss.Value,true) : "—");
        if (lifetime && (wins > info.Wins || losses > info.Losses))
        {
            y += Paragraph("Lifetime scores include earlier records. History and streaks begin with logged games.", x, y + 4, w, 13, Muted) + 12;
        }
        if (recordDays != 0)
        {
            Label("Daily results", new RectangleF(x, y, w * .6f, 24), 12, Ink, true, align: StringAlignment.Near);
            Label("Wins    Losses", new RectangleF(x + w * .6f, y, w * .4f, 24), 13, Muted, align: StringAlignment.Far); y += 28;
            int peak = Math.Max(1, info.Daily.Max(d => d.Wins + d.Losses)); float barWidth = w / info.Daily.Count;
            foreach (var day in info.Daily)
            {
                float winHeight = 70f * day.Wins / peak, lossHeight = 70f * day.Losses / peak;
                if (winHeight > 0) Box(new RectangleF(x + 1, y + 70 - winHeight, Math.Max(1, barWidth / 2 - 2), winHeight), 0, Gold);
                if (lossHeight > 0) Box(new RectangleF(x + barWidth / 2, y + 70 - lossHeight, Math.Max(1, barWidth / 2 - 2), lossHeight), 0, lossColor);
                x += barWidth;
            }
            x -= w; y += 72;
            Label(info.Daily[0].Date.ToString("MMM d", CultureInfo.GetCultureInfo("en-US")), new RectangleF(x, y, w / 2, 20), 13, Muted, align: StringAlignment.Near);
            Label("Today", new RectangleF(x + w / 2, y, w / 2, 20), 13, Muted, align: StringAlignment.Far); y += 26;
        }
        string streak = info.WinStreak > 0 ? info.WinStreak + " won" : info.LossStreak > 0 ? info.LossStreak + " lost" : "—";
        string[] metricNames = ["Avg. win time", "Avg. moves", "Current streak", "Best win streak", "Longest loss streak", "Abandoned", "Hints", "Undos", recordMode == "klondike" ? "Draw 1 uses" : "Completed"];
        string[] metricValues = [info.AvgWinMs.HasValue ? Clock((long)Math.Round(info.AvgWinMs.Value)) : "—", info.AvgMoves?.ToString("F1", CultureInfo.InvariantCulture) ?? "—", streak, info.BestWinStreak.ToString(), info.BestLossStreak.ToString(), info.Abandoned.ToString(), info.Hints.ToString(), info.Undos.ToString(), (recordMode == "klondike" ? info.Overrides : wins + losses).ToString()];
        for (int i = 0; i < metricNames.Length; i++)
        {
            float mx = x + (i % 3) * (third + 6), my = y + (i / 3) * 61;
            Box(new RectangleF(mx, my, third, 55), 6, tile, Edge);
            Label(metricValues[i], new RectangleF(mx, my + 4, third, 24), 15, Ink, true);
            Label(metricNames[i], new RectangleF(mx, my + 28, third, 21), 12, Muted);
        }
        y += 187;
        string note = (recordMode == "klondike" ? "Draw 1 games are tracked separately, even after undo. " : "") + "A proven dead end can be recorded as a loss. Replacing a started game ends its streak.";
        y += Paragraph(note, x, y + 8, w, 13, Muted) + 23;
        Label("Game history", new RectangleF(x, y, w, 30), 16, Ink, true, true, StringAlignment.Near); y += 36;
        if (info.Rows.Count == 0) { Label("Your game history will appear here after you finish or replace a game.", new RectangleF(x, y, w, 42), 13, Muted, align: StringAlignment.Near); y += 48; }
        for (int i = 0; i < Math.Min(recordLimit, info.Rows.Count); i++)
        {
            var e = info.Rows[i]; var row = new RectangleF(x, y, w, 38); Box(row, 5, tile, Edge); Hit("rec:row:" + i, row);
            string date = DateTimeOffset.FromUnixTimeMilliseconds(e.EndedAt).LocalDateTime.ToString("MMM d, yyyy h:mm tt", CultureInfo.GetCultureInfo("en-US"));
            Label(e.Result == "won" ? "Won" : e.Result == "lost" ? "Lost" : "Abandoned", new RectangleF(x + 8, y, w * .23f, 38), 13, e.Result == "won" ? Gold : Muted, true, align: StringAlignment.Near);
            Label(date, new RectangleF(x + w * .25f, y, w * .5f, 38), 13, Muted, align: StringAlignment.Near);
            Label(Clock(e.Ms), new RectangleF(x + w * .75f, y, w * .22f, 38), 13, Ink, true, align: StringAlignment.Far); y += 42;
            if (recordExpanded != i) continue;
            string variant = e.Mode == "spider" ? e.Suits + (e.Suits == 1 ? " suit" : " suits") : e.Mode == "klondike" ? e.Overrides == 0 ? "Draw three" : e.Overrides + " single draws" : "FreeCell";
            Label(variant + " · " + e.Moves + " moves · " + e.Hints + " hints · " + e.Undos + " undos", new RectangleF(x + 8, y, w - 16, 24), 13, Muted, align: StringAlignment.Near); y += 26;
            Label("CRC-32 " + e.Crc + " · Deal number", new RectangleF(x + 8, y, w - 16, 22), 13, Muted, align: StringAlignment.Near); y += 24;
            int chunk = Math.Max(12, (int)((w - 24) / 8));
            for (int p = 0; p < e.Number.Length; p += chunk)
            {
                Label(e.Number.Substring(p, Math.Min(chunk, e.Number.Length - p)), new RectangleF(x + 8, y, w - 16, 19), 12, Ink, align: StringAlignment.Near); y += 19;
            }
            Button("Copy number", "rec:copy:" + i, x + 8, y + 4, (w - 22) / 2);
            Button("Use this number", "rec:replay:" + i, x + 14 + (w - 22) / 2, y + 4, (w - 22) / 2); y += 42;
        }
        if (info.Rows.Count > recordLimit) { Button("Show more games", "rec:more", x, y, w); y += 40; }
        Label(game.Persistent ? "Saved in SQLite on this PC." : "Saving is unavailable.", new RectangleF(x, y, w, 24), 13, Muted, align: StringAlignment.Near); y += 30;
        panelContent = y - top;
    }
}
