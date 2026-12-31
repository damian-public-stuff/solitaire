namespace SolitaireDesktop;

internal sealed partial class MainForm
{
    private void DrawHelp(float x, float y, float w)
    {
        float top = y;
        float inner = x + 16;
        float width = w - 32;
        string mode = guideMode;
        (int rank, int suit)[] cards;
        string example;
        (string title, string body)[] steps;
        switch (mode)
        {
            case "freecell":
                cards = [(8, 3), (7, 2), (6, 0)];
                example = "A red 7 goes on a black 8, then a black 6. Move the group when there is enough room to move its cards one at a time.";
                steps = [
                    ("1. Find the aces", "Move exposed aces to the four foundations. Build each suit up to its king. Complete all four to win."),
                    ("2. Uncover the cards you need", "Build columns downward in alternating colors. Any card can start an empty column."),
                    ("3. Use the free cells", "Park one card in each of the four spaces to uncover cards below it. Return cards to a column or move them to a foundation."),
                    ("4. Keep some space open", "Two open cells let you move a run of three. Each spare empty column doubles your capacity; the destination itself does not count.")
                ];
                break;
            case "spider":
                cards = [(9, 3), (8, 3), (7, 2)];
                example = "The 7 of hearts can sit on the 8 of spades. To move them together, the cards must be the same suit.";
                steps = [
                    ("1. Build from king to ace", "Place an exposed card on one rank higher, in any suit. A complete king-to-ace run of one suit clears automatically. Clear eight runs to win."),
                    ("2. Move suited runs together", "Move a single card or a descending run of the same suit. Any card or suited run can fill an empty column."),
                    ("3. Deal from the stock", "Fill every column first, unless fewer than ten cards remain on the table. Click the stock or press Space to deal one card to each column."),
                    ("4. Pick your difficulty", "Start with one suit, or choose two or four suits in New deal. Mixed suits take more planning to separate.")
                ];
                break;
            default:
                cards = [(10, 2), (9, 0), (8, 1)];
                example = "Move the black 9 onto the red 10. The red 8 can follow it. Pick up the 9 to move both cards together.";
                steps = [
                    ("1. Start with the aces", "Build each foundation up in one suit from ace to king. Complete all four to win."),
                    ("2. Turn over hidden cards", "Build downward in alternating colors. Move a card or an ordered run. Only a king or a run starting with a king fills an empty column."),
                    ("3. Draw from the stock", "Click the stock or press Space to draw three. Only the top waste card can move. Recycle the waste when the stock is empty. A short final packet still counts as Draw 3."),
                    ("4. Keep a standard score", "Draw 1, right-click, Shift-click, or the 1 key takes one card. The entire deal is recorded separately from Draw 3, even if you undo. Hints use Draw 3 only.")
                ];
                break;
        }

        Box(new RectangleF(x, y, w, 118), 10, Dark, Edge);
        float cardX = inner + 4;
        for (int i = 0; i < cards.Length; i++)
            SmallCard(cards[i].rank, cards[i].suit, new RectangleF(cardX + 12, y + 7 + i * 17, 49, 69), i < 2);
        Paragraph(example, inner + 84, y + 21, width - 92, 14, Ink);
        y += 134;

        foreach (var step in steps)
        {
            Label(step.title, new RectangleF(inner, y, width, 23), 16, Gold, true, false, StringAlignment.Near);
            y += 27;
            y += Paragraph(step.body, inner, y, width, 14, Muted) + 19;
        }

        if (home)
        {
            var progress = game.Progress(mode);
            string verb = progress != null && progress.Started && progress.Result == "playing" ? "Resume " : "Play ";
            Button("guide-play", verb + NameOf(mode), new RectangleF(inner, y, width, 42), true, "play");
            y += 58;
        }
        else
        {
            string advice;
            var state = game.State;
            if (game.Result != "playing") advice = "This deal has ended. Choose New deal to play again.";
            else if (state.Mode == "freecell")
            {
                int free = state.Cells.Count(p => p.Count == 0);
                int empty = state.Tableau.Count(p => p.Count == 0);
                int capacity = (free + 1) * (1 << empty);
                advice = $"You have {free} free {(free == 1 ? "cell" : "cells")} and {empty} empty {(empty == 1 ? "column" : "columns")}. You can carry up to {capacity} cards onto a matching card" +
                    (empty > 0 ? $", or {capacity / 2} into an empty column." : ".");
            }
            else if (state.Mode == "spider")
            {
                var empty = state.Tableau.Select((pile, i) => (pile, i)).Where(p => p.pile.Count == 0).Select(p => (p.i + 1).ToString()).ToArray();
                string lead = $"{state.Suits} {(state.Suits == 1 ? "suit" : "suits")} · {state.Completed.Count} of 8 runs cleared. ";
                advice = lead + (state.Stock.Count == 0 ? "No more rows to deal. Use empty columns to separate and rebuild runs." :
                    empty.Length > 0 && Rules.CanDealSpider(state) ? "Fewer than ten cards remain on the table. You can deal a row even with empty columns." :
                    empty.Length > 0 ? $"Fill {(empty.Length == 1 ? "column" : "columns")} {string.Join(", ", empty)} before dealing again." : "All columns are occupied. You can deal another row from the stock.");
            }
            else
            {
                advice = state.Stock.Count > 0 ? $"{state.Stock.Count} cards remain in the stock. Draw 1 takes only the next card; the next stock click draws three again." :
                    state.Waste.Count > 0 ? "The stock is empty. Click the circular arrow to recycle the waste." : "The stock and waste are empty. Focus on exposing hidden cards and building foundations.";
            }
            Label("On your table", new RectangleF(inner, y, width, 23), 16, Gold, true, false, StringAlignment.Near);
            y += 27;
            y += Paragraph(advice, inner, y, width, 14, Muted) + 18;
            if (game.Result == "playing")
            {
                Button("guide-hint", "Show a move on my table", new RectangleF(inner, y, width, 40), false, "hint");
                y += 50;
            }
            Button("home", "Choose a different game", new RectangleF(inner, y, width, 40), false, "arrow");
            y += 55;
        }

        Line(inner, y, inner + width, y, Edge);
        y += 16;
        Label("Controls & shortcuts", new RectangleF(inner, y, width, 24), 15, Ink, true, false, StringAlignment.Near);
        y += 30;
        y += Paragraph("Drag a card or run, or select it and then a highlighted destination. Double-click a card for an automatic move.", inner, y, width, 14, Muted) + 12;
        y += Paragraph("Ctrl Z / Ctrl Y  ·  Undo / redo\nH  ·  Hint     N  ·  New deal     ?  ·  Help\nSpace  ·  Draw or deal     1  ·  Draw one\nEsc  ·  Cancel or close     F11  ·  Full screen", inner, y, width, 14, Ink) + 18;
        if (!home)
        {
            Button("identity", "View deal number and CRC", new RectangleF(inner, y, width, 40), false, "arrow");
            y += 48;
        }
        panelContent = y - top + 12;
    }
}
