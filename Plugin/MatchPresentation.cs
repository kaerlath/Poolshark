using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private readonly Queue<MatchFeedEntry> localFeed=new();
    private string bannerKey="";
    private float bannerAge;

    private static void PickBreaker(ref MatchOptions options,bool doubles)
    {
        ImGui.SetNextItemWidth(215);
        if(!ImGui.BeginCombo("Break order",Label(options.Break))) return;
        foreach(var choice in Enum.GetValues<BreakChoice>())
            if(ImGui.Selectable(Label(choice),choice==options.Break)) options=options with {Break=choice};
        ImGui.EndCombo();
        string Label(BreakChoice choice)=>choice switch
        {
            BreakChoice.First=>doubles?"Team 1 breaks":"Player 1 breaks",
            BreakChoice.Second=>doubles?"Team 2 breaks":"Player 2 breaks",
            BreakChoice.Random=>"Random each rack",
            _=>"Alternate (side 1 starts)"
        };
    }
    private void LocalNote(string text)
    {
        localFeed.Enqueue(new(localRack,text));
        if(localFeed.Count>12) localFeed.Dequeue();
    }
    private void EndLocalTurn()
    {
        if(match.Aborted) LocalNote("Rack stopped by the simulation.");
        else if(match.State.Winner is int winner) LocalNote($"Player {winner+1} won the rack.");
        else if(match.NeedsPlacement) LocalNote($"Player {match.State.Shooter+1} has ball in hand.");
        else if(match.State.PushDecision) LocalNote($"Player {match.State.Shooter+1} can accept or return the push-out.");
        else LocalNote($"Player {match.State.Shooter+1} to shoot.");
    }
    private void DrawMatchFeed()
    {
        var events=onlineMode?frame?.Feed??[]:localFeed.ToArray();
        if(ImGui.SmallButton("Match feed")) ImGui.OpenPopup("##matchFeed");
        if(!ImGui.BeginPopup("##matchFeed")) return;
        AccentText("MATCH FEED  /  LATEST FIRST");
        if(events.Length==0) ImGui.TextDisabled("No recorded events yet.");
        if(events.Length>0 && ImGui.BeginChild("##feed",new(ImGui.GetFontSize()*25,ImGui.GetFontSize()*18),true))
            for(int i=events.Length-1;i>=0;i--)
            {
                ImGui.TextWrapped($"R{events[i].Rack}  ·  {events[i].Text}");
                ImGui.Separator();
            }
        if(events.Length>0) ImGui.EndChild();
        ImGui.EndPopup();
    }
    private void DrawForfeit()
    {
        if(frame is not { State.Phase:not EightBallPhase.Finished, Aborted:false, Moving:false }||online.Seat<0||!online.Connected) return;
        ImGui.SameLine();
        if(ImGui.SmallButton("Forfeit")) ImGui.OpenPopup("Forfeit tournament rack?");
        if(!ImGui.BeginPopup("Forfeit tournament rack?")) return;
        ImGui.TextUnformatted("Your opponent will be recorded as the winner of this match.");
        if(ImGui.Button("Confirm forfeit")&&frame is { } f&&online.Send(new("forfeit",f.Seq))) ImGui.CloseCurrentPopup();
        ImGui.SameLine();
        if(ImGui.Button("Keep playing")) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }
    private void DrawWinnerBanner(ImDrawListPtr dl,Vector2 cloth,Vector2 far,float unit)
    {
        var f=onlineMode?frame:null;
        int? winner=onlineMode?f?.State.Winner:matchMode&&localStarted?match.State.Winner:null;
        if(winner is not int seat) { bannerKey=""; return; }
        string name=f is null?$"Player {seat+1}":f.Options.Doubles?$"Team {seat+1}":SeatName(f,seat);
        string key=$"{(onlineMode?room:"local")}/{f?.Session?.Rack??localRack}/{seat}";
        if(bannerKey!=key) { bannerAge=0; bannerKey=key; }
        bannerAge+=Math.Clamp(ImGui.GetIO().DeltaTime,0f,.10f);
        float fade=Math.Clamp(bannerAge/.42f,0,1);
        uint Color(uint rgb)=>(rgb&0xFFFFFF)|((uint)((rgb>>24)*fade)<<24);
        float width=Math.Min((far.X-cloth.X)*.87f,620*unit);
        if(width<90*unit) return;
        float height=Math.Min((far.Y-cloth.Y)*.49f,110*unit);
        var center=new Vector2((cloth.X+far.X)*.5f,cloth.Y+(far.Y-cloth.Y)*.37f+12*unit*(1-fade));
        var a=center-new Vector2(width,height)*.5f;
        var b=center+new Vector2(width,height)*.5f;
        dl.AddRectFilled(a-new Vector2(5*unit),b+new Vector2(5*unit),Color(0x442dc4e8),9*unit);
        dl.AddRectFilled(a,b,Color(0xf91a1923),7*unit);
        dl.AddRect(a,b,Color(0xff78cbf4),7*unit,2*unit);
        var label=f?.Tournament==true?"TOURNAMENT MATCH WON":"RACK WINNER";
        using var bannerFont=DisplaySupports(name)?fonts.Display?.Push():null;
        var labelSize=ImGui.CalcTextSize(label);
        dl.AddText(new(center.X-labelSize.X*.5f,a.Y+height*.13f),Color(0xff85d9ff),label);
        float baseSize=ImGui.GetFontSize();
        float baseWidth=Math.Max(1,ImGui.CalcTextSize(name).X);
        float font=Math.Min(Math.Min(2.35f*baseSize,height*.47f),baseSize*(width-26*unit)/baseWidth);
        dl.AddText(ImGui.GetFont(),font,new(center.X-baseWidth*font/baseSize*.5f,a.Y+height*.41f),Color(0xffeff8ff),name);
        float ruleY=b.Y-height*.12f;
        dl.AddLine(new(center.X-width*.32f,ruleY),new(center.X+width*.32f,ruleY),Color(0xff9addff),1*unit);
    }
}
