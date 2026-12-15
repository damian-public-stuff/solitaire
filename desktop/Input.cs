namespace SolitaireDesktop;

internal sealed partial class MainForm
{
    private string? HitAt(PointF point){
        for(int i=hits.Count-1;i>=0;i--)if(hits[i].rect.Contains(point))return hits[i].key;
        return null;
    }
    private void InitializeInput()
    {
        MouseDown+=(_,e)=>{
            if(finishing)return;
            mouse=pressPoint=new(e.X/scale,e.Y/scale);
            focusKey=null;pressed=HitAt(mouse);
            if(e.Button==MouseButtons.Right){
                if(!home&&panel==null&&game.State.Mode=="klondike"&&stockRect.Contains(mouse))DrawStock(true);
                pressed=null;return;
            }
            if(e.Button!=MouseButtons.Left)return;
            if(panel!=null&&!panelRect.Contains(mouse)){Dismiss();return;}
            if(pressed=="rail"){ScrollAt(mouse.Y);Capture=true;return;}
            if(pressed==null&&FindSpot(mouse) is Spot spot){
                dragSource=spot;
                Capture=true;
            }
            Invalidate();
        };
        MouseMove+=(_,e)=>{
            mouse=new(e.X/scale,e.Y/scale);
            if(pressed=="rail"&&Capture){ScrollAt(mouse.Y);return;}
            string? next=HitAt(mouse);
            var at=FindSpot(mouse);
            Cursor=next!=null||at!=null?Cursors.Hand:Cursors.Default;
            if(!dragging&&dragSource is Spot source&&Math.Abs(pressPoint.X-mouse.X)+Math.Abs(pressPoint.Y-mouse.Y)>5
                &&moves.Any(a=>a.From==source.Pile&&a.Count==source.Count)){
                dragging=true;selected=source;motion.Clear();hint=null;
            }
            if(dragging){
                drop=DropAt(mouse)?.To;
                if(scrollLimit>0&&mouse.Y>field.Bottom-14)ScrollBy(8);
                if(scroll>0&&mouse.Y<field.Y+24)ScrollBy(-8);
                Invalidate();
            }
            if(hover!=next){hover=next;Invalidate();}
        };
        MouseUp+=(_,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            mouse=new(e.X/scale,e.Y/scale);
            var key=pressed;var from=dragSource;bool lifted=dragging;
            var action=lifted?DropAt(mouse):null;
            pressed=null;dragSource=null;dragging=false;drop=null;Capture=false;
            if(finishing)return;
            if(lifted){
                selected=null;
                if(action!=null)Act(action);
            }else if(key!=null && key==HitAt(mouse))Command(key);
            else if(from is Spot spot && FindSpot(mouse)==spot)SelectCard(spot);
            else if(panel==null)ClearSelection();
            Invalidate();
        };
        MouseCaptureChanged+=(_,_)=>{if(!Capture&&dragSource!=null){ClearSelection();Invalidate();}};
        MouseLeave+=(_,_)=>{hover=null;Invalidate();};
        MouseWheel+=(_,e)=>ScrollBy(-e.Delta*.65f);
        Deactivate+=(_,_)=>{ClearSelection();Invalidate();};
    }
    private Move? DropAt(PointF point)
    {
        if(selected is not Spot from)return null;
        var possible=moves.Where(m=>m.From==from.Pile&&m.Count==from.Count);
        if(FindSpot(point) is Spot spot)return possible.FirstOrDefault(m=>m.To==spot.Pile);
        var source=pieces.Find(p=>p.Spot==from);
        var dragged=Shift(source.Bounds,point.X-pressPoint.X,point.Y-pressPoint.Y);
        float best=dragged.Width*dragged.Height*.25f;
        Move? pick=null;
        foreach(var a in possible){
            var target=pieces.FindLast(p=>p.Spot.Pile==a.To);
            var overlap=RectangleF.Intersect(dragged,target.Bounds);
            if(overlap.Width*overlap.Height>best){best=overlap.Width*overlap.Height;pick=a;}
        }
        return pick;
    }
    private void DrawStock(bool single)
    {
        var s=game.State;
        if(s.Mode=="freecell")return;
        if(s.Mode=="spider"){
            if(s.Stock.Count==0)Notify("All five rows have been dealt.");
            else if(!Act(new("deal")))Notify("Fill every empty column before dealing a row.");
        }else if(s.Stock.Count!=0)Act(new("draw",Count:single?1:3));
        else if(s.Waste.Count>0)Act(new("recycle"));
        else Notify("The stock is empty.");
    }
    private void SelectCard(Spot spot)
    {
        if(game.Result!="playing"){Open("end");return;}
        if(spot.Pile=="stock"){DrawStock(ModifierKeys.HasFlag(Keys.Shift));return;}
        if(selected is Spot from){
            var options=moves.Where(a=>a.From==from.Pile&&a.Count==from.Count).ToList();
            var move=options.Find(a=>a.To==spot.Pile);
            if(from==spot)move=options.OrderBy(a=>a.To![0] switch {
                'f'=>0,'t' when game.State.Pile(a.To).Count>0=>1,'c'=>2,_=>3}).FirstOrDefault();
            if(move!=null){Act(move);return;}
        }
        ClearSelection();
        if(spot.Count==0||game.State.Pile(spot.Pile).Count==0)return;
        if(moves.Any(a=>a.From==spot.Pile&&a.Count==spot.Count)){selected=spot;return;}
        if(spot.Count==1){Notify("No available move for this card.");return;}
        var s=game.State;
        if(!Rules.StackValid(s.Pile(spot.Pile).TakeLast(spot.Count),s.Mode)){
            Notify(s.Mode=="spider"?"Only a descending run of the same suit moves together.":"A run must descend one rank at a time and alternate colors.",4200);
        }else if(s.Mode=="freecell"&&Rules.CarryLimit(s)<spot.Count){
            int limit=Rules.CarryLimit(s);
            Notify(limit==1?"All free cells are full. Open a cell or column to move these cards together.":$"You can move up to {limit} cards. Free another cell or column first.",4400);
        }else Notify("No destination for that run. Try a shorter group.",3500);
    }
    private void Command(string key)
    {
        if(finishing)return;
        if(key.StartsWith("rec:")){RecordCommand(key);return;}
        if(key.StartsWith("play:")||key.StartsWith("mode:")){Choose(key[5..]);return;}
        if(key.StartsWith("guide:")){guideMode=key[6..];Open("help");return;}
        if(key.StartsWith("deck:")){ChangeDeck(key[^1]-'0');return;}
        if(key.StartsWith("felt:")){prefs.Felt=key[^1]-'0';SavePrefs();return;}
        if(key.StartsWith("suits:")){dealSuits=key[^1]-'0';return;}
        switch(key){
            case "home":Home();break;
            case "decks":case "records":case "identity":case "help":case "deal":case "number":case "end":Open(key);break;
            case "deal-info":Open("deal");break;
            case "draw1":DrawStock(true);break;
            case "draw3":DrawStock(false);break;
            case "expand":ToggleFullScreen();break;
            case "sound":prefs.Sound=!prefs.Sound;SavePrefs();ClickSound(false);break;
            case "undo":History(false);break;
            case "redo":History(true);break;
            case "hint":Hint();break;
            case "finish":finishing=true;finishDue=Now;ClearSelection();break;
            case "close":Dismiss();break;
            case "flat":case "tilt":prefs.Flat=key=="flat";SavePrefs();LayoutBoard(false,false);break;
            case "large":case "auto":prefs.Large=key=="large";SavePrefs();LayoutBoard(false,false);break;
            case "guide-play":Choose(guideMode);break;
            case "guide-hint":Dismiss();Hint();break;
            case "copy":CopyNumber(game.State.Number);break;
            case "random":Deal(dealSuits);break;
            case "restart":Deal(game.State.Suits,game.State.Number);break;
            case "submit":Deal(dealSuits,numberBox.Text.Trim());break;
            case "replay" when replay!=null:game.SwitchMode(replay.Mode);Deal(replay.Suits,replay.Number);break;
            case "loop-undo":Dismiss();History(false);break;
            case "loss":
                if(game.RecordDeadEnd()){Open("end");Changed();}
                else {Dismiss();Notify("No loss was recorded.");}
                break;
        }
        Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    {
        if(keyData==Keys.F11){ToggleFullScreen();return true;}
        if(keyData==Keys.Escape){
            if(panel!=null)Dismiss();
            else if(selected!=null||dragging){ClearSelection();Capture=false;}
            else if(fullScreen)ToggleFullScreen();
            else if(!home)Home();
            Invalidate();return true;
        }
        if(panel=="number" && keyData==Keys.Enter){Command("submit");return true;}
        if(numberBox.Focused&&keyData!=Keys.Tab&&keyData!=(Keys.Shift|Keys.Tab))return base.ProcessCmdKey(ref msg,keyData);
        if(keyData is Keys.PageDown or Keys.PageUp){ScrollBy(keyData==Keys.PageDown?210:-210);return true;}
        if(keyData==Keys.Tab||keyData==(Keys.Shift|Keys.Tab)){
            var keys=hits.Where(h=>h.key!="rail").Select(h=>h.key).ToList();
            if(!home&&panel==null)keys.AddRange(pieces.Where(p=>p.Card is null||p.Card is {Up:true}||p.Spot.Pile=="stock")
                .Where(p=>p.Spot.Pile!="w"||p.Spot.Count>0).Where(p=>!p.Spot.Pile.StartsWith("done")).Select(p=>"card:"+p.Spot.Pile+":"+p.Spot.Count));
            if(keys.Count>0){
                int i=focusKey==null?-1:keys.IndexOf(focusKey);
                focusKey=keys[(i+(keyData==Keys.Tab?1:-1)+keys.Count)%keys.Count];
                Invalidate();
            }
            return true;
        }
        if(focusKey!=null && keyData is Keys.Enter or Keys.Space){
            if(focusKey.StartsWith("card:")){
                var a=focusKey.Split(':');SelectCard(new(a[1],int.Parse(a[2])));Invalidate();
            }else Command(focusKey);
            return true;
        }
        if(home||panel!=null||finishing)return base.ProcessCmdKey(ref msg,keyData);
        switch(keyData){
            case Keys.Control|Keys.Z:History(false);break;
            case Keys.Control|Keys.Y:case Keys.Control|Keys.Shift|Keys.Z:History(true);break;
            case Keys.H:Hint();break;
            case Keys.N:Open("deal");break;
            case Keys.F1:case Keys.Shift|Keys.OemQuestion:Open("help");break;
            case Keys.D1:case Keys.NumPad1:if(game.State.Mode=="klondike")DrawStock(true);break;
            case Keys.Space:DrawStock(false);break;
            default:return base.ProcessCmdKey(ref msg,keyData);
        }
        return true;
    }
}
