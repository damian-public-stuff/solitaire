using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO.Compression;
using System.Reflection;

namespace SolitaireDesktop;

internal sealed partial class MainForm
{
    private static Color RGB(int hex) => Color.FromArgb(unchecked((int)0xff000000) | hex);
    private static Color Fade(Color color, int alpha) => Color.FromArgb(alpha, color);
    private static readonly Color Ink=RGB(0xfaf6e9), Muted=RGB(0xb8d0c6), Gold=RGB(0xf2cf89),
        Edge=Fade(Color.White,42), Pine=RGB(0x0c352f), Dark=RGB(0x082923);
    private static readonly string[] Decks=["royal","oxblood","emerald","nocturne"];
    private static readonly string[] DeckNames=["Royal Blue","Oxblood","Emerald","Nocturne"];
    private static readonly string[] Modes=["klondike","freecell","spider"];
    private static readonly string[] Suits=["clubs","diamonds","hearts","spades"];
    private static readonly string[] Ranks=["","A","2","3","4","5","6","7","8","9","10","J","Q","K"];
    private static string NameOf(string mode) => mode switch { "klondike"=>"Klondike", "freecell"=>"FreeCell", "spider"=>"Spider", _=>"" };
    private static string Clock(long ms,bool precise=false)
    {
        var t=TimeSpan.FromMilliseconds(ms);
        return (t.TotalHours>=1?(int)t.TotalHours+":":"")+$"{t.Minutes:00}:{t.Seconds:00}"+(precise?$".{t.Milliseconds:000}":"");
    }
    private static string CardName(Card c) => (c.Rank switch {1=>"Ace",11=>"Jack",12=>"Queen",13=>"King",_=>Ranks[c.Rank]})+" of "+Suits[c.Suit];
    private static RectangleF R(float x,float y,float w,float h)=>new(x,y,w,h);
    private static RectangleF Pad(RectangleF r,float delta)=>RectangleF.Inflate(r,delta,delta);
    private static RectangleF Shift(RectangleF r,float x,float y)=>R(r.X+x,r.Y+y,r.Width,r.Height);
    private static PointF Center(RectangleF r)=>new(r.X+r.Width/2,r.Y+r.Height/2);
    private Graphics g=null!;
    private float W,H,scale=1;
    private readonly Dictionary<(int,bool,bool),Font> fonts=new();
    private readonly Dictionary<string,Bitmap> icons=new();
    private readonly Dictionary<string,Bitmap> cards=new();
    private readonly Dictionary<Color,ImageAttributes> tints=new();
    private readonly Queue<string> fifo=new();
    private readonly ZipArchive art=new(Assembly.GetExecutingAssembly().GetManifestResourceStream("Art.zip")!);
    private int ImageCount=>icons.Count+cards.Count;
    private readonly List<(string key,RectangleF rect)> hits=new();
    private readonly StringFormat format=new(StringFormat.GenericTypographic){LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter};
    private readonly StringFormat paragraph=new(){Trimming=StringTrimming.Word};
    private Bitmap? felt;
    private int feltId=-1;
    private const int MaxCards=24;
    private Font Face(float size,bool bold=false,bool serif=false)
    {
        int px=(int)MathF.Round(size);
        var key=(px,bold,serif);
        if (!fonts.TryGetValue(key,out var font))
            fonts[key]=font=new Font(serif?"Georgia":"Segoe UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        return font;
    }
    private void Label(string text,RectangleF r,float size,Color color,bool bold=false,bool serif=false,StringAlignment align=StringAlignment.Center)
    {
        if (!g.IsVisible(r))return;
        using var b=new SolidBrush(color);
        format.Alignment=align;
        g.DrawString(text,Face(size,bold,serif),b,r,format);
    }
    private float Paragraph(string text,float x,float y,float w,float size,Color color)
    {
        var f=Face(size);
        var height=MathF.Ceiling(g.MeasureString(text,f,new SizeF(w,5000),paragraph).Height)+3;
        using var b=new SolidBrush(color);
        g.DrawString(text,f,b,R(x,y,w,height),paragraph);
        return height;
    }
    private static GraphicsPath Shape(RectangleF r,float radius)
    {
        var p=new GraphicsPath();
        var d=Math.Min(Math.Min(r.Width,r.Height),radius*2);
        if (d<1){p.AddRectangle(r);return p;}
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);
        p.CloseFigure();
        return p;
    }
    private void Box(RectangleF r,float radius,Color fill,Color? line=null,float stroke=1)
    {
        if (!g.IsVisible(r)||r.Width<=0||r.Height<=0)return;
        using var path=Shape(r,radius);
        if (fill.A>0){using var b=new SolidBrush(fill);g.FillPath(b,path);}
        if(line.HasValue){using var pen=new Pen(line.Value,stroke);g.DrawPath(pen,path);}
    }
    private void Gradient(RectangleF r,float radius,Color a,Color b,Color? edge=null)
    {
        using var brush=new LinearGradientBrush(r,a,b,80f);
        using var path=Shape(r,radius);
        g.FillPath(brush,path);
        if(edge!=null){using var p=new Pen(edge.Value);g.DrawPath(p,path);}
    }
    private void Line(float x1,float y1,float x2,float y2,Color color,float width=1)
    {
        using var p=new Pen(color,width);g.DrawLine(p,x1,y1,x2,y2);
    }
    private Bitmap BitmapFor(string name,bool small=false)
    {
        var cache=small?icons:cards;
        if(cache.TryGetValue(name,out var img))return img;
        using var stream=art.GetEntry(name+".png")!.Open();
        using var source=new Bitmap(stream);
        int w=small?source.Width:180,h=small?source.Height:252;
        img=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        using(var canvas=Graphics.FromImage(img)){
            canvas.InterpolationMode=InterpolationMode.HighQualityBicubic;
            canvas.DrawImage(source,new Rectangle(0,0,w,h));
        }
        if(!small){
            if(fifo.Count>=MaxCards){var discard=fifo.Dequeue();cards[discard].Dispose();cards.Remove(discard);}
            fifo.Enqueue(name);
        }
        return cache[name]=img;
    }
    private void Symbol(string name,RectangleF r,Color color)
    {
        if(!g.IsVisible(r))return;
        var img=BitmapFor(name.StartsWith("suit-")||name=="logo"?name:"icon-"+name,true);
        if(name=="logo"){g.DrawImage(img,r);return;}
        if(!tints.TryGetValue(color,out var tint)){
            tint=new ImageAttributes();
            tint.SetColorMatrix(new ColorMatrix{Matrix00=color.R/255f,Matrix11=color.G/255f,Matrix22=color.B/255f,Matrix33=color.A/255f});
            tints.Add(color,tint);
        }
        g.DrawImage(img,Rectangle.Round(r),0,0,img.Width,img.Height,GraphicsUnit.Pixel,tint);
    }
    private void Hit(string key,RectangleF r)
    {
        if(clipHits.HasValue)r=RectangleF.Intersect(r,clipHits.Value);
        if(r.Width>0 && r.Height>0)hits.Add((key,r));
    }
    private bool Hot(string key)=>hover==key||focusKey==key;
    private void Button(string key,string text,RectangleF r,bool primary=false,string? icon=null)
    {
        Hit(key,r);
        bool hot=Hot(key);
        if(primary){
            Box(Shift(r,0,2),10,RGB(0xa87939));
            Gradient(r,10,RGB(hot?0xffedbb:0xffe2a4),RGB(hot?0xf5d084:0xe7b763),Fade(Ink,175));
        }else Box(r,10,Fade(Color.White,hot?32:10),hot?Gold:Edge);
        var color=primary?RGB(0x29291d):Ink;
        ActionText(icon,text,r,15,color,true);
    }
    private void ActionText(string? icon,string text,RectangleF r,float size,Color color,bool bold=false)
    {
        if(icon!=null){
            float d=size*1.35f;
            float start=r.X+(r.Width-d-(text.Length>0?8+g.MeasureString(text,Face(size,bold),999,format).Width:0))/2;
            Symbol(icon,R(start,r.Y+(r.Height-d)/2,d,d),color);
            r=Shift(r,(d+8)/2,0);
        }
        if(text.Length>0)Label(text,r,size,color,bold);
    }
    private void Tool(string key,RectangleF r,string icon,string label="",bool enabled=true)
    {
        if(enabled)Hit(key,r);
        if(Hot(key)&&enabled)Box(r,9,Fade(Color.White,17));
        ActionText(icon,label,r,15,!enabled?Fade(Ink,100):Hot(key)?Gold:Ink);
    }
    private string Sprite(int rank,int suit,bool large=false)=>
        (large?"large-":"face-")+(rank>10?Decks[prefs.Deck]:"base")+"-"+rank+"-"+suit;
    private void SmallCard(int rank,int suit,RectangleF r,bool covered)
    {
        CardImage(new(0,rank,suit,true),r,covered?r.Width*.35f:0,false);
    }
    private void CardImage(Card c,RectangleF r,float peek=0,bool? big=null)
    {
        if(!g.IsVisible(r))return;
        float radius=r.Width*.066f;
        if(!prefs.Flat){
            if(peek==0){
                Box(Shift(Pad(r,3),0,5),radius+2,Fade(Color.Black,19));
                Box(Shift(Pad(r,1),0,4),radius+1,Fade(Color.Black,31));
            }
            Box(Shift(r,0,4),radius,Fade(Color.Black,52));
        }
        Box(Shift(r,0,1.8f),radius,RGB(0xb4ad99));
        if(c.Up && peek>0){
            Box(r,radius,RGB(0xfffcf4),Fade(Color.Black,27));
            float font=MathF.Min(peek*.88f,r.Width*((prefs.Large||r.Width<74)?.35f:.245f));
            var color=RGB(c.Suit is 1 or 2?0xb92f2d:0x20262a);
            float left=r.X+.07f*r.Width;
            Label(Ranks[c.Rank],R(left,r.Y-1,font*1.48f,peek+1),Math.Max(9,font),color,true,false,StringAlignment.Near);
            Symbol("suit-"+c.Suit,R(left+font*(c.Rank==10?1.14f:.66f),r.Y+(peek-font*.94f)/2,font*1.19f,font*.94f),color);
        }else{
            var image=BitmapFor(c.Up?Sprite(c.Rank,c.Suit,big??(prefs.Large||r.Width<74)):"back-"+Decks[prefs.Deck]);
            g.DrawImage(image,r);
        }
    }
    private static readonly int[][] Palette=[[0x147b60,0x09604b,0x03382f],[0x235882,0x153e63,0x0a233e],[0x873748,0x612338,0x341521],[0x455462,0x303d4b,0x141d27]];
    private void DrawFelt()
    {
        if(felt==null||feltId!=prefs.Felt){
            felt?.Dispose();
            feltId=prefs.Felt;
            var colors=Palette[feltId].Select(RGB).ToArray();
            const int w=780,h=512;
            var random=new Random(742);
            felt=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
            var area=felt.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            var row=new int[w];
            for(int y=0;y<h;y++){
                for(int x=0;x<w;x++){
                    float dx=x/(float)w-.5f,dy=y/(float)h-.4f;
                    float pos=Math.Min(1.999f,2.6f*MathF.Sqrt(dx*dx+dy*dy));
                    int i=(int)pos; float f=pos-i;
                    int noise=random.Next(-7,8);
                    int Mix(int a,int b)=>Math.Clamp((int)(a+(b-a)*f)+noise,0,255);
                    var a=colors[i];var b=colors[i+1];
                    row[x]=Color.FromArgb(Mix(a.R,b.R),Mix(a.G,b.G),Mix(a.B,b.B)).ToArgb();
                }
                System.Runtime.InteropServices.Marshal.Copy(row,0,area.Scan0+y*area.Stride,w);
            }
            felt.UnlockBits(area);
        }
        g.DrawImage(felt,R(-1,-1,W+2,H+2));
    }
    private void DisposeArt()
    {
        foreach(var v in cards.Values)v.Dispose();
        foreach(var v in icons.Values)v.Dispose();
        foreach(var v in fonts.Values)v.Dispose();
        foreach(var v in tints.Values)v.Dispose();
        felt?.Dispose();art.Dispose();format.Dispose();paragraph.Dispose();
    }
}
