using System.Drawing.Drawing2D;
namespace SolitaireDesktop;

internal sealed partial class MainForm
{
    private RectangleF panelRect,panelView,rail;
    private RectangleF? clipHits;
    private float panelScroll,panelContent;
    private string inputError="";
    private readonly TextBox numberBox=new(){
        // Leave space beyond the 167-digit maximum so extra digits fail
        // validation instead of turning into a different valid shuffle.
        Multiline=true,MaxLength=256,BorderStyle=BorderStyle.FixedSingle,
        BackColor=Dark,ForeColor=Ink,Visible=false,WordWrap=true,ScrollBars=ScrollBars.Vertical
    };
    private void ChangeDeck(int index){prefs.Deck=index;SavePrefs();Invalidate();}
    private void CopyNumber(string value)
    {
        try{Clipboard.SetText(value);Notify("Deal number copied.");}
        catch(System.Runtime.InteropServices.ExternalException){Notify("The clipboard is busy. Try again.");}
    }
    private void AskReplay(GameEvent e){replay=e;Open("repeat");}
    private void Dismiss()
    {
        panel=null;numberBox.Hide();focusKey=null;panelScroll=0;
        recordSummary=null;pressed=null;hover=null;notice="";
        SyncClock();Invalidate();
    }
    private void Open(string name)
    {
        StopSearch();ClearSelection();motion.Clear();notice="";focusKey=null;
        if(name!="number")dealSuits=game.State.Suits;
        if(name=="help"&&!home)guideMode=game.State.Mode;
        if(name=="records"){
            ResetRecords();
            if(game.Assisted)recordVariant="override";
        }
        panel=name;panelScroll=0;inputError="";SyncClock();
        numberBox.Hide();
        if(name=="number"){
            if(numberBox.Parent==null)Controls.Add(numberBox);
            numberBox.Text="";numberBox.Show();numberBox.Focus();
        }
        Invalidate();
    }
    private void ScrollBy(float dy)
    {
        if(panel!=null){
            panelScroll=Math.Clamp(panelScroll+dy,0,Math.Max(0,panelContent-panelView.Height));
            focusKey=null;
        }else if(!home){
            scroll=Math.Clamp(scroll+dy,0,scrollLimit);
            LayoutBoard(false,false);
        }
        Invalidate();
    }
    private void ScrollAt(float y)
    {
        if(panel!=null){
            panelScroll=Math.Clamp((y-rail.Top)/rail.Height,0,1)*Math.Max(0,panelContent-panelView.Height);
        }else{
            scroll=Math.Clamp((y-rail.Top)/rail.Height,0,1)*scrollLimit;LayoutBoard(false,false);
        }
        Invalidate();
    }
    private void DrawPanel()
    {
        var title=panel switch{
            "help"=>"How to play "+NameOf(guideMode),"decks"=>"Decks & table","records"=>"Records",
            "identity"=>"Deal details","deal"=>"New deal","number"=>"Play a numbered deal",
            "end"=>game.Result=="won"?"You won!":"No moves left",
            "blocked"=>game.State.Mode=="klondike"?"Draw 3 dead end":"Dead end",
            "repeat"=>"Replay this deal?",_=>"Solitaire"
        };
        float height=panel switch{
            "records" or "help"=>735,"decks"=>505,"number"=>inputError.Length==0?452:490,
            "deal"=>(game.State.Mode=="spider"?395:342)+(game.Count>0?43:0),
            "identity"=>game.State.Mode=="spider"?547:464,
            "repeat"=>363,"blocked"=>302,"end"=>386,_=>390
        };
        float w=panel is "records" or "help"?548:491;
        height=Math.Min(height,H-38);
        panelRect=R((W-w)/2,(H-height)/2,w,height);
        Box(R(0,0,W,H),0,Fade(RGB(0x021a14),166));
        Box(Shift(Pad(panelRect,4),0,9),24,Fade(Color.Black,55));
        Gradient(panelRect,23,RGB(0x124237),RGB(0x092c26),Fade(Gold,119));
        float x=panelRect.X+30,y=panelRect.Y+22;
        Label(title,R(x,y,w-85,44),27,Ink,true,true,StringAlignment.Near);
        Tool("close",R(panelRect.Right-57,y,40,40),"close");
        y+=58;w-=60;
        panelView=R(x-4,y-3,w+8,panelRect.Bottom-y-19);
        var saved=g.Save();
        g.SetClip(panelView,CombineMode.Intersect);clipHits=panelView;
        y-=panelScroll;panelContent=0;
        switch(panel){
            case "decks":DrawDecks(x,y,w);break;
            case "records":DrawRecords(x,y,w);break;
            case "help":DrawHelp(x,y,w);break;
            default:DrawOptions(x,y,w);break;
        }
        clipHits=null;g.Restore(saved);
        if(panelContent>panelView.Height+1){
            rail=R(panelRect.Right-14,panelView.Y,7,panelView.Height);
            float length=Math.Max(32,rail.Height*rail.Height/panelContent);
            float thumb=rail.Y+(rail.Height-length)*panelScroll/(panelContent-panelView.Height);
            Hit("rail",Pad(rail,5));
            Box(rail,3,Fade(Color.Black,32));Box(R(rail.X,thumb,rail.Width,length),3,Fade(Muted,180));
        }
        if(panelScroll>Math.Max(0,panelContent-panelView.Height)){
            panelScroll=Math.Max(0,panelContent-panelView.Height);Invalidate();
        }
    }
    private void DrawDecks(float x,float y,float w)
    {
        float top=y,step=(w+8)/4;
        for(int i=0;i<4;i++){
            var r=R(x+step*i,y,step-8,166);
            string key="deck:"+i;
            Hit(key,r);
            Box(r,10,Fade(Ink,Hot(key)?27:7),prefs.Deck==i?Gold:Edge,prefs.Deck==i?2:1);
            g.DrawImage(BitmapFor("back-"+Decks[i]),R(r.X+6,y+7,r.Width-12,(r.Width-12)*1.4f));
            Label(DeckNames[i],R(r.X,y+135,r.Width,22),13,prefs.Deck==i?Gold:Ink,true);
        }
        y+=183;
        void Caption(string label){
            Line(x,y,x+w,y,Edge);Label(label,R(x,y,165,46),15,Ink,false,false,StringAlignment.Near);
        }
        Caption("Table felt");
        for(int i=0;i<4;i++){
            var r=R(x+w-170+i*44,y+8,31,31);
            Hit("felt:"+i,r);Box(r,16,RGB(Palette[i][0]),prefs.Felt==i?Gold:Edge,prefs.Felt==i?2:1);
            if(prefs.Felt==i)Symbol("check",Pad(r,-7),Ink);
        }
        y+=48;
        void Option(string key,string name,int i,bool active){
            var r=R(x+w-175+i*88,y+6,85,34);
            Hit(key,r);Box(r,8,active?RGB(0x29574b):Hot(key)?Fade(Ink,20):Dark);
            Label(name,r,14,active?Gold:Muted,true);
        }
        Caption("Card faces");Option("auto","Auto",0,!prefs.Large);Option("large","Large",1,prefs.Large);
        y+=48;
        Caption("Table angle");Option("tilt","3D",0,!prefs.Flat);Option("flat","Flat",1,prefs.Flat);
        y+=62;Button("close","Done",R(x,y,w,44),true);
        panelContent=y-top+50;
    }
    private float Digits(string value,float x,float y,float w)
    {
        int chars=Math.Max(10,(int)((w-20)/9f));
        int lines=(value.Length+chars-1)/chars;
        float height=lines*21+16;
        Box(R(x,y,w,height),10,Dark,Edge);
        for(int i=0;i<lines;i++){
            var text=value.Substring(i*chars,Math.Min(chars,value.Length-i*chars));
            Label(text,R(x+10,y+8+i*21,w-20,21),14,Gold,false,false,StringAlignment.Near);
        }
        return height;
    }
    private void DrawOptions(float x,float y,float w)
    {
        var s=game.State;float top=y;
        void Note(string text){y+=Paragraph(text,x,y,w,14,Muted)+10;}
        void Full(string key,string text,string icon,bool primary=false){Button(key,text,R(x,y,w,44),primary,icon);y+=56;}
        void Pair(string a,string b,string c,string d){
            float col=(w-12)/2;
            Button(a,b,R(x,y,col,43));Button(c,d,R(x+col+12,y,col,43),true);y+=51;
        }
        switch(panel){
            case "deal":
                Note($"{NameOf(s.Mode)}   ·   {game.Count} moves   ·   {Clock(game.Elapsed)}");
                if(s.Mode=="spider"){
                    float step=(w+6)/3;int i=0;
                    foreach(int suits in new[]{1,2,4}){
                        string key="suits:"+suits;
                        var r=R(x+step*i++,y,step-6,38);
                        Box(r,8,dealSuits==suits?RGB(0x29584b):Dark,Hot(key)?Gold:Edge);Hit(key,r);
                        Label(suits==1?"1 suit":suits+" suits",r,14,dealSuits==suits?Gold:Ink,true);
                    }
                    y+=53;
                }
                Full("random","Shuffle and deal","shuffle",true);
                Full("restart","Restart this deal","reset");
                Full("number","Play a numbered deal","one");
                Tool("identity",R(x,y,w,33),"info","Current deal · CRC "+s.Crc);
                y+=42;
                if(game.Result=="playing"&&game.Count>0)Note("A new deal replaces this game without recording a loss.");
                break;
            case "number":
                Note("Enter the full "+NameOf(s.Mode)+" deal number, starting at 1.");
                numberBox.Bounds=Rectangle.Round(R(x*scale,(y+5)*scale,w*scale,82*scale));
                numberBox.Font=Face(15*scale,false,false);y+=100;
                if(inputError.Length>0)Note(inputError);
                Note("Maximum deal number");
                y+=Digits(Rules.Total(s.Mode),x,y,w)+15;
                Pair("deal","Back","submit","Deal");
                break;
            case "identity":
                Note($"{NameOf(s.Mode)}   ·   CRC-32 {s.Crc}");
                Note("Deal number");y+=Digits(s.Number,x,y,w)+12;
                Note("Possible shuffles");y+=Digits(Rules.Total(s.Mode),x,y,w)+12;
                Note("The full number replays this shuffle. The CRC is a shorter checksum and can repeat.");
                Pair("deal","New deal","copy","Copy number");
                break;
            case "repeat" when replay!=null:
                Note(NameOf(replay.Mode)+"   ·   CRC "+replay.Crc);y+=Digits(replay.Number,x,y,w)+14;
                if(game.Progress(replay.Mode) is {Started:true,Result:"playing"})Note("This will replace the current hand and mark it abandoned.");
                Pair("records","Back","replay","Deal again");break;
            case "blocked":
                Note("Every available route"+(s.Mode=="klondike"?" using Draw 3":"")+" leads back to positions with no way to finish.");
                Note(game.Assisted?"You can undo or keep playing with Draw 1. This deal is outside standard records.":"Undo to try an earlier choice, or record a loss to end the game. Nothing has been counted yet.");
                y+=6;
                if(game.CanUndo)Pair("loop-undo","Undo",game.Assisted?"close":"loss",game.Assisted?"Keep playing":"Record loss");
                else if(!game.Assisted)Full("loss","Record loss","check");
                break;
            case "end":
                bool won=game.Result=="won";
                Symbol(won?"trophy":"decks",R(x+w/2-22,y,44,44),Gold);y+=51;
                Label(Clock(game.Elapsed,true),R(x,y,w,40),30,Ink,true);y+=43;
                Label($"{game.Count} moves   ·   {NameOf(s.Mode)}",R(x,y,w,24),16,Muted);y+=31;
                var stats=game.Stats(s.Mode);
                string caption=game.Assisted?"Recorded separately under Draw 1":(won?stats.FastWin:stats.FastLoss)?.Ms==game.Elapsed?"Personal best · Fastest "+(won?"win":"loss"):won?"Every card is home.":"No moves left.";
                Label(caption,R(x,y,w,24),14,Gold);y+=38;
                Full("random","Play another","shuffle",true);
                Pair("restart","Replay","records","Records");break;
        }
        panelContent=y-top+4;
    }
}
