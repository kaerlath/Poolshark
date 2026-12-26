using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private bool pokerMode;
    private PokerGame pokerChoice;
    private int discardMask;
    private Holdem poker=new();
    private int pokerCount=4,pokerRaise=40;
    private ComputerSkill pokerSkill=ComputerSkill.Intermediate;
    private long pokerDue,pokerBetHand=-1;
    private string pokerBetRoom="";
    private bool randomPokerBots;
    private int pokerTypedBet;
    private readonly ComputerSkill[] pokerBotSkills=new ComputerSkill[10];
    private int pokerActiveSeats=4;
    private void ResetPoker()
    {
        pokerActiveSeats=pokerCount;poker=new(pokerChoice);discardMask=0;poker.Sit(0,"You",2000);
        for(int i=1;i<pokerCount;i++)
        {
            pokerBotSkills[i]=randomPokerBots?(ComputerSkill)Random.Shared.Next(3):pokerSkill;
            poker.Sit(i,$"CPU {i}",2000);
        }
        pokerDue=0;pokerRaise=0;pokerBetHand=-1;
    }
    private void DrawPoker(float unit,TableFrame? live=null)
    {
        DisplayHeading("POKER   /   "+(live?.Poker?.Variant??pokerChoice).Title());
        if(live==null){
            pokerChoice=PickPoker(pokerChoice);
            pokerCount=Math.Min(pokerCount,pokerChoice.Limit());
            if(pokerChoice!=poker.Variant)ResetPoker();
        }
        if(live is null)
        {
            if(pokerCount<2)pokerCount=2;
            ImGui.SetNextItemWidth(95*unit);
            ImGui.SliderInt("Seats",ref pokerCount,2,pokerChoice.Limit());
            ImGui.SameLine();
            ImGui.SetNextItemWidth(133*unit);
            if(ImGui.BeginCombo("Bot skill",randomPokerBots?"Random":pokerSkill.ToString()))
            {
                foreach(var skill in Enum.GetValues<ComputerSkill>())
                    if(ImGui.Selectable(skill.ToString(),!randomPokerBots&&skill==pokerSkill)) { pokerSkill=skill;randomPokerBots=false; }
                if(ImGui.Selectable("Random",randomPokerBots))randomPokerBots=true;
                ImGui.EndCombo();
            }
            ImGui.SameLine();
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
                    var (move,target)=PokerBot.Choose(poker.View(actor),pokerBotSkills[actor],Random.Shared);
                    poker.Act(actor,move,target);pokerDue=0;
                }
            }
        }
        else
        {
            int blind=live.Poker?.BigBlind??20;
            ImGui.TextDisabled(!online.Connected?"Disconnected":live.Options.Variant is PokerGame.FiveStud or PokerGame.SevenStud?
                $"Ante {Math.Max(1,blind/10)} · Bring-in {blind/2}":live.Tournament?
                $"Freezeout · blinds {blind/2:N0} / {blind:N0}":"Play chips · fixed blinds 10 / 20");
            if(live.Tournament&&live.Poker?.Street==PokerStreet.Complete)
                ImGui.TextDisabled("Next deal waits for the other tables to finish their hands.");

            if(online.Seat>=0&&online.Connected&&!live.Tournament)
            {
                if(live.Poker?.Seats[online.Seat]?.Stack==0&&live.Poker.Street==PokerStreet.Complete&&ImGui.Button("Refill play chips")) online.Send(new("poker-refill",live.Seq));
                if(ImGui.Button("Stand up")) { online.Send(new("poker-leave",live.Seq)); }
            }
            else if(online.Seat<0)
            {
                if(online.Connected&&!live.Tournament)ImGui.TextDisabled("Click an open seat to join.");
                DrawWatcherActions();
            }
            DrawDartFeedButton(unit);
        }
        var v=live?.Poker??poker.View(0);
        int viewer=live is null?0:online.Seat;
        string betRoom=live is null?"local":room;
        PlayPokerCardSounds(betRoom,v,live is null||online.Connected);
        if(pokerBetRoom!=betRoom||pokerBetHand!=v.Hand)
        { pokerBetRoom=betRoom;pokerBetHand=v.Hand;pokerRaise=0;discardMask=0; }
        long renderNow=Environment.TickCount64;
        int? playSeconds=live is null?null:PokerPlaySeconds(v,online.Connected,renderNow);
        if(live is not null)DrawPokerPlayClock(v,playSeconds,unit);
        int clicked=DrawPokerFelt(v,live?.Options.Poker??pokerActiveSeats,viewer,unit,live is null||online.Connected,playSeconds,renderNow);
        if(clicked>=0&&live is {Tournament:false})
            online.Send(new("poker-sit",live.Seq,Poker:new(PokerMove.Check,clicked)));
        if(viewer<0||v.Hole is null||v.Actor!=viewer||live is not null&&!online.Connected)return;
        void Act(PokerMove move,int target=0)
        {
            if(live is null)poker.Act(viewer,move,target);
            else online.Send(new("poker-act",live.Seq,Poker:new(move,target)));
        }
        if(v.Street==PokerStreet.Exchange){
            for(int j=0;j<5;j++){
                if(NavTab($"Card {j+1}",(discardMask&(1<<j))!=0,unit))discardMask^=1<<j;
                ImGui.SameLine();
            }
            int n=System.Numerics.BitOperations.PopCount((uint)discardMask);
            ImGui.BeginDisabled(n>3);
            if(CyanButton(n==0?"Stand pat":n>3?"Choose up to 3":$"Replace {n}"))Act(PokerMove.Exchange,discardMask);
            ImGui.EndDisabled();return;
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
            if(ImGui.IsItemHovered()&&ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                pokerTypedBet=pokerRaise; ImGui.OpenPopup("Enter raise amount");
            }
            if(ImGui.IsItemHovered())ImGui.SetTooltip("Double-click to type an amount");
            if(ImGui.BeginPopup("Enter raise amount"))
            {
                if(ImGui.IsWindowAppearing())ImGui.SetKeyboardFocusHere();
                ImGui.SetNextItemWidth(125*unit);
                bool enter=ImGui.InputInt("Raise to",ref pokerTypedBet,0,0,"%d",ImGuiInputTextFlags.EnterReturnsTrue);
                if(ImGui.Button("Set amount")||enter)
                { pokerRaise=Math.Clamp(pokerTypedBet,min,v.MaxRaiseTo); ImGui.CloseCurrentPopup(); }
                ImGui.EndPopup();
            }
            ImGui.SameLine();
            if(ImGui.Button(pokerRaise==v.MaxRaiseTo?"All in":$"Raise to {pokerRaise}"))Act(PokerMove.RaiseTo,pokerRaise);
        }
    }
}


