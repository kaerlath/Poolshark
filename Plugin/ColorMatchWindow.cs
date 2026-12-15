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
        if(boardBotDue==0){boardBotDue=now+450;return;}
        if(now<boardBotDue||game.View(-1).Kind==BoardGameKind.FiveDice&&now<diceAnimationEnd)return;
        if(boardBotTask is null)
        {
            var skill=boardBotSkill;
            boardBotTask=Task.Run(()=>game.ChooseBotMove(skill,Random.Shared));
            return;
        }
        if(!boardBotTask.IsCompleted)return;
        try
        {
            if(!game.Apply(game.ActionSeat,boardBotTask.GetAwaiter().GetResult(),out var error))boardError=error;
        }
        catch(Exception){boardError="The computer could not complete its turn.";}
        finally {boardBotTask=null;boardBotDue=0;}
    }

    private static uint ColorMatchInk(int color)=>color switch
    {
        0=>0xff4639ae,1=>0xff348cd1,2=>0xff527a32,3=>0xff9a4845,_=>0xff594239
    };
    private static string ColorRank(ColorCard card)=>card.Kind switch
    {
        ColorCardKind.Number=>card.Number.ToString(),ColorCardKind.DrawTwo=>"+2",
        ColorCardKind.Burst=>"+4",_=>card.Kind.ToString()
    };

    private static bool DrawColorCard(ColorCard card,float unit,bool playable,bool interactive)
    {
        var p=ImGui.GetCursorScreenPos();
        var size=new Vector2(61,88)*unit;
        ImGui.PushID(card.Id);
        ImGui.BeginDisabled(!interactive||!playable);
        bool pressed=ImGui.InvisibleButton("##card",size);
        ImGui.EndDisabled();
        var dl=ImGui.GetWindowDrawList();
        dl.AddRectFilled(p,p+size,ColorMatchInk(card.Color),7*unit);
        dl.AddRect(p,p+size,playable&&interactive?CircuitCyan:0xffcab8a8,7*unit);
        dl.AddLine(p+new Vector2(9,70)*unit,p+new Vector2(51,20)*unit,0x39ffffff,3*unit);
        PokerLabel(dl,ColorRank(card),p+size*.5f,ImGui.GetFontSize(),0xfff9f2dc);
        PokerLabel(dl,BoardGame.ColorName(card.Color),p+new Vector2(30,72)*unit,ImGui.GetFontSize()*.72f,0xfff9f2dc);
        ImGui.PopID();return pressed;
    }

    private void DrawColorMatch(BoardGameView state,bool canAct,float unit,Action<BoardMove> act)
    {
        if(state.ColorMatch is not { } v)return;
        ImGui.TextUnformatted($"{BoardGame.ColorName(v.Color)} active · {(v.Direction==1?"Clockwise":"Counterclockwise")} · {v.Deck} in draw pile");
        DrawColorCard(v.Top,unit,false,false);
        ImGui.SameLine();
        ImGui.BeginDisabled(!canAct);
        if(v.DrawnCard is not null)
        {
            if(ImGui.Button("Pass on drawn card"))act(new("pass"));
        }
        else if(ImGui.Button("Draw card"))act(new("draw"));
        ImGui.EndDisabled();
        ImGui.TextDisabled("Match color or rank. Burst (+4) is legal only if you have no card in the active color.");
        if(v.Hand is not {Length:>0} hand)return;
        if(hand.Length==2)ImGui.Checkbox("Call last card",ref lastCardCall);
        if(pendingWild>=0)
        {
            for(int color=0;color<4;color++)
            {
                if(color!=0)ImGui.SameLine();
                if(ImGui.SmallButton(BoardGame.ColorName(color))&&canAct)
                {act(new("play",pendingWild,Color:color,LastCall:lastCardCall));pendingWild=-1;}
            }
        }
        AccentText("YOUR HAND");
        if(ImGui.BeginChild("##color-hand",new(0,0),true))
        {
            float step=61*unit+ImGui.GetStyle().ItemSpacing.X;
            int perRow=Math.Max(1,(int)(ImGui.GetContentRegionAvail().X/step));
            for(int i=0;i<hand.Length;i++)
            {
                if(i%perRow!=0)ImGui.SameLine();
                var card=hand[i];
                if(DrawColorCard(card,unit,v.Playable?.Contains(card.Id)==true,canAct))
                {
                    if(card.Wild)pendingWild=card.Id;
                    else act(new("play",card.Id,LastCall:lastCardCall));
                }
            }
        }
        ImGui.EndChild();
    }
}

