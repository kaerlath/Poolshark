using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private bool pokerMode;
    private Holdem poker=new();
    private int pokerCount=4,pokerRaise=40;
    private ComputerSkill pokerSkill=ComputerSkill.Intermediate;
    private long pokerDue;
    private void ResetPoker()
    {
        poker=new();poker.Sit(0,"You",2000);
        for(int i=1;i<pokerCount;i++)poker.Sit(i,$"CPU {i}",2000);
        pokerDue=0;pokerRaise=40;
    }
    private static string PokerCard(int c)=>"23456789TJQKA"[c%13].ToString()+new[]{"♣","♦","♥","♠"}[c/13];
    private static string PokerCards(IEnumerable<int> cards)=>string.Join("  ",cards.Select(PokerCard));
    private void DrawPoker(float unit,TableFrame? live=null)
    {
        DisplayHeading("HOLD’EM  /  AFTER HOURS");
        if(live is null)
        {
            if(pokerCount<2)pokerCount=2;
            ImGui.SetNextItemWidth(95*unit);
            ImGui.SliderInt("Seats",ref pokerCount,2,10);
            ImGui.SameLine();
            if(ImGui.BeginCombo("Bot skill",pokerSkill.ToString()))
            {
                foreach(var skill in Enum.GetValues<ComputerSkill>())
                    if(ImGui.Selectable(skill.ToString(),skill==pokerSkill))pokerSkill=skill;
                ImGui.EndCombo();
            }
            if(ImGui.Button("New table")||poker.View(0).Seats[0] is null)ResetPoker();
            ImGui.SameLine();
            ImGui.BeginDisabled(poker.Street!=PokerStreet.Complete);
            if(ImGui.Button("Deal next hand"))poker.Deal();
            ImGui.EndDisabled();
            if(poker.Actor>0)
            {
                var now=Environment.TickCount64;
                if(pokerDue==0)pokerDue=now+540;
                if(now>=pokerDue)
                {
                    int actor=poker.Actor;
                    var (move,target)=PokerBot.Choose(poker.View(actor),pokerSkill,Random.Shared);
                    poker.Act(actor,move,target);pokerDue=0;
                }
            }
        }
        else
        {
            ImGui.TextDisabled(online.Connected?"Play chips · fixed blinds 10 / 20":"Disconnected");
            if(!online.Connected&&seats.Find(url,room) is { } saved&&ImGui.SmallButton("Reconnect to seat"))ConnectSeat(saved,true);
            if(online.Seat>=0&&online.Connected)
            {
                if(live.Poker?.Seats[online.Seat]?.Stack==0&&live.Poker.Street==PokerStreet.Complete&&ImGui.Button("Refill play chips")) online.Send(new("poker-refill",live.Seq));
                if(ImGui.Button("Leave seat")) { online.Send(new("poker-leave",live.Seq)); }
            }
            else if(online.Seat<0)
            {
                if(online.Connected&&ImGui.Button("Take open seat")) online.Send(new("poker-sit",live.Seq));
                DrawWatcherActions();
            }
            DrawDartFeedButton(unit);
        }
        var v=live?.Poker??poker.View(0);
        ImGui.Separator();
        DisplayHeading(v.Board.Length==0?"◆   ◆   ◆   ◆   ◆":PokerCards(v.Board));
        ImGui.TextUnformatted($"Hand {v.Hand}  ·  {v.Street}  ·  Pot {v.Pot}");
        if(v.Result.Length>0)AccentText(v.Result);
        if(ImGui.BeginTable("##poker-seats",2,ImGuiTableFlags.BordersInner|ImGuiTableFlags.RowBg))
        {
            for(int i=0;i<(live?.Options.Poker??pokerCount);i++)
            {
                ImGui.TableNextColumn();
                if(v.Seats[i] is not { } s){ImGui.TextDisabled("Open seat");continue;}
                var name=$"{(i==v.Actor?"▶ ":"")}{s.Name}{(i==v.Button?" · Dealer":"")}";
                AccentText(name);
                ImGui.TextUnformatted($"{s.Stack} chips{(s.Bet>0?$" · Bet {s.Bet}":"")}{(s.Folded?" · Folded":!s.InHand?" · Waiting":"")}");
                if(s.Revealed is { } shown)ImGui.TextUnformatted(PokerCards(shown));
            }
            ImGui.EndTable();
        }
        if(v.Hole is { } hole){ImGui.Separator();DisplayHeading($"YOUR CARDS  ·  {PokerCards(hole)}");}
        int viewer=live is null?0:online.Seat;
        if(viewer<0||v.Actor!=viewer||live is not null&&!online.Connected)return;
        void Act(PokerMove move,int target=0)
        {
            if(live is null)poker.Act(viewer,move,target);
            else online.Send(new("poker-act",live.Seq,Poker:new(move,target)));
        }
        if(ImGui.Button("Fold"))Act(PokerMove.Fold);
        ImGui.SameLine();
        if(ImGui.Button(v.ToCall==0?"Check":$"Call {v.ToCall}"))Act(v.ToCall==0?PokerMove.Check:PokerMove.Call);
        if(v.MaxRaiseTo>0)
        {
            ImGui.SameLine();ImGui.SetNextItemWidth(103*unit);
            int min=Math.Min(v.MinRaiseTo,v.MaxRaiseTo);
            pokerRaise=Math.Clamp(pokerRaise,min,v.MaxRaiseTo);
            ImGui.SliderInt("##raise-to",ref pokerRaise,min,v.MaxRaiseTo);
            ImGui.SameLine();
            if(ImGui.Button(pokerRaise==v.MaxRaiseTo?"All in":$"Raise to {pokerRaise}"))Act(PokerMove.RaiseTo,pokerRaise);
        }
    }
}
