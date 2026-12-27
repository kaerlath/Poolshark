using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private static void PokerLabel(ImDrawListPtr dl,string text,Vector2 center,float size,uint color)
    {
        float scale=size/ImGui.GetFontSize();
        var bounds=ImGui.CalcTextSize(text)*scale;
        dl.AddText(ImGui.GetFont(),size,center-bounds*.5f,color,text);
    }

    // Draw the suits directly, so neither Dalamud's font atlas nor a card-art pack is required.
    private static void PokerSuit(ImDrawListPtr dl,int suit,Vector2 p,float s,uint color)
    {
        Vector2 P(float x,float y)=>p+new Vector2(x,y)*s;
        switch(suit)
        {
            case 0:
                dl.AddCircleFilled(P(0,-.43f),.45f*s,color,14);
                dl.AddCircleFilled(P(-.40f,.09f),.43f*s,color,14);
                dl.AddCircleFilled(P(.40f,.09f),.43f*s,color,14);
                dl.AddTriangleFilled(P(0,-.27f),P(-.34f,.81f),P(.34f,.81f),color);
                break;
            case 1:
                dl.AddQuadFilled(P(0,-.96f),P(.73f,0),P(0,.96f),P(-.73f,0),color);
                break;
            case 2:
                dl.AddCircleFilled(P(-.34f,-.30f),.47f*s,color,16);
                dl.AddCircleFilled(P(.34f,-.30f),.47f*s,color,16);
                dl.AddTriangleFilled(P(-.76f,-.17f),P(.76f,-.17f),P(0,.89f),color);
                break;
            default:
                dl.AddCircleFilled(P(-.33f,.18f),.45f*s,color,16);
                dl.AddCircleFilled(P(.33f,.18f),.45f*s,color,16);
                dl.AddTriangleFilled(P(-.74f,.06f),P(.74f,.06f),P(0,-.96f),color);
                dl.AddTriangleFilled(P(0,.04f),P(-.33f,.86f),P(.33f,.86f),color);
                break;
        }
    }
    private static void PokerDrawCard(ImDrawListPtr dl,Vector2 p,float w,int card)
    {
        float h=w*1.39f,r=w*.067f;
        Vector2 P(float x,float y)=>p+new Vector2(w*x,h*y);
        var far=P(1,1);
        if(card==-2)
        {
            dl.AddRectFilled(p,far,0x443c715c,r);
            dl.AddRect(p,far,0x809ec6aa,r);
            return;
        }
        dl.AddRectFilled(p+new Vector2(2,3),far+new Vector2(2,3),0x80120c0a,r);
        dl.AddRectFilled(p,far,0xffefeeea,r);
        if(card<0)
        {
            dl.AddRectFilled(P(.065f,.047f),P(.935f,.953f),0xff6b3d2d,r*.65f);
            dl.AddRect(P(.12f,.085f),P(.88f,.915f),0xffb88151,r*.5f);
            for(int row=1;row<=5;row++)for(int col=1;col<=3;col++)
                PokerSuit(dl,1,P(col*.2f+.1f,row*.141f+.075f),w*.067f,0xff956344);
            PokerSuit(dl,1,P(.50f,.50f),w*.18f,0xffffcf8d);
            return;
        }
        int suit=card/13,rank=card%13;
        var label=rank==8?"10":"23456789TJQKA"[rank].ToString();
        uint ink=suit is 1 or 2?0xff3930b7:0xff252522;
        PokerLabel(dl,label,P(.23f,.19f),w*.34f,ink);
        PokerLabel(dl,label,P(.77f,.81f),w*.29f,ink);
        PokerSuit(dl,suit,P(.77f,.19f),w*.115f,ink);
        PokerSuit(dl,suit,P(.23f,.81f),w*.115f,ink);
        if(rank is >=9 and <=11)
        {
            dl.AddRectFilled(P(.23f,.33f),P(.77f,.67f),0xffdec3a0,r);
            dl.AddRect(P(.23f,.33f),P(.77f,.67f),ink,r);
            PokerSuit(dl,suit,P(.50f,.50f),w*.22f,ink);
            dl.AddLine(P(.34f,.62f),P(.66f,.38f),0xff3c7ab8,w*.045f);
        }
        else if(rank==12) PokerSuit(dl,suit,P(.50f,.50f),w*.28f,ink);
        else
        {
            int n=rank+2;
            float pip=w*(n>=8?.066f:.079f);
            void Pip(float x,float y)=>PokerSuit(dl,suit,P(x,y),pip,ink);
            void Pair(float y){Pip(.35f,y);Pip(.65f,y);}
            if(n is 2 or 3)
            {
                Pip(.5f,.34f);Pip(.5f,.66f);
                if(n==3)Pip(.5f,.5f);
            }
            else
            {
                Pair(.32f);Pair(.68f);
                if(n is 6 or 7 or 8)Pair(.50f);
                if(n is 9 or 10){Pair(.44f);Pair(.56f);}
                if(n is 5 or 9)Pip(.5f,.50f);
                if(n is 7 or 8 or 10)Pip(.5f,.41f);
                if(n is 8 or 10)Pip(.5f,.59f);
            }
        }
    }

    private int DrawPokerFelt(PokerView v,int seats,int viewer,float unit,bool connected,int? playSeconds,long now)
    {
        bool showWinnerBanner=v.Variant!=PokerGame.Holdem&&v.Result.Length>0;
        if(showWinnerBanner)
        {
            var origin=ImGui.GetCursorScreenPos();
            float width=ImGui.GetContentRegionAvail().X;
            float textSize=Math.Clamp(width/42,20*unit,32*unit);
            var lines=new List<string>();
            foreach(var award in v.Result.Split(" · "))
            {
                string line="";
                foreach(var word in award.Split(' '))
                {
                    string next=line.Length==0?word:line+" "+word;
                    if(line.Length>0&&ImGui.CalcTextSize(next).X*textSize/ImGui.GetFontSize()>width-24*unit)
                    {lines.Add(line);line=word;}
                    else line=next;
                }
                lines.Add(line);
            }
            float pitch=textSize*1.16f;
            var extent=new Vector2(width,lines.Count*pitch+16*unit);
            var banner=ImGui.GetWindowDrawList();
            banner.AddRectFilled(origin,origin+extent,0xff221b18,7*unit);
            banner.AddRect(origin,origin+extent,Gold,7*unit,ImDrawFlags.None,2*unit);
            for(int i=0;i<lines.Count;i++)
                PokerLabel(banner,lines[i],origin+new Vector2(width/2,8*unit+(i+.5f)*pitch),textSize,Gold);
            ImGui.Dummy(extent);
        }
        var available=ImGui.GetContentRegionAvail();
        var size=new Vector2(Math.Max(1,available.X),Math.Clamp(available.Y-42*unit,170*unit,available.X*.68f));
        var start=ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##poker-felt",size);
        var mouse=ImGui.GetIO().MousePos;
        bool pointAtSeat=viewer<0&&connected&&ImGui.IsItemHovered();
        bool click=pointAtSeat&&ImGui.IsItemClicked();
        int chosen=-1;
        var dl=ImGui.GetWindowDrawList();
        var mid=start+size*.5f;
        float w=size.X,h=size.Y;
        float font=Math.Clamp(Math.Min(w/64,h/31),9*unit,20*unit);
        dl.PushClipRect(start,start+size,true);
        var inset=new Vector2(w*.024f,h*.025f);
        var a=start+inset; var b=start+size-inset;
        var rail=Math.Min(h*.31f,w*.21f);
        dl.AddRectFilled(a+new Vector2(0,5*unit),b+new Vector2(0,5*unit),0x99211313,rail);
        dl.AddRectFilled(a,b,0xff362923,rail);
        dl.AddRect(a,b,0xff907055,rail,ImDrawFlags.None,2*unit);
        var trim=new Vector2(w*.010f,h*.021f);
        dl.AddRectFilled(a+trim,b-trim,0xff26382a,rail);
        dl.AddRect(a+trim,b-trim,0xffb09055,rail,ImDrawFlags.None,1.5f*unit);
        dl.AddRectFilled(a+trim*2,b-trim*2,0xff24553b,rail);
        dl.AddRect(a+trim*3,b-trim*3,0xff457c58,rail,ImDrawFlags.None,1*unit);
        dl.AddRectFilled(mid-new Vector2(w*.24f,h*.205f),mid+new Vector2(w*.24f,h*.205f),0x87304528,h*.11f);
        float cardW=Math.Min(w*.067f,h*.145f),gap=cardW*.13f;
        float span=5*cardW+4*gap;
        var row=mid-new Vector2(span*.5f,cardW*.64f);
        if(v.Variant!=PokerGame.Holdem){
            var cards=v.Hole??Array.Empty<int>();
            bool shared=v.Board.Length==1;
            int count=cards.Length+v.Board.Length;
            float cw=Math.Min(cardW,w*.385f/Math.Max(1,count));
            for(int j=0;j<count;j++){
                var at=mid+new Vector2((j-(count-1)*.5f)*cw*1.08f-cw*.5f,-cw*.67f);
                if(j==cards.Length&&shared)PokerLabel(dl,"SHARED",at+new Vector2(cw*.5f,-font*.48f),font*.62f,Gold);
                PokerDrawCard(dl,at,cw,j<cards.Length?cards[j]:v.Board[0]);
                if(v.Street==PokerStreet.Exchange&&viewer==v.Actor&&(discardMask&(1<<j))!=0)
                    dl.AddRect(at,at+new Vector2(cw,cw*1.39f),CircuitCyan,3*unit,0,3*unit);
            }
            if(count==0)PokerLabel(dl,v.Variant.Title(),mid,font*1.5f,Gold);
        }
        else for(int i=0;i<5;i++)PokerDrawCard(dl,row+new Vector2(i*(cardW+gap),0),cardW,i<v.Board.Length?v.Board[i]:-2);
        PokerLabel(dl,$"HAND {v.Hand}  /  {(v.Hand==0?"WAITING FOR DEAL":v.Variant==PokerGame.Draw&&v.Street==PokerStreet.Preflop?"OPENING BET":v.Street.ToString().ToUpperInvariant())}",mid-new Vector2(0,h*.17f),font*.90f,0xffcfe6db);
        if(!showWinnerBanner)PokerLabel(dl,v.Result.Length>0?v.Result:$"POT  {v.Pot:N0}",mid+new Vector2(0,h*.167f),font*(v.Result.Length>0?.87f:1.18f),0xffa7dfff);

        var order=Enumerable.Range(0,seats).Where(i=>v.Seats[i]?.InHand==true)
            .OrderBy(i=>(i-v.Button+seats-1)%seats).ToArray();
        int smallBlind=order.Length<2?-1:order.Length==2?v.Button:order[0];
        int bigBlind=order.Length<2?-1:order.Length==2?order[0]:order[1];
        for(int seat=0;seat<seats;seat++)
        {
            var s=v.Seats[seat];
            double angle=2*Math.PI*(seat-Math.Max(0,viewer))/seats;
            var direction=new Vector2((float)Math.Sin(angle),(float)Math.Cos(angle));
            var p=mid+direction*new Vector2(w*.346f,h*.382f);
            float pw=Math.Min(w*(seats>=8?.139f:.17f),font*10.4f),ph=font*2.43f;
            var plateA=p-new Vector2(pw,ph)*.5f;
            var plateB=p+new Vector2(pw,ph)*.5f;
            bool turn=seat==v.Actor, own=seat==viewer;
            bool hovered=(s is null||s.Bot)&&pointAtSeat&&mouse.X>=plateA.X&&mouse.X<=plateB.X&&mouse.Y>=plateA.Y&&mouse.Y<=plateB.Y;
            if(hovered)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                if(click)chosen=seat;
            }
            uint edge=hovered?0xffa7dfff:turn?0xff81d6ff:own?0xffcdb66e:0xff668674;
            dl.AddRectFilled(plateA+new Vector2(1,3),plateB+new Vector2(1,3),0x80201f19,6*unit);
            dl.AddRectFilled(plateA,plateB,turn?0xff334b42:s is null?0xff2d4534:0xff2d2d25,6*unit);
            dl.AddRect(plateA,plateB,edge,6*unit,ImDrawFlags.None,turn?2*unit:1*unit);
            dl.PushClipRect(plateA+new Vector2(4,0),plateB-new Vector2(4,0),true);
            PokerLabel(dl,hovered?"TAKE SEAT":s?.Name??"OPEN SEAT",p-new Vector2(0,font*.51f),font*.90f,s is null?0xffb6cab7:0xfff0f3eb);
            string status=s is null?$"Seat {seat+1}":$"{s.Stack:N0} chips{(s.Folded?" · Fold":s.InHand&&s.Stack==0&&v.Actor>=0?" · All-in":!s.InHand&&v.Actor>=0?" · Waiting":turn?" · Turn":"")}";
            PokerLabel(dl,status,p+new Vector2(0,font*.58f),font*.71f,turn?edge:0xffc3cfb8);
            dl.PopClipRect();
            if(s is null)continue;

            var pc=own&&connected?v.Hole:s.Revealed;
            bool backs=pc is null&&s.InHand&&!s.Folded&&v.Actor>=0;
            float small=own?Math.Min(cardW*.82f,h*.113f):Math.Min(cardW*.58f,h*.086f);
            float sh=small*1.39f;
            Vector2 cp=p;
            if(Math.Abs(direction.Y)>.58f)
                cp.Y-=MathF.Sign(direction.Y)*(ph*.5f+sh*.51f+4*unit);
            else cp.X-=MathF.Sign(direction.X)*(pw*.5f+small*1.13f+5*unit);
            int shown=pc?.Length??(v.Variant==PokerGame.Draw?5:2);
            if(shown>2){small=Math.Min(small,pw/shown);sh=small*1.39f;}
            if(pc is {Length:>0}||backs)
            {
                bool urgent=turn&&connected&&playSeconds is <=10&&s.InHand&&!s.Folded;
                float pulse=urgent?.5f-.5f*MathF.Cos((now%1000)*MathF.Tau/1000f):0;
                for(int j=0;j<shown;j++)
                {
                    var cardPos=cp+new Vector2((j-shown*.5f)*small*1.02f,-sh*.5f);
                    PokerDrawCard(dl,cardPos,small,pc?[j]??-1);
                    if(urgent)
                    {
                        var far=cardPos+new Vector2(small,sh);
                        float corner=small*.067f;
                        uint wash=ImGui.ColorConvertFloat4ToU32(new Vector4(1,.10f,.08f,.09f+.23f*pulse));
                        uint border=ImGui.ColorConvertFloat4ToU32(new Vector4(1,.16f,.13f,.70f+.30f*pulse));
                        dl.AddRectFilled(cardPos,far,wash,corner);
                        dl.AddRect(cardPos,far,border,corner,ImDrawFlags.None,Math.Max(1.5f*unit,small*.05f));
                    }
                }
            }
            if(v.Button==seat)
            {
                var badge=plateA+new Vector2(0,ph*.28f);
                dl.AddCircleFilled(badge,font*.53f,0xffe3e5db);
                PokerLabel(dl,"D",badge,font*.65f,0xff292722);
            }
            if(v.Variant is PokerGame.Holdem or PokerGame.Draw && (seat==smallBlind||seat==bigBlind))
            {
                bool big=seat==bigBlind;
                var badge=plateA+new Vector2(0,ph*.76f);
                dl.AddCircleFilled(badge,font*.53f,big?0xff76c2f0:0xffb89c62);
                PokerLabel(dl,big?"BB":"SB",badge,font*.53f,0xff292722);
            }
            if(s.Bet>0)
            {
                var chip=plateB-new Vector2(0,ph*.25f);
                dl.AddCircleFilled(chip+new Vector2(0,2),font*.49f,0xff523b45);
                dl.AddCircleFilled(chip,font*.49f,0xff5854bd);
                dl.AddCircle(chip,font*.36f,0xffcee4f3,16,1);
                PokerLabel(dl,s.Bet.ToString("N0"),chip+new Vector2(font*.88f,font*.80f),font*.71f,0xffdbedf3);
            }
        }
        dl.PopClipRect();
        return chosen;
    }
}

