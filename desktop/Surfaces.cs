namespace SolitaireDesktop;

internal sealed partial class MainForm
{
    private void DrawHeader()
    {
        float h=TopBar,pad=Math.Clamp(W*.037f,18,84);
        Gradient(R(0,0,W,h),0,RGB(0x0d392f),RGB(0x092c26));
        Line(0,h,W,h,Fade(Gold,86));
        float logo=Math.Clamp(W*.024f,26,42);
        var brand=R(pad,0,logo*6,h);
        Hit("home",brand);
        Symbol("logo",R(pad,(h-logo*1.1f)/2,logo,logo*1.1f),Ink);
        Label("Solitaire",R(pad+logo+9,0,logo*4.8f,h),logo,Hot("home")?Gold:Ink,true,true,StringAlignment.Near);
        if(!home){
            float tab=Math.Clamp(W*.106f,112,180);
            for(int i=0;i<3;i++){
                string key="mode:"+Modes[i];
                var r=R((W-3*tab)/2+i*tab,0,tab,h);
                bool active=game.State.Mode==Modes[i];
                Hit(key,r);
                if(active||Hot(key))Box(r,0,Fade(Gold,14));
                if(active)Line(r.X+5,h-1,r.Right-5,h-1,Gold,3);
                ActionText(Modes[i],NameOf(Modes[i]),r,Math.Clamp(W*.0115f,14,18),active||Hot(key)?Gold:Ink,true);
            }
        }
        float x=W-pad;
        if(!home){x-=40;Tool("help",R(x,h/2-21,42,42),"help");x-=8;}
        bool words=home||W>1020;
        x-=words?112:42;
        Tool("records",R(x,h/2-21,words?112:42,42),"trophy",words?"Records":"");
        x-=words?100:48;
        Tool("decks",R(x,h/2-21,words?100:42,42),"decks",words?"Decks":"");
    }

    private void DrawHome()
    {
        float width=Math.Min(1100,W*.91f),gap=Math.Clamp(W*.02f,15,32);
        float tile=(width-gap*2)/3;
        float area=H-TopBar, h=Math.Clamp(area*.66f,300,500);
        float heading=Math.Clamp(area*.2f,72,166);
        float y=TopBar+(area-h-heading)/2+heading-5;
        if(heading>105){
            float cy=y-heading+15;
            Line(W/2-98,cy,W/2-31,cy,Fade(Gold,145));Line(W/2+31,cy,W/2+98,cy,Fade(Gold,145));
            Symbol("logo",R(W/2-16,cy-17,32,34),Ink);
        }
        Label("Choose a game",R(0,y-heading*.76f,W,heading*.58f),Math.Clamp(heading*.385f,31,54),RGB(0xfff3d4),false,true);
        (int rank,int suit)[][] artSets=[[(13,3),(12,2),(11,0)],[(1,0),(1,1),(1,3),(1,2)],[(9,3),(8,3),(7,3)]];
        string[] descriptions=["Draw three · One deck","Four free cells · One deck","One, two, or four suits"];
        for(int i=0;i<3;i++){
            string mode=Modes[i],key="play:"+mode;
            bool hot=Hot(key);
            float x=(W-width)/2+i*(tile+gap), top=y-(hot?4:0);
            var r=R(x,top,tile,h);
            Hit(key,r);
            Box(Shift(Pad(r,2),0,7),24,Fade(Dark,65));
            Gradient(r,22,RGB(0x194e41),RGB(0x092e28),Fade(Gold,hot?210:100));
            Tool("guide:"+mode,R(r.Right-43,r.Y+9,34,34),"help");
            var fan=artSets[i];
            float cw=Math.Min(Math.Min(tile*.276f,h*.195f),98),ch=1.4f*cw;
            for(int k=0;k<fan.Length;k++){
                float spread=k-(fan.Length-1)*.5f;
                var transform=g.Save();
                g.TranslateTransform(x+tile/2+cw*spread*.34f,top+h*.363f+Math.Abs(spread)*.055f*cw);
                g.RotateTransform(spread*(hot?18:15));
                SmallCard(fan[k].rank,fan[k].suit,R(-cw/2,-ch*.94f,cw,ch),false);
                g.Restore(transform);
            }
            Label(NameOf(mode),R(x,top+h*.444f,tile,h*.097f),Math.Clamp(tile*.107f,26,38),Ink,false,true);
            var progress=game.Progress(mode);
            bool resume=progress is {Started:true,Result:"playing"};
            Label(resume?$"{progress!.Count} moves · {Clock(progress.Elapsed)}":descriptions[i],R(x,top+h*.545f,tile,h*.07f),14,Muted);
            var pill=R(x+tile*.28f,top+h*.655f,tile*.44f,Math.Min(44,h*.107f));
            Box(pill,pill.Height/2,hot?Gold:Fade(Ink,4),Fade(Gold,130));
            Label(resume?"Resume":"Play",Shift(pill,-10,0),15,hot?Pine:Gold,true);
            Symbol("arrow",R(pill.Right-30,Center(pill).Y-7,14,14),hot?Pine:Gold);
            float divider=top+h*.8f;
            Line(x,divider,r.Right,divider,Edge);
            var stats=game.Stats(mode);
            int played=stats.Wins+stats.Losses;
            string[] names=["Wins","Losses","Win rate"];
            string[] values=[stats.Wins.ToString(),stats.Losses.ToString(),played==0?"—":$"{stats.Wins*100d/played:0}%"];
            for(int k=0;k<3;k++){
                float dx=x+tile*k/3;
                if(k!=0)Line(dx,divider+h*.05f,dx,divider+h*.15f,Edge);
                Label(values[k],R(dx,divider+h*.031f,tile/3,h*.082f),20,Ink,true);
                Label(names[k],R(dx,divider+h*.104f,tile/3,h*.067f),13,Muted);
            }
        }
    }
    private void DrawDock()
    {
        float cy=H-BottomBar*.55f, width=Math.Min(790,W-126), h=Math.Clamp(BottomBar*.73f,62,81);
        float left=(W-width)/2;
        bool compact=width<705;
        var dock=R(left,cy-h/2,width,h);
        Box(Shift(dock,0,5),20,Fade(Color.Black,48));
        Gradient(dock,19,RGB(0x0d392f),RGB(0x092d27),Fade(Ink,62));
        for(int i=0;i<2;i++){
            var r=R(i==0?W*.035f:W-W*.035f-42,cy-21,42,42);
            if(W<900)r.X=i==0?10:W-52;
            Box(r,21,Fade(Dark,50),Edge);
            Tool(i==0?"sound":"expand",r,i==0?(prefs.Sound?"sound":"muted"):(fullScreen?"shrink":"expand"));
        }
        float m=left+20;
        void Counter(string label,string value,string icon){
            if(!compact){Symbol(icon,R(m,cy-11,22,22),Muted);m+=31;}
            Label(label,R(m,cy-22,84,18),11,Muted,true,false,StringAlignment.Near);
            Label(value,R(m,cy-5,90,26),value.Length>6?15:18,Ink,true,false,StringAlignment.Near);
            m+=compact?74:83;
        }
        Counter("TIME",Clock(game.Elapsed),"clock");
        Counter("MOVES",game.Count.ToString(),"moves");
        float newWidth=compact?119:148;
        var deal=R(dock.Right-newWidth-14,cy-22,newWidth,44);
        Button("deal","New deal",deal,true,"shuffle");
        float step=(deal.X-18-m)/3;
        Line(m,cy-18,m,cy+18,Edge);
        Tool("undo",R(m+4,cy-22,step-8,44),"undo","Undo",game.CanUndo);
        Tool("redo",R(m+step+4,cy-22,step-8,44),"redo","Redo",game.CanRedo);
        Tool("hint",R(m+step*2+4,cy-22,step-8,44),"hint","Hint",game.Result=="playing");
        Line(deal.X-18,cy-18,deal.X-18,cy+18,Edge);
        float sy=dock.Top-37;
        if(game.Result!="playing"||canFinish){
            var r=R(W/2-90,sy,180,31);
            Box(r,16,Dark,Fade(Gold,120));
            Tool(canFinish?"finish":"end",r,"play",canFinish?"Finish game":"See result");
        }else if(game.State.Mode=="freecell"){
            var stats=game.Stats("freecell");
            Tool("identity",R(W/2-156,sy,170,31),"info","CRC "+game.State.Crc);
            Tool("records",R(W/2+15,sy,141,31),"trophy",$"W/L  {stats.Wins} : {stats.Losses}");
        }else if(game.State.Mode=="spider"){
            var s=game.State;
            Tool("deal-info",R(W/2-140,sy,280,31),"info",$"{s.Suits} suit{(s.Suits>1?"s":"")}  ·  {s.Completed.Count} of 8 runs");
        }else if(game.Assisted)Tool("records",R(W/2-150,sy,300,31),"info","Draw 1 used · Separate records");
    }
}
