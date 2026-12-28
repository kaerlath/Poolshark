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
        bool darts=options.Darts is not null;
        if(!ImGui.BeginCombo(darts?"First throw":"Break order",Label(options.Break))) return;
        foreach(var choice in Enum.GetValues<BreakChoice>())
            if(ImGui.Selectable(Label(choice),choice==options.Break)) options=options with {Break=choice};
        ImGui.EndCombo();
        string Label(BreakChoice choice)=>choice switch
        {
            BreakChoice.First=>darts?"Player 1 starts":doubles?"Team 1 breaks":"Player 1 breaks",
            BreakChoice.Second=>darts?"Player 2 starts":doubles?"Team 2 breaks":"Player 2 breaks",
            BreakChoice.Random=>darts?"Random each leg":"Random each rack",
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
        else if(match.State.Winner is int winner) LocalNote($"{LocalPlayer(winner)} won the rack.");
        else if(match.NeedsPlacement) LocalNote($"{LocalPlayer(match.State.Shooter)} has ball in hand.");
        else if(match.State.PushDecision) LocalNote($"{LocalPlayer(match.State.Shooter)} can take the shot or pass it back.");
        else LocalNote($"{LocalPlayer(match.State.Shooter)} to shoot.");
    }
    private void DrawMatchFeed()
    {
        if(ImGui.SmallButton("Match feed")) ImGui.OpenPopup("##matchFeed");
        if(!ImGui.BeginPopup("##matchFeed")) return;
        if(ImGui.BeginChild("##feed",new(ImGui.GetFontSize()*22,ImGui.GetFontSize()*15),true)) DrawFeed();
        ImGui.EndChild();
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
        string name=f is null?LocalPlayer(seat):f.Options.Doubles?$"Team {seat+1}":SeatName(f,seat);
        string key=$"{(onlineMode?room:"local")}/{f?.Session?.Rack??localRack}/{seat}";
        float width=Math.Min((far.X-cloth.X)*.87f,620*unit);
        if(width<90*unit) return;
        float height=Math.Min((far.Y-cloth.Y)*.49f,110*unit);
        float fade=WinnerBannerFade(key);
        var center=new Vector2((cloth.X+far.X)*.5f,cloth.Y+(far.Y-cloth.Y)*.37f+12*unit*(1-fade));
        PaintWinnerBanner(dl,center,width,height,unit,fade,f?.Tournament==true?"TOURNAMENT MATCH WON":"RACK WINNER",[name]);
    }
    private float WinnerBannerFade(string key)
    {
        if(bannerKey!=key) { bannerAge=0; bannerKey=key; }
        bannerAge+=Math.Clamp(ImGui.GetIO().DeltaTime,0f,.10f);
        return Math.Clamp(bannerAge/.42f,0,1);
    }
    private void PaintWinnerBanner(ImDrawListPtr dl,Vector2 center,float width,float height,float unit,float fade,string label,string[] names)
    {
        uint Color(uint rgb)=>(rgb&0xFFFFFF)|((uint)((rgb>>24)*fade)<<24);
        var a=center-new Vector2(width,height)*.5f;
        var b=center+new Vector2(width,height)*.5f;
        dl.AddRectFilled(a-new Vector2(5*unit),b+new Vector2(5*unit),Color(0x442dc4e8),9*unit);
        dl.AddRectFilled(a,b,Color(0xf91a1923),7*unit);
        dl.AddRect(a,b,Color(0xff78cbf4),7*unit,2*unit);
        using var bannerFont=names.All(DisplaySupports)?fonts.Display?.Push():null;
        var labelSize=ImGui.CalcTextSize(label);
        float headingHeight=Math.Min(height*.13f,15*unit);
        dl.AddText(new(center.X-labelSize.X*.5f,a.Y+headingHeight),Color(0xff85d9ff),label);
        float baseSize=ImGui.GetFontSize();
        float firstY=a.Y+Math.Min(height*.41f,45*unit);
        float lineHeight=(b.Y-height*.12f-firstY)/Math.Max(1,names.Length);
        for(int i=0;i<names.Length;i++)
        {
            var name=names[i];
            float baseWidth=Math.Max(1,ImGui.CalcTextSize(name).X);
            float font=Math.Min(Math.Min(2.35f*baseSize,lineHeight),baseSize*(width-26*unit)/baseWidth);
            dl.AddText(ImGui.GetFont(),font,new(center.X-baseWidth*font/baseSize*.5f,firstY+i*lineHeight),Color(0xffeff8ff),name);
        }
        float ruleY=b.Y-height*.12f;
        dl.AddLine(new(center.X-width*.32f,ruleY),new(center.X+width*.32f,ruleY),Color(0xff9addff),1*unit);
    }

    private static bool IsBoardDraw(BoardGameView state)=>state.Winners.Length>1&&state.Kind is BoardGameKind.Crowns or BoardGameKind.CrystalKings or BoardGameKind.AetherFour;
    private static string BoardResultHeading(BoardGameView state,int viewer,Func<int,string> player)
    {
        if(state.Winners.Length==0)return state.Kind==BoardGameKind.Mystery?"Case unsolved":"Game complete";
        if(state.Winners.Length==1)return state.Winners[0]==viewer||player(state.Winners[0])=="You"?"You win!":$"{player(state.Winners[0])} wins";
        if((state.Kind is BoardGameKind.Spades or BoardGameKind.Euchre))return $"Team {state.Winners[0]%2+1} wins!";
        if(IsBoardDraw(state))return "Draw";
        return state.Kind==BoardGameKind.Phantom?$"Winners · {string.Join(" / ",state.Winners.Select(player))}":"Tie game";
    }
    private void DrawBoardWinnerBanner(BoardGameView state,string gameKey,float unit,Func<int,string> player)
    {
        if(!state.Finished)
        {
            if(bannerKey.StartsWith("board/",StringComparison.Ordinal))bannerKey="";
            return;
        }
        string label=state.Winners.Length switch
        {
            0=>"GAME OVER",
            1=>"GAME WINNER",
            _ when (state.Kind is BoardGameKind.Spades or BoardGameKind.Euchre)=>"WINNING TEAM",
            _ when IsBoardDraw(state)=>"DRAW",
            _ when state.Kind==BoardGameKind.Phantom=>"INVESTIGATORS WIN",
            _=>"TIE GAME"
        };
        string[] names=state.Winners.Length==0?[state.Kind==BoardGameKind.Mystery?"Case unsolved":"Game complete"]:state.Winners.Select(player).ToArray();
        if(names.Length==1&&names[0]=="You")names[0]="You win!";
        float available=ImGui.GetContentRegionAvail().X;
        float width=Math.Min(available-12*unit,720*unit);
        if(width<90*unit)return;
        float height=(120+34*(names.Length-1))*unit;
        var p=ImGui.GetCursorScreenPos();
        var center=p+new Vector2(available*.5f,height*.5f+8*unit);
        float fade=WinnerBannerFade($"board/{gameKey}/{string.Join(",",state.Winners)}");
        PaintWinnerBanner(ImGui.GetWindowDrawList(),center,width,height,unit,fade,label,names);
        ImGui.Dummy(new Vector2(0,height+16*unit));
    }
}
