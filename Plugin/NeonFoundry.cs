using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private bool arcade=true, arcadeLoaded;
    private int feature;
    private string? arcadeRoute;
    private readonly int[] modes=[2,1,0,0,0,0];
    private static readonly string[] Games=["Pool","Darts","Bowling","Poker","Board Games","Card Games"];
    private static readonly uint[] Neon=[0xffdae536,0xff5974ff,0xffff8ba4,0xff57b9ff,0xff66d88c,0xffadb6ff];
    private static readonly string[] Pitch=[
        "Line up a precision shot or put three lives on the line in Last Cue Standing.",
        "Aim for the treble ring. Choose your throwing distance and practice your release.",
        "Choose a release point, dial in the hook and chase a perfect game.",
        "Take a seat at the poker table. Play the board or bluff your way to the pot.",
        "Gather your party for a quick round of dice, a trivia challenge or a night of strategy.","Dodge the queen in Hearts, team up in Euchre or Spades or play Blackjack, Go Fish and War."];
    private static readonly string[][] Choices=[
        ["8-ball","9-ball","10-ball","Cutthroat","Last Cue Standing"],
        ["Short","Regulation","Long"],["Singles","2 vs 2","4 vs 4"],Enum.GetValues<PokerGame>().Select(v=>v.Title()).ToArray()];
    private void NeonImage(int i,Vector2 p,Vector2 size)
    {
        if(i==5)i=3;
        var image=textures.GetFromFile(Path.Combine(assetDirectory,"ClassicArt",$"Neon{i}.png")).GetWrapOrDefault();
        if(image!=null)ImGui.GetWindowDrawList().AddImage(image.Handle,p,p+size);
    }
    private bool GameCard(int i,bool selected,float width,float u)
    {
        var pos=ImGui.GetCursorScreenPos();
        var size=new Vector2(width,width*.5f+38*u);
        bool click=ImGui.InvisibleButton("##pick"+i,size);
        bool hot=ImGui.IsItemHovered()||ImGui.IsItemFocused();
        var d=ImGui.GetWindowDrawList();
        d.AddRectFilled(pos,pos+size,hot?0xff493121:CircuitPanel,6*u);
        NeonImage(i,pos+new Vector2(3*u),new(width-6*u,(width-6*u)*.5f));
        d.AddRect(pos,pos+size,selected||hot?Neon[i]:CircuitEdge,6*u,0,selected?2*u:u);
        using var font=fonts.Display?.Push();
        d.AddText(pos+new Vector2(10*u,width*.5f+9*u),selected?Neon[i]:0xfffaf5ed,Games[i]);
        if(selected)d.AddCircleFilled(pos+size-new Vector2(15,19)*u,4*u,Neon[i]);
        return click;
    }
    private void DrawArcade(float u)
    {
        if(!arcadeLoaded){RefreshLobby();arcadeLoaded=true;}
        bool visible=ImGui.BeginChild("##foundry",Vector2.Zero,false);
        try{
            if(!visible)return;
            float w=ImGui.GetContentRegionAvail().X;
            float h=Math.Clamp(w*.23f,248*u,340*u);
            var p=ImGui.GetCursorScreenPos();
            var d=ImGui.GetWindowDrawList();
            var end=p+new Vector2(w,h);
            d.AddRectFilled(p,end,0xff261609,9*u);
            float art=Math.Min(w*.55f,h*2);
            NeonImage(feature,new(end.X-art,p.Y+(h-art*.5f)/2),new(art,art*.5f));
            d.AddRectFilledMultiColor(new(end.X-art,p.Y),new(end.X-art*.68f,end.Y),0xff261609,0x00261609,0x00261609,0xff261609);
            d.AddRect(p,end,CircuitEdge,9*u);
            float inset=22*u;
            ImGui.SetCursorScreenPos(p+new Vector2(inset,Math.Max(15*u,(h-175*u)*.5f)));
            ImGui.BeginGroup();
            ImGui.TextColored(Neon[feature],"AFTER HOURS   /   "+(feature>=4?"GAME NIGHTS":"GAME SELECT"));
            using(fonts.Banner?.Push())ImGui.TextUnformatted(feature==0?"Pool hall":Games[feature]);
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX()+w*.51f-inset);
            ImGui.TextWrapped(Pitch[feature]);
            ImGui.PopTextWrapPos();
            ImGui.Spacing();
            bool revealBoard=false;
            int idx=modes[feature];
            string Label(int i)=>feature>=4?FeaturedGames[i].Title:Choices[feature][i];
            int count=feature>=4?FeaturedGames.Length:Choices[feature].Length;
            ImGui.SetNextItemWidth(Math.Min(230*u,w*.5f-146*u));
            if(ImGui.BeginCombo("##mode",Label(idx))){
                for(int i=0;i<count;i++)if(ImGui.Selectable(Label(i),idx==i)){modes[feature]=i;revealBoard=feature>=4;}
                ImGui.EndCombo();
            }
            ImGui.SameLine();
            bool team=feature==2&&modes[2]!=0;
            ImGui.BeginDisabled(game.Active&&!onlineMode||LobbyBusy);
            if(CyanButton(team?"Host table":"Play now",new(110*u,34*u)))LaunchFeature(team);
            if(feature<4&&!team){
                if(ImGui.Button("Create public table",new(175*u,30*u)))LaunchFeature(true);
                if(feature==0){ImGui.SameLine();if(ImGui.Button("Practice",new(93*u,30*u)))arcadeRoute="Practice";}
            }
            ImGui.EndDisabled();
            if(feature>=4&&ImGui.Button("Cover & rules",new(162*u,30*u)))revealBoard=true;
            ImGui.EndGroup();
            ImGui.SetCursorScreenPos(new(p.X,end.Y+12*u));
            DisplayHeading("Choose a game");
            float gap=ImGui.GetStyle().ItemSpacing.X;
            int cols=w<830*u?3:6;
            float card=MathF.Floor((w-gap*(cols-1))/cols);
            for(int i=0;i<6;i++){
                if(i%cols!=0)ImGui.SameLine();
                if(GameCard(i,i==feature,card,u))feature=i;
            }
            ImGui.Spacing();
            DisplayHeading("Live rooms");
            ImGui.SameLine();
            if(ImGui.SmallButton("Refresh"))RefreshLobby();
            ImGui.SameLine();
            ImGui.BeginDisabled(game.Active&&!onlineMode||LobbyBusy);
            if(ImGui.SmallButton("Public lobby"))arcadeRoute="Public Lobby";
            foreach(var entry in listings){
                DrawRoomRow(entry,u);
                if(ImGui.IsItemClicked()&&!LobbyBusy&&(!game.Active||onlineMode))arcadeRoute="Public Lobby";
            }
            ImGui.EndDisabled();
            if(listings.Length==0)ImGui.TextWrapped(refreshing!=null?"Checking for rooms…":lobbyAvailable?"No public rooms yet. Create a table to invite players.":"Relay unavailable. Local games are available.");
            if(feature>=4)DrawArcadeBoardPreview(u,revealBoard);
        }finally{ImGui.EndChild();}
    }
    private void DrawArcadeBoardPreview(float u,bool reveal)
    {
        ImGui.Spacing();
        ImGui.Separator();
        DisplayHeading(feature==5?"Card game preview":"Board game preview");
        if(reveal)ImGui.SetScrollHereY(0);
        ImGui.PushID("boardPreview");
        int count=FeaturedGames.Length;
        if(ImGui.Button("Previous"))modes[feature]=(modes[feature]+count-1)%count;
        ImGui.SameLine();
        if(ImGui.Button("Next"))modes[feature]=(modes[feature]+1)%count;
        ImGui.SameLine();
        ImGui.TextColored(Neon[feature],$"{modes[feature]+1} / {count}");
        ImGui.SameLine();
        if(ImGui.Button("Back to games"))ImGui.SetScrollY(0);
        ImGui.Spacing();

        var selected=FeaturedGames[modes[feature]];
        void Details()
        {
            using(fonts.Readable?.Push())DrawBoardOverview(selected);
            ImGui.Spacing();
            ImGui.BeginDisabled(game.Active&&!onlineMode||LobbyBusy);
            if(CyanButton("Play now",new(154*u,38*u)))LaunchFeature(false);
            ImGui.EndDisabled();
        }

        float width=ImGui.GetContentRegionAvail().X;
        if(width>=560*u&&ImGui.BeginTable("##coverRules",2,ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Cover",ImGuiTableColumnFlags.WidthFixed,Math.Min(500*u,width*.44f));
            ImGui.TableSetupColumn("Rules",ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextColumn();
            DrawBoardCover(selected,u);
            ImGui.TableNextColumn();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg,CircuitPanel);
            Details();
            ImGui.EndTable();
        }
        else
        {
            DrawBoardCover(selected,u);
            Details();
        }
        ImGui.PopID();
    }

    private void LaunchFeature(bool host)
    {
        int i=modes[feature];
        if(host){
            publicDrafts[Discipline(createOptions)]=createOptions;
            var draft=publicDrafts[feature]??NewPublicDraft(feature);
            createOptions=feature switch{
                0=>draft with {Game=(GameKind)i,Doubles=false,WinnerStays=false,PoolPlayers=3,Skill=Skill.Slop},
                1=>draft with {Darts=(DartDistance)i},
                2=>draft with {Bowling=i==0?BowlingFormat.Singles2:i==1?BowlingFormat.Teams2:BowlingFormat.Teams4},
                _=>draft with {Poker=((PokerGame)i).Limit(),Variant=(PokerGame)i,PokerBots=0}};
            reopenCreate=true;arcadeRoute="Public Lobby";return;
        }
        arcadeRoute=feature==0?"Local Match":Games[feature];
        switch(feature){
            case 0:
                if(match.Options.Game!=(GameKind)i){
                    match.Configure(match.Options with {Game=(GameKind)i,PoolPlayers=3,Skill=Skill.Slop,Doubles=false,WinnerStays=false});
                    localStarted=false;localRack=0;localFeed.Clear();ResetAim();
                }
                break;
            case 1:dartDistance=(DartDistance)i;break;
            case 3:pokerChoice=(PokerGame)i;pokerCount=Math.Min(pokerCount,pokerChoice.Limit());break;
            case 5:
            case 4:ChooseBoardGame(FeaturedGames[i].Kind);break;
        }
    }
}
