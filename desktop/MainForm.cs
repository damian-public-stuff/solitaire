using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text.Json;

namespace SolitaireDesktop;

internal sealed class Preferences
{
    public int Felt { get; set; }
    public int Deck { get; set; }
    public bool Large { get; set; }
    public bool Flat { get; set; }
    public bool Sound { get; set; } = true;
    public bool FullScreen { get; set; }
}

internal sealed partial class MainForm : Form
{
    private readonly string dbPath, preferencePath;
    private readonly GameSession game;
    private readonly bool testing;
    private readonly Preferences prefs;
    private bool home=true,fullScreen,closing,finishing;
    private string? panel,hover,focusKey,pressed;
    private string guideMode="klondike",notice="";
    private long noticeUntil,lastSave,lastSec=-1;
    private Rectangle previous;
    private FormWindowState windowState;
    private int dealSuits=1;
    private GameEvent? replay;
    private Move? hint;
    private long hintUntil;
    private CancellationTokenSource? search;
    private List<Move> moves=[];
    private readonly System.Windows.Forms.Timer tick=new(){Interval=16};
    private static long Now => Environment.TickCount64;
    private float TopBar=>Math.Clamp(H*.088f,60,86);
    private float BottomBar=>Math.Clamp(H*.12f,84,112);

    internal MainForm(string root,bool test)
    {
        Text="Solitaire";Name="Solitaire";
        testing=test;
        dbPath=Path.Combine(root,"Solitaire.db");
        preferencePath=Path.Combine(root,"appearance.json");
        game=new GameSession(dbPath);
        prefs=ReadPrefs();
        AutoScaleMode=AutoScaleMode.None;
        KeyPreview=true;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        BackColor=Pine;
        using(var icon=typeof(MainForm).Assembly.GetManifestResourceStream("solitaire.ico")!)
            Icon=new Icon(icon,32,32);
        var bounds=Screen.PrimaryScreen!.WorkingArea;
        int w=test?1280:Math.Min(bounds.Width-44,(int)(1280*DeviceDpi/96f));
        int h=test?820:Math.Min(bounds.Height-80,(int)(820*DeviceDpi/96f));
        StartPosition=FormStartPosition.CenterScreen;
        MinimumSize=new Size(740,540);
        ClientSize=new Size(w,h);
        if(test){
            StartPosition=FormStartPosition.Manual;
            Location=new Point(-24000,-24000);
            ShowInTaskbar=false;Opacity=.01;
        }
        tick.Tick+=(_,_)=>Pulse();
        Shown+=(_,_)=>{
            if(prefs.FullScreen&&!test)ToggleFullScreen();
            lastSave=Now;tick.Start();
        };
        Resize+=(_,_)=>{if(!closing && !home)SyncClock();};
        FormClosing+=(_,_)=>{closing=true;tick.Stop();StopSearch();game.Pause();};
        InitializeInput();
    }
    private Preferences ReadPrefs()
    {
        try{
            var v=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(preferencePath))??new();
            v.Deck=Math.Clamp(v.Deck,0,3);v.Felt=Math.Clamp(v.Felt,0,3);return v;
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){return new();}
    }
    private void SavePrefs()
    {
        try{
            File.WriteAllText(preferencePath+".tmp",JsonSerializer.Serialize(prefs));
            File.Move(preferencePath+".tmp",preferencePath,true);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Notify("Unable to save appearance settings.");}
    }
    private void Notify(string text,int duration=3100){notice=text;noticeUntil=Now+duration;Invalidate();}
    private void SyncClock()
    {
        if(home||panel!=null||WindowState==FormWindowState.Minimized)game.Pause();else game.Resume();
    }
    private void Pulse()
    {
        if(closing)return;
        if(Now>=noticeUntil&&notice.Length>0){notice="";Invalidate();}
        if(hint!=null&&Now>=hintUntil){hint=null;Invalidate();}
        if(!home&&panel==null&&game.Elapsed/1000!=lastSec){
            lastSec=game.Elapsed/1000;
            Invalidate(new Rectangle(0,Math.Max(0,ClientSize.Height-(int)(BottomBar*scale)-2),ClientSize.Width,(int)(BottomBar*scale)+2));
        }
        if(!home&&panel==null&&game.Count>0&&Now-lastSave>=15000){
            lastSave=Now;game.Save();
        }
        if(motion.Count!=0){
            if(Now-motionStart>=motionDuration)motion.Clear();
            Invalidate();
        }
        if(finishing&&Now>=finishDue){
            finishDue=Now+85;
            var next=moves.Find(m=>m.To?.StartsWith('f')==true);
            if(next==null||!Act(next))finishing=false;
        }
    }
    private long finishDue;
    private bool canFinish;
    private void ToggleFullScreen()
    {
        if(!fullScreen){
            var monitor=Screen.FromControl(this).Bounds;
            previous=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;windowState=WindowState;
            WindowState=FormWindowState.Normal;FormBorderStyle=FormBorderStyle.None;
            if(!testing)Bounds=monitor;
        }else{
            FormBorderStyle=FormBorderStyle.Sizable;Bounds=previous;
            WindowState=windowState;
        }
        fullScreen=!fullScreen;prefs.FullScreen=fullScreen;SavePrefs();Invalidate();
    }
    private void StopSearch(){search?.Cancel();search?.Dispose();search=null;}
    private void ClearSelection()
    {
        selected=null;dragging=false;dragSource=null;hint=null;pressed=null;drop=null;
    }
    private void Home()
    {
        StopSearch();finishing=false;Dismiss();home=true;motion.Clear();
        ClearSelection();scroll=0;Text="Solitaire · Choose a game";SyncClock();Invalidate();
    }
    private void Choose(string mode)
    {
        StopSearch();finishing=false;bool fromHome=home;
        Dismiss();
        if(!game.SwitchMode(mode))return;
        ClickSound(false);
        if(fromHome && game.Result!="playing")game.NewDeal(game.State.Suits);
        home=false;scroll=0;SyncClock();Changed(true);
        if(game.Count>0&&game.Result=="playing")InspectPosition(false);
    }
    private void Deal(int suits=1,string? number=null)
    {
        if(!game.NewDeal(suits,number)){inputError="Enter a whole number between 1 and the maximum shown.";Invalidate();return;}
        ClickSound(false);
        Dismiss();finishing=false;home=false;scroll=0;SyncClock();Changed(true);
    }
    private void Changed(bool start=false)
    {
        StopSearch();ClearSelection();notice="";focusKey=null;
        moves=Rules.Moves(game.State);
        canFinish=!finishing&&CanFinish();
        Text=NameOf(game.State.Mode)+" · Solitaire";
        LayoutBoard(start);
        if(game.Result!="playing"){finishing=false;Open("end");}
        Invalidate();
    }
    private bool CanFinish()
    {
        var state=game.State;
        if(state.Mode=="spider"||state.Stock.Count!=0||game.Result!="playing"||state.Tableau.Any(p=>p.Any(c=>!c.Up)))return false;
        // Simulate only exposed single-card transfers. No need to materialize
        // a complete board and all possible moves for every step of a finish.
        var piles=state.Tableau.Concat(state.Cells).Append(state.Waste).ToArray();
        Span<int> ends=stackalloc int[piles.Length];
        Span<int> ranks=stackalloc int[4];
        for(int i=0;i<4;i++)ranks[i]=state.Foundations[i].Count;
        int remaining=0;
        for(int i=0;i<piles.Length;i++)remaining+=ends[i]=piles[i].Count;
        while(remaining>0){
            int start=remaining;
            for(int i=0;i<piles.Length;i++){
                if(ends[i]==0)continue;
                var c=piles[i][ends[i]-1];
                if(c.Rank!=ranks[c.Suit]+1)continue;
                ranks[c.Suit]++;ends[i]--;remaining--;
            }
            if(remaining==start)return false;
        }
        return true;
    }
    private bool Act(Move move)
    {
        bool standard=!game.Assisted;
        if(home||panel!=null||!game.Play(move))return false;
        ClickSound(game.Result=="won");Changed();
        if(standard&&game.Assisted)Notify("Draw 1 used. This hand is tracked separately.",4400);
        if(!finishing&&game.Result=="playing"&&Rules.RepeatDistance(game.RecentStates())>0)InspectPosition(false);
        return true;
    }
    private void History(bool redo)
    {
        finishing=false;
        if(redo?game.Redo():game.Undo()){
            ClickSound(false);Changed();
            if(redo&&Rules.RepeatDistance(game.RecentStates())>0)InspectPosition(false);
        }
    }
    private void Hint()
    {
        if(game.Result!="playing"){Open("end");return;}
        ClearSelection();game.HintUsed();InspectPosition(true);
    }
    private async void InspectPosition(bool requested)
    {
        StopSearch();
        var board=game.State;
        var history=game.RecentStates();
        var source=search=new CancellationTokenSource();
        var token=source.Token;
        var result=await Task.Run(()=>Rules.Inspect(board,history,1400,token));
        if(token.IsCancellationRequested||closing||IsDisposed||home||panel!=null||selected!=null||
            !ReferenceEquals(game.State,board)||game.Result!="playing")return;
        if(result.Status=="blocked"){Open("blocked");return;}
        if(!requested){
            if(Rules.RepeatDistance(history)>0)Notify(result.Status=="unknown"?
                "This position has repeated. An exit may still exist. Try Undo or Hint.":"Back at the same position. Try Hint for another route.");
            return;
        }
        if(result.Action is not Move a||!moves.Contains(a)){Notify("No new move found. Try Undo to revisit an earlier choice.");return;}
        hint=a;hintUntil=Now+3900;
        if(a.Type=="move"){
            var c=board.Pile(a.From!)[^a.Count];
            var dest=board.Pile(a.To!);
            string target=a.To![0]=='f'?"its foundation":a.To[0]=='c'?"a free cell":dest.Count==0?"an empty column":"the "+CardName(dest[^1]);
            Notify("Move the "+CardName(c)+" to "+target+".",3850);
        }else Notify(a.Type=="deal"?"Deal another row.":a.Type=="recycle"?"Recycle the waste.":"Draw the next packet.",3850);
    }
    private System.Media.SoundPlayer? dealSound,winSound,coldDealSound;
    private void ClickSound(bool win)
    {
        if(testing||!prefs.Sound)return;
        try{
            System.Media.SoundPlayer sound;
            if(win) sound=winSound??=Tone(true);
            else if(dealSound==null){
                sound=coldDealSound??=Tone(false,true);
                dealSound=Tone(false);
            }else sound=dealSound;
            sound.Play();
        }catch(InvalidOperationException){/* A missing audio device doesn't interrupt play. */}
    }
    private static System.Media.SoundPlayer Tone(bool chord,bool cold=false)
    {
        const int hz=22050;
        var stream=new MemoryStream();
        using var bw=new BinaryWriter(stream,System.Text.Encoding.ASCII,true);
        int lead=cold?hz/8:0;
        int samples=(chord?hz:2100)+lead;
        bw.Write("RIFF"u8);bw.Write(36+2*samples);bw.Write("WAVEfmt "u8);bw.Write(16);bw.Write((short)1);bw.Write((short)1);
        bw.Write(hz);bw.Write(hz*2);bw.Write((short)2);bw.Write((short)16);bw.Write("data"u8);bw.Write(samples*2);
        var random=new Random(118);
        double[] tones=[392,494,587,784];
        for(int i=0;i<samples;i++){
            double t=(i-lead)/(double)hz,amplitude=0;
            if(i<lead){bw.Write((short)0);continue;}
            if(chord){
                for(int n=0;n<tones.Length;n++){
                    double u=t-n*.12;
                    if(u>=0)amplitude+=Math.Sin(2*Math.PI*tones[n]*u)*Math.Exp(-6*u)*.09;
                }
            }else amplitude=(random.NextDouble()-.5)*Math.Exp(-44*t)*.14;
            bw.Write((short)(amplitude*32767));
        }
        bw.Flush();stream.Position=0;
        var player=new System.Media.SoundPlayer(stream);player.Load();return player;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        PaintScene(e.Graphics);
    }
    private void PaintScene(Graphics canvas)
    {
        g=canvas;
        scale=testing?1:Math.Clamp(Math.Min(DeviceDpi/96f,Math.Min(ClientSize.Width/760f,ClientSize.Height/540f)),.7f,3f);
        W=ClientSize.Width/scale;H=ClientSize.Height/scale;
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode=InterpolationMode.Bilinear;
        hits.Clear();clipHits=null;
        DrawFelt();DrawHeader();
        if(home)DrawHome();
        else{
            if(layoutW!=W||layoutH!=H)LayoutBoard(false,false);
            DrawTable();DrawDock();
        }
        if(panel!=null){hits.Clear();DrawPanel();}
        if(!game.Persistent||notice.Length!=0){
            string msg=game.Persistent?notice:"Unable to save. Current progress is temporary.";
            var size=g.MeasureString(msg,Face(14));
            var r=R(0,home||panel!=null?H-55:H-BottomBar-47,Math.Min(W-16,size.Width+42),39);
            r.X=(W-r.Width)/2;
            Box(r,19,Dark,Fade(Gold,145));Label(msg,r,14,Ink);
        }
        if(focusKey!=null)foreach(var h in hits)if(h.key==focusKey)Box(Pad(h.rect,1),7,Color.Transparent,Gold,2);
        g.ResetTransform();
    }
    private void CaptureFrame(string path)
    {
        motion.Clear();
        using var bitmap=new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format32bppPArgb);
        using(var canvas=Graphics.FromImage(bitmap))PaintScene(canvas);
        bitmap.Save(path,ImageFormat.Png);
    }
    public void CheckCompatibility()
    {
        var id=Rules.Key(game.State);
        var events=game.Events.Count;
        game.Save();using var fresh=new GameSession(dbPath);
        if(id!=Rules.Key(fresh.State)||events!=fresh.Events.Count||fresh.Count!=game.Count)throw new InvalidDataException("Compatibility check failed.");
        File.WriteAllText("compatibility.json",JsonSerializer.Serialize(new{events,game.Count,game.Result,game.Persistent}));
    }
    public void Preview(string dir)
    {
        CaptureFrame(Path.Combine(dir,"home.png"));
        foreach(var m in Modes){
            Choose(m);CaptureFrame(Path.Combine(dir,m+".png"));
            Open("help");CaptureFrame(Path.Combine(dir,m+"-help.png"));Dismiss();
        }
        foreach(var p in new[]{"records","decks","deal","identity","number"}){
            Open(p);CaptureFrame(Path.Combine(dir,p+".png"));Dismiss();
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){StopSearch();tick.Dispose();game.Dispose();dealSound?.Dispose();coldDealSound?.Dispose();winSound?.Dispose();DisposeArt();}
        base.Dispose(disposing);
    }
}
