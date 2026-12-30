using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private void TickLocalBoardBot()
    {
        if(localBoard is not {Finished:false,ActionSeat:>0} game){boardBotDue=0;return;}
        long now=Environment.TickCount64;
        if(boardBotDue==0){
            int delay=450;
            if(BoardGame.TrickGame(selectedBoardGame)){
                var table=game.View(-1).CardTable!;
                delay=table.Settled?4200:table.Center.Length==0&&table.Trick!.Winner>=0?1650:650;
            }
            boardBotDue=now+delay;return;
        }
        if(now<boardBotDue||now<boardDiceRollUntil)return;
        var kind=game.View(-1).Kind;
        if(kind==BoardGameKind.FiveDice&&now<diceAnimationEnd)return;
        if(kind==BoardGameKind.Mystery&&now-caseRollStarted<CaseRollDuration)return;
        if(kind==BoardGameKind.Guild&&(now-guildDiceAt<950||now-guildMoveAt<1750))return;
        if(kind==BoardGameKind.BrightTrial&&now<trialRollEnds)return;
        if(kind==BoardGameKind.Wyrms&&now<wyrmAnimationEnds)return;
        if(kind==BoardGameKind.AetherFour&&now<fourAnimationEnds)return;
        if(boardBotTask is null)
        {
            var skill=boardBotSkill;
            boardBotTask=Task.Run(()=>game.ChooseBotMove(skill,Random.Shared));
            return;
        }
        if(!boardBotTask.IsCompleted)return;
        try
        {
            if(!game.Apply(game.ActionSeat,WithDiceStyle(boardBotTask.GetAwaiter().GetResult()),out var error))boardError=error;
        }
        catch(Exception){boardError="The computer could not complete its turn.";}
        finally {boardBotTask=null;boardBotDue=0;}
    }

    private static (uint Fill,uint Edge) ColorMatchPalette(int color)=>color switch
    {
        0=>(0xff493992,0xffaba1f3),1=>(0xff1e568b,0xff8ed4f5),
        2=>(0xff577328,0xffb8e09b),3=>(0xff994b42,0xfffba48f),_=>(0xff493b31,0xffc7aa94)
    };

    private static string ColorRank(ColorCard card)=>card.Kind switch
    {
        ColorCardKind.Number=>card.Number.ToString(),ColorCardKind.DrawTwo=>"+2",
        ColorCardKind.Burst=>"+4",_=>card.Kind.ToString()
    };

    private (string Game,int Card) shownColorDiscard;
    private long colorDiscardTime;

    private void DrawColorMatch(BoardGameView state,int viewer,bool waiting,bool canAct,float unit,
        string game,Func<int,string> player,Action<BoardMove> act)
    {
        if(state.ColorMatch is not { } v)return;
        if(shownColorDiscard!=(game,v.Top.Id))
        {
            colorDiscardTime=shownColorDiscard.Game==game?Environment.TickCount64:0;
            shownColorDiscard=(game,v.Top.Id);
        }
        if(!canAct||v.Playable?.Contains(pendingWild)!=true)pendingWild=-1;
        DisplayHeading(BoardGame.GemsTitle);
        string turn=state.Finished
            ?state.Winners.Length==0?"Match complete":state.Winners.Length>1?"Tie":state.Winners[0]==viewer?"You win":$"{player(state.Winners[0])} wins"
            :waiting?"Waiting for players":state.Turn==viewer?"Your turn":$"{player(state.Turn)} to play";
        var accent=state.Finished?0xffa4dcff:CircuitCyan;
        ImGui.PushStyleColor(ImGuiCol.ChildBg,state.Finished?0xff212d39:0xff3a2b1a);
        ImGui.PushStyleColor(ImGuiCol.Border,accent);
        if(ImGui.BeginChild("##color-status",new(0,ImGui.GetTextLineHeight()*2+16*unit),true))
        {
            using(fonts.Display?.Push())ImGui.TextColored(ImGui.ColorConvertU32ToFloat4(accent),turn);
            ImGui.TextUnformatted($"{BoardGame.ColorName(v.Color)} active  ·  {(v.Direction==1?"Clockwise":"Counterclockwise")}");
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(2);

        if(ImGui.BeginChild("##color-match-content",Vector2.Zero,false))
        {
            float width=ImGui.GetContentRegionAvail().X;
            float height=ImGui.GetContentRegionAvail().Y;
            var roster=Enumerable.Range(0,state.SeatCount).Where(i=>i!=viewer)
                .Select(i=>$"{player(i)} · {(state.Conceded[i]?"Conceded":$"{v.HandCounts[i]} cards")}");
            ImGui.TextWrapped(string.Join("    |    ",roster));
            float cardWidth=Math.Clamp(Math.Min(width*.23f,height*.218f),83*unit,156*unit);
            cardWidth=Math.Min(cardWidth,width*.33f);
            DrawColorPiles(v,cardWidth,unit);
            ImGui.BeginDisabled(!canAct);
            if(CyanButton(v.DrawnCard is not null?"Pass on drawn card":"Draw card"))
                act(new(v.DrawnCard is not null?"pass":"draw"));
            ImGui.EndDisabled();
            if(state.Message.Length>0)ImGui.TextWrapped(state.Message);
            if(v.Hand is {Length:>0} hand)DrawColorHand(v,hand,canAct,width,unit,act);
            else if(viewer<0)ImGui.TextDisabled("Spectating · Hands are private.");
        }
        ImGui.EndChild();
    }

    private void DrawColorPiles(ColorMatchView view,float width,float unit)
    {
        float available=ImGui.GetContentRegionAvail().X;
        var p=ImGui.GetCursorScreenPos();
        var card=new Vector2(width,width*1.56f);
        float height=card.Y+73*unit;
        var draw=ImGui.GetWindowDrawList();
        draw.AddRectFilled(p,p+new Vector2(available,height),0xff3b3220,14*unit);
        draw.AddRect(p,p+new Vector2(available,height),0xff725d39,14*unit);
        draw.AddRect(p+new Vector2(5*unit),p+new Vector2(available-5*unit,height-5*unit),0xff554a31,10*unit);
        float offset=Math.Min(available*.24f,width*.88f);
        var deck=p+new Vector2(available*.5f-offset-width*.5f,36*unit);
        var discard=deck+new Vector2(offset*2,0);
        using(fonts.Display?.Push())
        {
            float font=ImGui.GetFontSize();
            PokerLabel(draw,"DRAW PILE",deck+new Vector2(width*.5f,-15*unit),font,0xffe9dcc4);
            PokerLabel(draw,"DISCARD PILE",discard+new Vector2(width*.5f,-15*unit),font,0xffe9dcc4);
            if(view.Deck>0)
            {
                DrawColorCardFace(draw,null,deck+new Vector2(9,6)*unit,card,unit);
                DrawColorCardFace(draw,null,deck+new Vector2(4,3)*unit,card,unit);
                DrawColorCardFace(draw,null,deck,card,unit);
            }
            else draw.AddRect(deck,deck+card,0xff72909a,8*unit);
            if(view.Previous is { } previous)
                DrawColorCardFace(draw,previous,discard+new Vector2(9,5)*unit,card,unit);
            float time=Math.Clamp((Environment.TickCount64-colorDiscardTime)/220f,0,1);
            float slide=(1-time)*(1-time);
            DrawColorCardFace(draw,view.Top,discard+new Vector2(14*slide,-11*slide)*unit,card,unit);
            float burstAge=(Environment.TickCount64-colorDiscardTime-145)/540f;
            if(view.Top.Kind==ColorCardKind.Burst&&colorDiscardTime!=0&&burstAge is >=0 and <1){
                var center=discard+card*.5f;
                for(int i=0;i<20;i++){
                    float a=MathF.Tau*i/20;
                    var dir=new Vector2(MathF.Cos(a),MathF.Sin(a));
                    float edgeDistance=.5f/Math.Max(Math.Abs(dir.X)/card.X,Math.Abs(dir.Y)/card.Y);
                    var tip=center+dir*(edgeDistance+width*.19f*burstAge);
                    uint tint=(ColorMatchPalette(i%4).Edge&0xffffff)|((uint)(240*(1-burstAge))<<24);
                    draw.AddLine(tip-dir*width*.105f,tip,tint,2*unit);
                    draw.AddCircleFilled(tip,2.5f*unit,tint,10);
                }
            }
            PokerLabel(draw,$"{view.Deck} cards left",deck+new Vector2(width*.5f,card.Y+18*unit),font*.91f,0xffe0d3bb);
            PokerLabel(draw,"Top discard",discard+new Vector2(width*.5f,card.Y+18*unit),font*.91f,0xffe0d3bb);
        }
        ImGui.Dummy(new(available,height));
    }

    private void DrawColorHand(ColorMatchView view,ColorCard[] hand,bool canAct,float available,float unit,Action<BoardMove> act)
    {
        ImGui.Spacing();
        AccentText($"YOUR HAND · {hand.Length} CARDS");
        if(hand.Length==2&&canAct)ImGui.Checkbox("Call last card",ref lastCardCall);
        if(pendingWild>=0&&canAct)
        {
            ImGui.TextUnformatted("Choose the active color");
            for(int color=0;color<4;color++)
            {
                if(color!=0)ImGui.SameLine();
                var (fill,edge)=ColorMatchPalette(color);
                ImGui.PushStyleColor(ImGuiCol.Button,fill);
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered,edge);
                if(ImGui.Button(BoardGame.ColorName(color)))
                {act(new("play",pendingWild,Color:color,LastCall:lastCardCall));pendingWild=-1;}
                ImGui.PopStyleColor(2);
            }
            if(ImGui.SmallButton("Cancel color choice"))pendingWild=-1;
        }
        float width=Math.Clamp((available-60*unit-2*ImGui.GetStyle().WindowPadding.X-6*unit)/7,91*unit,139*unit);
        var size=new Vector2(width,width*1.56f);
        ImGui.PushStyleColor(ImGuiCol.ChildBg,0xff292017);
        ImGui.PushStyleColor(ImGuiCol.Border,0xff6b5540);
        if(ImGui.BeginChild("##color-hand",new(0,size.Y+30*unit+ImGui.GetStyle().ScrollbarSize),true,ImGuiWindowFlags.HorizontalScrollbar))
        {
            ImGui.PushStyleColor(ImGuiCol.Button,0);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered,0);
            ImGui.PushStyleColor(ImGuiCol.ButtonActive,0);
            var playable=view.Playable?.ToHashSet();
            for(int i=0;i<hand.Length;i++)
            {
                if(i>0)ImGui.SameLine(0,10*unit);
                var card=hand[i];
                bool legal=canAct&&playable?.Contains(card.Id)==true;
                var p=ImGui.GetCursorScreenPos();
                ImGui.BeginDisabled(!legal);
                bool clicked=ImGui.Button($"##color-card-{card.Id}",size);
                ImGui.EndDisabled();
                bool highlighted=legal;
                var draw=ImGui.GetWindowDrawList();
                using(fonts.Display?.Push())DrawColorCardFace(draw,card,p,size,unit,highlighted);
                if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip($"{BoardGame.ColorName(card.Color)} {ColorRank(card)}{(legal?" · Playable":"")}");
                if(clicked&&legal)
                {
                    if(card.Wild)pendingWild=card.Id;
                    else {act(new("play",card.Id,LastCall:lastCardCall));pendingWild=-1;}
                }
            }
            ImGui.PopStyleColor(3);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(2);
        ImGui.TextWrapped("Match the active color or rank. Burst (+4) is wild and can be played regardless of the active color.");
    }

    private void DrawGemRank(ImDrawListPtr d,ColorCard c,Vector2 origin,Vector2 size)
    {
        const uint ivory=0xffdfffff, ink=0xff10091c, gold=0xff4482c6;
        float w=size.X;
        string title=c.Kind switch{
            ColorCardKind.Number=>BoardGame.ColorName(c.Color).ToUpperInvariant(),
            ColorCardKind.DrawTwo=>"DRAW TWO",ColorCardKind.Skip=>"SKIP",_=>"REVERSE"};
        float label=Math.Min(w*.133f,w*.71f*ImGui.GetFontSize()/Math.Max(1,ImGui.CalcTextSize(title).X));
        PokerLabel(d,title,origin+size*new Vector2(.5f,.89f),label,ivory);
        void Symbol(Vector2 center,float scale){
            if(c.Kind==ColorCardKind.Skip){
                float radius=.209f*scale;
                var diagonal=new Vector2(.707f,-.707f)*radius;
                foreach(uint shade in new[]{ink,ivory}){
                    float stroke=scale*(shade==ink?.084f:.052f);
                    d.AddCircle(center,radius,shade,36,stroke);
                    d.AddLine(center-diagonal,center+diagonal,shade,stroke);
                }
            }else if(c.Kind==ColorCardKind.Reverse){
                foreach(float sign in new[]{1f,-1f}){
                    Vector2 P(float x,float y)=>center+new Vector2(x,y)*(scale*sign);
                    var prev=P(-.24f,.035f);
                    for(int i=1;i<=12;i++){
                        float t=i/12f;
                        var next=P(-.24f+.35f*t,.035f-.31f*t+.15f*t*t);
                        d.AddLine(prev,next,ivory,scale*.066f);
                        prev=next;
                    }
                    d.AddTriangleFilled(P(.09f,-.235f),P(.265f,-.125f),P(.09f,-.015f),ivory);
                }
            }else{
                using var rankFont=(scale<w?fonts.GemCorner:fonts.GemRank)?.Push();
                string text=ColorRank(c);
                float font=Math.Min(scale*.66f,scale*.635f*ImGui.GetFontSize()/Math.Max(1,ImGui.CalcTextSize(text).X));
                PokerLabel(d,text,center+new Vector2(.012f,.036f)*scale,font,ink);
                PokerLabel(d,text,center+new Vector2(0,.018f)*scale,font,gold);
                PokerLabel(d,text,center,font,ivory);
            }
        }
        Symbol(origin+size*new Vector2(.5f,.449f),w);
        Symbol(origin+size*new Vector2(.141f,.124f),w*(c.Kind==ColorCardKind.Number?.35f:.29f));
    }

    private void DrawColorCardFace(ImDrawListPtr draw,ColorCard? card,Vector2 p,Vector2 size,float unit,bool highlighted=false)
    {
        var (fill,edge)=card is null?(0xff51402c,0xffcaaf7c):ColorMatchPalette(card.Color);
        float rounding=8*unit;
        draw.AddRectFilled(p+new Vector2(2,5)*unit,p+size+new Vector2(2,5)*unit,0x650f0e0c,rounding);
        bool special=card is null||card.Wild;
        if(ClassicArt(special?"gems-special":"gems-faces") is {} art)
        {
            Vector2 uv0,uv1;
            if(special){
                // Sample the approved compass, Shift and Burst paintings directly.
                (int x,int y,int right,int bottom)=card is null?(1213,44,1499,488):
                    card.Kind==ColorCardKind.Burst?(1212,508,1500,973):(918,508,1208,973);
                uv0=new(x/1536f,y/1024f);uv1=new(right/1536f,bottom/1024f);
            }else{
                float left=card!.Color*.25f;
                uv0=new(left+.006f,.009f);uv1=new(left+.244f,.979f);
            }
            draw.AddImage(art.Handle,p,p+size,uv0,uv1);
            if(!special)DrawGemRank(draw,card!,p,size);
            if(highlighted){
                for(int i=4;i>=1;i--){
                    var margin=new Vector2(i*unit);
                    draw.AddRect(p-margin,p+size+margin,i==1?CircuitCyan:0x306fffee,6*unit,0,2*unit);
                }
            }
            if(card!=null){
                float phase=((Environment.TickCount64+card.Id*811L)%5300)/5300f;
                if(phase<.20f){
                    float shine=MathF.Sin(phase*5*MathF.PI);
                    var center=p+size*new Vector2(.80f+.24f*phase,.24f-.12f*phase);
                    float radius=size.X*.084f*shine;
                    uint light=0x00ddfaff|((uint)(shine*235)<<24);
                    draw.AddCircleFilled(center,radius*.42f,0x35ffffff,12);
                    draw.AddLine(center-Vector2.UnitX*radius,center+Vector2.UnitX*radius,light,unit);
                    draw.AddLine(center-Vector2.UnitY*radius,center+Vector2.UnitY*radius,light,unit);
                }
            }
            return;
        }
        draw.AddRectFilled(p,p+size,fill,rounding);
        draw.AddRect(p+new Vector2(5*unit),p+size-new Vector2(5*unit),0x68ffffff,4*unit);
        Vector2 At(float x,float y)=>p+size*new Vector2(x,y);
        draw.AddQuadFilled(At(.06f,.62f),At(.94f,.21f),At(.94f,.44f),At(.06f,.86f),0x480c1423);
        draw.AddRect(p,p+size,highlighted?CircuitCyan:edge,rounding,ImDrawFlags.None,highlighted?2.5f*unit:unit);
        if(card is null)
        {
            PokerLabel(draw,"G",At(.5f,.48f),size.X*.46f,0xffe8ede9);
            PokerLabel(draw,"GEMS",At(.5f,.86f),size.X*.114f,0xffe8ede9);
            return;
        }
        string rank=ColorRank(card);
        float font=size.X*(rank.Length switch {1=>.68f,2=>.48f,_=>.245f});
        PokerLabel(draw,rank,At(.5f,.49f)+new Vector2(1,2)*unit,font,0xff29211a);
        PokerLabel(draw,rank,At(.5f,.49f),font,0xfff0f8fc);
        PokerLabel(draw,rank,At(.22f,.145f),size.X*(rank.Length>4?.10f:.14f),0xfff0f8fc);
        PokerLabel(draw,BoardGame.ColorName(card.Color),At(.5f,.855f),size.X*.14f,0xfff0f8fc);
    }
}

