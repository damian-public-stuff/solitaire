using System.Drawing.Drawing2D;
namespace SolitaireDesktop;

internal sealed partial class MainForm
{
    private readonly record struct Spot(string Pile,int Count);
    private readonly record struct Piece(Spot Spot, Card? Card, RectangleF Bounds, float Peek=0, int Suit=-1);
    private readonly record struct Flight(RectangleF Origin, bool Flip, long Delay);
    private readonly List<Piece> pieces=new(122);
    private readonly Dictionary<int,Flight> motion=new();
    private long motionStart, motionDuration;
    private float scroll,scrollLimit,layoutW,layoutH;
    private RectangleF stockRect,field;
    private Spot? selected,dragSource;
    private string? drop;
    private PointF pressPoint,mouse;
    private bool dragging;
    private float cardWidth;
    private RectangleF draw3,draw1;
    private void LayoutBoard(bool start,bool animate=true)
    {
        if(W<1||H<1||home)return;
        layoutW=W;layoutH=H;
        var s=game.State;
        var old=new Dictionary<int,Piece>();
        if(!start&&animate)foreach(var p in pieces)if(p.Card is Card c)old[c.Id]=p;
        pieces.Clear();motion.Clear();
        int n=s.Tableau.Length;
        float available=H-TopBar-BottomBar-36, pad=Math.Min(35,available*.05f);
        float gap=n==7?.235f:n==8?.165f:.14f;
        float normalGap=n==7?Math.Clamp(H*.07f,42,67):Math.Min(45,available*.065f);
        float wide=W*(W<1050?.94f:n==7?.825f:.89f);
        float unit=Math.Max(29,Math.Min(196,Math.Min(wide/(n+gap*(n-1)),(available-normalGap)/(n==8?4.78f:n==10?4.35f:4.43f))));
        float minPeek=prefs.Large?24:20;
        float tight=Math.Clamp((minPeek*(n==8?13:11)+2.8f*unit+normalGap+pad-available)/(.55f*unit),0,1);
        float gapY=normalGap*(n==7?1:1-.45f*tight);
        float cw=cardWidth=unit*(1-.125f*tight),ch=cw*1.4f,step=unit*(1+gap);
        float upper=cw*(n==8?1-.14f*tight:1),upperH=upper*1.4f;
        float startX=(W-step*(n-1)-cw)/2;
        float y0=TopBar+pad/2;
        float room=Math.Max(0,available-ch-upperH-gapY-pad);
        float up=Math.Max(minPeek,cw*(prefs.Large?.41f:.31f));
        var gaps=new (float down,float up)[n];
        scrollLimit=0;
        for(int i=0;i<n;i++){
            int backs=s.Tableau[i].Count(c=>!c.Up), faces=Math.Max(0,s.Tableau[i].Count-backs-1);
            float down=backs==0?0:Math.Clamp((room-faces*up)/backs,cw*.075f,cw*.218f);
            float dy=faces==0?0:Math.Clamp((room-backs*down)/faces,minPeek,up);
            gaps[i]=(down,dy);
            scrollLimit=Math.Max(scrollLimit,backs*down+faces*dy-room);
        }
        scroll=Math.Clamp(scroll,0,scrollLimit);
        float y1=y0+upperH+gapY;
        field=R(0,TopBar,W,available+4);
        RectangleF Place(int col,float y,float width,float dx=0){
            float z=prefs.Flat?1:1+Math.Clamp((y-TopBar-available*.45f)*.000058f,-.025f,.03f);
            return R(W/2+(startX+step*col+cw/2+dx-W/2-width/2)*z,y,width*z,width*1.4f*z);
        }
        void Add(string key,RectangleF rect,Card? card=null,int count=1,float peek=0,int suit=-1){
            pieces.Add(new(new Spot(key,count),card,rect,peek,suit));
        }
        stockRect=Place(0,y0,cw);
        if(n!=8)Add("stock",stockRect,s.Stock.Count>0?s.Stock[^1]:null);
        if(n==7){
            if(s.Waste.Count==0)Add("w",Place(1,y0,cw));
            int k=0;
            for(int j=Math.Max(0,s.Waste.Count-3);j<s.Waste.Count;j++)
                Add("w",Place(1,y0,cw,cw*.28f*k++),s.Waste[j],j==s.Waste.Count-1?1:0);
            float mid=startX+(step+cw)/2, cy=y0+ch+gapY*.55f;
            draw3=R(mid-91,cy-15,87,30);
            draw1=R(mid+4,cy-15,87,30);
        }
        if(n==8)for(int i=0;i<4;i++)Add("c"+i,Place(i,y0,upper),s.Cells[i].Count>0?s.Cells[i][0]:null);
        int[] order=[3,2,0,1];
        if(n!=10)for(int i=0;i<4;i++){
            int suit=order[i];
            var f=s.Foundations[suit];
            Add("f"+suit,Place(n-4+i,y0,upper),f.Count>0?f[^1]:null,1,0,suit);
        }else for(int i=0;i<8;i++)Add("done"+i,Place(2+i,y0,cw),i<s.Completed.Count?s.Completed[i][0]:null);
        for(int i=0;i<n;i++){
            float y=y1-scroll;
            var col=s.Tableau[i];
            if(col.Count==0)Add("t"+i,Place(i,y,cw),null,0);
            for(int j=0;j<col.Count;j++){
                float delta=col[j].Up?gaps[i].up:gaps[i].down;
                Add("t"+i,Place(i,y,cw),col[j],col.Count-j,j==col.Count-1?0:delta);
                y+=delta;
            }
        }
        if(!animate||!SystemInformation.IsMenuAnimationEnabled)return;
        motionStart=Now;motionDuration=start?590:240;
        int ordinal=0;
        foreach(var p in pieces){
            if(p.Card is not Card c||p.Spot.Pile=="stock")continue;
            if(old.TryGetValue(c.Id,out var prior)){
                bool flip=c.Up&&prior.Card is {Up:false};
                if(prior.Bounds!=p.Bounds||flip)motion[c.Id]=new(prior.Bounds,flip,0);
            }else if(start||c.Up){
                var origin=start&&s.Mode=="freecell"?R(W/2-cw/2,y0,cw,ch):stockRect;
                motion[c.Id]=new(origin,!start&&!prefs.Flat,start?Math.Min(345,ordinal++*9):0);
            }
        }
    }
    private bool Moving(Piece p,Spot? source)=>source is Spot src && p.Card is {Up:true} && p.Spot.Pile==src.Pile && p.Spot.Count>0 && p.Spot.Count<=src.Count;
    private void DrawTable()
    {
        var s=game.State;
        var saved=g.Save();g.SetClip(field,CombineMode.Intersect);
        // Paint fixed destinations first. The moving card or run is drawn last.
        foreach(var p in pieces)if(!p.Spot.Pile.StartsWith('t'))PaintPiece(p);
        var upper=g.Save();
        var startOfColumns=pieces.First(p=>p.Spot.Pile.StartsWith('t')).Bounds.Y+scroll;
        g.SetClip(R(0,startOfColumns-6,W,field.Bottom-startOfColumns+6),CombineMode.Intersect);
        foreach(var p in pieces)if(p.Spot.Pile.StartsWith('t'))PaintPiece(p);
        g.Restore(upper);
        if(scrollLimit>0){
            float h=field.Bottom-startOfColumns;
            rail=R(W-20,startOfColumns,10,h);
            Hit("rail",Pad(rail,4));
            Line(W-15,startOfColumns,W-15,field.Bottom,Edge,4);
            float len=h*h/(h+scrollLimit), y=startOfColumns+(h-len)*scroll/scrollLimit;
            Box(R(W-18,y,6,len),3,Fade(Ink,145));
        }
        if(s.Mode=="klondike"){
            bool open=s.Stock.Count>0;
            Tool("draw3",draw3,"three","Draw 3",open);Tool("draw1",draw1,"one","Draw 1",open);
            float x=draw3.Right+4;Line(x,draw3.Y+8,x,draw3.Bottom-8,Edge);
        }
        if(s.Stock.Count>0){
            float x=stockRect.Right-28,y=stockRect.Bottom-13;
            Box(R(x,y,35,24),12,Pine,Fade(Gold,165));Label((s.Stock.Count/(s.Mode=="spider"?10:1)).ToString(),R(x,y,35,24),14,Ink,true);
        }
        g.Restore(saved);
        if(motion.Count>0)foreach(var p in pieces)if(p.Card is Card c&&motion.TryGetValue(c.Id,out var f)&&!dragging){
            float t=Math.Clamp((Now-motionStart-f.Delay)/225f,0,1);
            float u=1-MathF.Pow(1-t,3);
            var r=p.Bounds;
            bool slide=Math.Abs(f.Origin.X-r.X)<cardWidth*.15f;
            r.X=f.Origin.X+(r.X-f.Origin.X)*u;
            r.Y=f.Origin.Y+(r.Y-f.Origin.Y)*u-(slide||prefs.Flat?0:MathF.Sin(t*MathF.PI)*12);
            if(f.Flip&&!prefs.Flat){
                float width=Math.Max(.8f,r.Width*Math.Abs(MathF.Cos(t*MathF.PI)));
                r.X+=(r.Width-width)/2;r.Width=width;
                if(t<.5f)c=c with{Up=false};
            }
            CardImage(c,r,p.Peek);
        }
        if(dragging)foreach(var p in pieces)if(Moving(p,dragSource)){
            var r=Shift(p.Bounds,mouse.X-pressPoint.X,mouse.Y-pressPoint.Y-4);
            Box(Shift(Pad(r,4),3,10),9,Fade(Color.Black,60));CardImage(p.Card!.Value,r,p.Peek);
        }
    }
    private void PaintPiece(Piece p)
    {
        var r=p.Bounds;
        if(!g.IsVisible(Pad(r,6)))return;
        var key=p.Spot.Pile;
        if(p.Card is Card c){
            if(!dragging&&motion.ContainsKey(c.Id))return;
            if(dragging&&Moving(p,dragSource))return;
            if(key=="stock"&&game.State.Stock.Count>3)
                for(int k=4;k>0;k--)Box(Shift(r,0,k*2),7,RGB(0xe9e4d4),RGB(0xa6a096));
            CardImage(c,r,p.Peek);
        }else{
            Box(r,r.Width*.064f,Fade(Dark,42),Fade(Muted,key.StartsWith('c')?104:86),1.5f);
            float side=r.Width*.58f;
            var middle=Center(r);
            if(p.Suit>=0)Symbol("suit-"+p.Suit,R(middle.X-side/2,middle.Y-side*.39f,side,side*.78f),Fade(Ink,74));
            if(key.StartsWith("done"))Label("K",r,r.Width*.38f,Fade(Ink,60),true,true);
            if(key=="stock"&&game.State.Waste.Count>0)Symbol("reset",R(middle.X-20,middle.Y-20,40,40),Muted);
        }
        bool chosen=Moving(p,selected);
        if(focusKey!=null && focusKey=="card:"+key+":"+p.Spot.Count)chosen=true;
        bool suggested=hint!=null && (hint.Type=="move"?hint.From==key && hint.Count==p.Spot.Count||hint.To==key&&p.Spot.Count<=1:key=="stock");
        bool target=selected is Spot source && p.Spot.Count<=1 && moves.Exists(a=>a.From==source.Pile&&a.Count==source.Count&&a.To==key);
        if(chosen||suggested||drop==key&&target)
            Box(Pad(r,1),r.Width*.064f,Fade(Gold,20),Gold,2.6f);
        else if(target)Box(Pad(r,2),r.Width*.064f,Color.Transparent,Fade(Gold,185),1.6f);
    }
    private Spot? FindSpot(PointF point)
    {
        if(home||panel!=null||!field.Contains(point))return null;
        float columnTop=pieces.FirstOrDefault(p=>p.Spot.Pile=="t0").Bounds.Y+scroll;
        for(int i=pieces.Count-1;i>=0;i--){
            var p=pieces[i];string key=p.Spot.Pile;
            if(!p.Bounds.Contains(point)||key.StartsWith("done"))continue;
            if(key.StartsWith('t')&&point.Y<columnTop-5)continue;
            if(p.Card is {Up:false} && key!="stock")return null;
            if(key=="w"&&(p.Spot.Count==0 || p.Card==null))return null;
            return p.Spot;
        }
        return null;
    }
}
