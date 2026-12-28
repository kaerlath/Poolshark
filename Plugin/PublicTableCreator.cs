using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private static readonly string[] PublicGames=["Pool","Darts","Bowling","Poker"];
    private readonly MatchOptions?[] publicDrafts=new MatchOptions?[4];
    private static int Discipline(MatchOptions o)=>o.Poker is not null?3:o.Bowling is not null?2:o.Darts is not null?1:0;
    private static MatchOptions NewPublicDraft(int game)=>game switch
    {
        1=>new(Darts:DartDistance.Regulation),
        2=>new(Bowling:BowlingFormat.Singles2,Break:BreakChoice.Random),
        3=>new(Poker:10),
        _=>new(AimGuide:GuideMode.Limited)
    };

    private void DrawPublicTableCreator(float unit)
    {
        const string popup="Create a public table";
        if(!ImGui.IsPopupOpen(popup))return;
        float width=MathF.Max(210*unit,MathF.Min(710*unit,ImGui.GetMainViewport().WorkSize.X-42*unit));
        ImGui.PushStyleColor(ImGuiCol.PopupBg,CircuitInk);
        ImGui.PushStyleColor(ImGuiCol.Border,0xff635046);
        ImGui.PushStyleColor(ImGuiCol.FrameBg,0xff34291f);
        if(!ImGui.BeginPopup(popup)){ImGui.PopStyleColor(3);return;}
        try
        {
            ImGui.Dummy(new(width,1));
            DisplayHeading("CREATE A PUBLIC TABLE");
            ImGui.TextDisabled("POOLSHARK / AFTER HOURS  ·  PUBLIC LOBBY");
            ImGui.Separator();
            int current=Discipline(createOptions);
            int columns=width>=460*unit?4:2;
            var gap=ImGui.GetStyle().ItemSpacing.X;
            float tile=(width-gap*(columns-1))/columns;
            for(int i=0;i<PublicGames.Length;i++)
            {
                if(i%columns!=0)ImGui.SameLine();
                if(GameCard(i,i==current,tile,unit)&&i!=current)
                {
                    publicDrafts[current]=createOptions;
                    createOptions=publicDrafts[i]??NewPublicDraft(i);
                    current=i;
                }
            }
            ImGui.Dummy(new(0,4*unit));
            if(width>=570*unit&&ImGui.BeginTable("##createTableColumns",2,ImGuiTableFlags.SizingStretchProp))
            {
                ImGui.TableSetupColumn("Setup",ImGuiTableColumnFlags.WidthStretch,2.1f);
                ImGui.TableSetupColumn("Preview",ImGuiTableColumnFlags.WidthStretch,1);
                ImGui.TableNextColumn(); DrawCreatorFields(current,unit);
                ImGui.TableNextColumn(); DrawCreatorPreview(current,unit);
                ImGui.EndTable();
            }
            else
            {
                DrawCreatorFields(current,unit);
                ImGui.Spacing();
                DrawCreatorPreview(current,unit);
            }
            // Opening the existing table gallery closes this popup and restores it on return.
            ImGui.Separator();
            ImGui.TextDisabled("Listed for players and spectators");
            if(width>=480*unit)ImGui.SameLine(MathF.Max(0,width-226*unit));
            ImGui.BeginDisabled(LobbyBusy||!createOptions.Valid||string.IsNullOrWhiteSpace(guestName)||string.IsNullOrWhiteSpace(title));
            if(CyanButton("Create public table")) {OpenPublicTable(null);ImGui.CloseCurrentPopup();}
            ImGui.EndDisabled();
            ImGui.SameLine();
            if(ImGui.Button("Cancel##create"))ImGui.CloseCurrentPopup();
        }
        finally {ImGui.EndPopup();ImGui.PopStyleColor(3);}
    }

    private void DrawCreatorFields(int game,float unit)
    {
        AccentText("TABLE DETAILS");
        float width=ImGui.GetContentRegionAvail().X;
        bool split=width>=310*unit;
        if(split)ImGui.BeginGroup();
        ImGui.TextUnformatted("Table name");
        ImGui.SetNextItemWidth(split?(width-ImGui.GetStyle().ItemSpacing.X)*.5f:-1);
        ImGui.InputText("##public-title",ref title,80);
        if(split){ImGui.EndGroup();ImGui.SameLine();ImGui.BeginGroup();}
        ImGui.TextUnformatted("Display name");
        ImGui.SetNextItemWidth(split?(width-ImGui.GetStyle().ItemSpacing.X)*.5f:-1);
        ImGui.InputText("##public-host",ref guestName,96);
        if(split)ImGui.EndGroup();
        ImGui.Spacing();
        AccentText("TABLE RULES");
        if(game==0)
        {
            PickOptions(ref createOptions);
            bool teams=createOptions.Doubles;
            if(!createOptions.PartyPool&&ImGui.Checkbox("Scotch doubles (2 vs 2)",ref teams))
                createOptions=createOptions with {Doubles=teams,WinnerStays=!teams&&createOptions.WinnerStays};
            if(!teams&&!createOptions.PartyPool)
            {
                bool rotation=createOptions.WinnerStays;
                if(ImGui.Checkbox("Winner stays",ref rotation))createOptions=createOptions with {WinnerStays=rotation};
                if(ImGui.IsItemHovered())ImGui.SetTooltip("A queued spectator takes the losing seat after a rack.");
            }
            PickBreaker(ref createOptions,teams);
            if(ImGui.Button("Choose table · "+StyleName(createOptions.Table)))
            {OpenTableCollection(TableDestination.Public);reopenCreate=true;ImGui.CloseCurrentPopup();}
        }
        else if(game==1)
        {
            var distance=createOptions.Darts!.Value;
            PickDartDistance(ref distance);
            createOptions=createOptions with {Darts=distance};
            PickBreaker(ref createOptions,false);
        }
        else if(game==2)
        {
            ImGui.SetNextItemWidth(Math.Min(170*unit,width-50*unit));
            if(ImGui.BeginCombo("Format",createOptions.FormatLabel))
            {
                foreach(var format in Enum.GetValues<BowlingFormat>())
                {
                    var option=createOptions with {Bowling=format};
                    if(ImGui.Selectable(option.FormatLabel,format==createOptions.Bowling))createOptions=option;
                }
                ImGui.EndCombo();
            }
            createOptions=LaneSetup(createOptions);
        }
        else
        {
            var variant=PickPoker(createOptions.Variant);
            int cap=Math.Min(createOptions.Poker!.Value,variant.Limit()),bots=Math.Min(createOptions.PokerBots,cap-1);
            createOptions=createOptions with {Variant=variant};
            ImGui.SetNextItemWidth(105*unit);
            if(ImGui.SliderInt("Max seats",ref cap,2,variant.Limit()))bots=Math.Min(bots,cap-1);
            ImGui.SetNextItemWidth(105*unit);
            ImGui.SliderInt("Online bots",ref bots,0,cap-1);
            createOptions=createOptions with {Poker=cap,PokerBots=bots};
        }
    }

    private void DrawCreatorPreview(int game,float unit)
    {
        AccentText("ROOM PREVIEW");
        if(game==0)DrawTablePreview(createOptions.Table,unit);
        else
        {
            var dl=ImGui.GetWindowDrawList();
            var a=ImGui.GetCursorScreenPos();
            Vector2 size=new(ImGui.GetContentRegionAvail().X,74*unit);
            dl.AddRectFilled(a,a+size,0xff2d231b,6*unit);
            DrawPublicGameMark(dl,game,a+size*.5f,23*unit);
            ImGui.Dummy(size);
        }
        ImGui.TextWrapped(string.IsNullOrWhiteSpace(title)?"Untitled table":title.Trim());
        var o=createOptions;
        var details=game switch
        {
            0=>$"{o.GameLabel} · {o.FormatLabel}\n{o.SkillLabel} · {o.EffectiveGuide} guides\n{o.Cloth} cloth · {o.Pockets} pockets",
            1=>$"Darts 501 · Double out\n{o.Darts} distance",
            2=>$"Bowling · {LaneLabel(o.LaneMode)}\n{o.FormatLabel} · {o.Oil}",
            _=>$"{o.Variant.Title()} · Play chips\n{o.SeatsRequired} seats · {o.PokerBots} bots"
        };
        ImGui.TextWrapped(details);
    }

    private static void DrawPublicGameMark(ImDrawListPtr dl,int game,Vector2 p,float r)
    {
        Vector2 P(float x,float y)=>p+new Vector2(x,y)*r;
        const uint gold=0xff8cc7ff, dark=0xff182534, cream=0xffe7eef6;
        switch(game)
        {
            case 0:
                dl.AddCircleFilled(p,r,dark);dl.AddCircle(p,r,gold);
                dl.AddCircleFilled(p,r*.62f,cream);
                var size=ImGui.CalcTextSize("8")*(r/ImGui.GetFontSize());
                dl.AddText(ImGui.GetFont(),r,p-size*.5f,dark,"8");
                break;
            case 1:
                dl.AddCircleFilled(p,r,dark);dl.AddCircle(p,r,gold);
                dl.AddCircle(p,r*.68f,cream);dl.AddCircle(p,r*.29f,gold);dl.AddCircleFilled(p,r*.12f,gold);
                break;
            case 2:
                dl.AddQuadFilled(P(-.85f,.75f),P(-.4f,-.92f),P(.4f,-.92f),P(.85f,.75f),gold);
                dl.AddCircleFilled(P(0,.43f),r*.26f,dark);
                for(int i=-1;i<=1;i++)dl.AddCircleFilled(P(i*.22f,-.56f),r*.10f,cream);
                break;
            default:
                dl.AddRectFilled(P(-.77f,-.86f),P(.35f,.60f),gold,r*.14f);
                dl.AddRectFilled(P(-.35f,-.63f),P(.77f,.83f),cream,r*.14f);
                dl.AddQuadFilled(P(.20f,-.27f),P(.49f,.10f),P(.20f,.47f),P(-.09f,.10f),0xff5558bd);
                break;
        }
    }
}


