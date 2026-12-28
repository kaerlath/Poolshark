using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private const uint CircuitInk=0xff160e08, CircuitPanel=0xff2a1e12, CircuitEdge=0xff554a30,
        CircuitCyan=0xffe6f26e, CircuitMuted=0xffb6ab97;
    private bool collections,appearanceMode;
    private enum AppearanceCategory { Dice, Cues, Tables, Bowling }
    private AppearanceCategory appearanceCategory;
    private int cueView=1;
    private CueStyle inspectedCue;
    private TableStyle inspectedTable;
    private enum TableDestination { Practice, Local, Public }
    private TableDestination destination;

    private void OpenAppearances()
    {
        arcade=false;
        if(!appearanceMode)
        {
            inspectedCue=settings.Cue;
            inspectedTable=settings.PracticeTable;
        }
        collections=showTournaments=false;
        CancelDartGesture();
        appearanceMode=true;
    }

    private void OpenTableCollection(TableDestination target)
    {
        destination=target;
        inspectedTable=target switch
        {
            TableDestination.Local=>match.Options.Table,
            TableDestination.Public=>createOptions.Table,
            _=>settings.PracticeTable
        };
        collections=true;
    }

    private void DrawAppearances(float unit)
    {
        DisplayHeading("Appearances");
        ImGui.TextWrapped("Choose your dice, tray felt, cue and practice table finish in one place.");
        if(NavTab("Dice & Felt",appearanceCategory==AppearanceCategory.Dice,unit))appearanceCategory=AppearanceCategory.Dice;
        ImGui.SameLine();
        if(NavTab("Cues",appearanceCategory==AppearanceCategory.Cues,unit))appearanceCategory=AppearanceCategory.Cues;
        ImGui.SameLine();
        if(NavTab("Tables",appearanceCategory==AppearanceCategory.Tables,unit))appearanceCategory=AppearanceCategory.Tables;
        ImGui.SameLine();if(NavTab("Bowling",appearanceCategory==AppearanceCategory.Bowling,unit))appearanceCategory=AppearanceCategory.Bowling;
        ImGui.Separator();
        if(ImGui.BeginChild("##appearance-content",Vector2.Zero,false))
        {
            if(appearanceCategory==AppearanceCategory.Bowling)BowlWardrobe(unit);
            else if(appearanceCategory==AppearanceCategory.Dice)
                DrawAppearanceColumns(unit,1.15f,()=>DrawDicePreview(unit),()=>DrawDiceCatalog(unit));
            else
                DrawStyleCollection(appearanceCategory==AppearanceCategory.Cues,TableDestination.Practice,false,unit);
        }
        ImGui.EndChild();
    }

    private void DrawCollections(float unit,Vector2 view)
    {
        if(!collections)return;
        ImGui.SetNextWindowSize(Vector2.Min(new Vector2(950,630)*unit,view*.94f),ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(Vector2.Min(new Vector2(470,320)*unit,view*.94f),new(float.MaxValue));
        bool shown=ImGui.Begin("Appearances · Table collection###PoolsharkCollections",ref collections);
        try
        {
            if(!shown)return;
            DisplayHeading("CHOOSE A TABLE");
            DrawStyleCollection(false,destination,true,unit);
        }
        finally{ImGui.End();}
    }

    private static void DrawAppearanceColumns(float unit,float leftWeight,Action left,Action right)
    {
        float width=ClassicLayoutBudget(unit).X;
        if(width>=720*unit)
        {
            if(ImGui.BeginTable("##appearance-columns",2,ImGuiTableFlags.SizingStretchProp|ImGuiTableFlags.BordersInnerV,new Vector2(width,0)))
            {
                ImGui.TableSetupColumn("Preview",ImGuiTableColumnFlags.WidthStretch,leftWeight);
                ImGui.TableSetupColumn("Collection",ImGuiTableColumnFlags.WidthStretch,1);
                ImGui.TableNextColumn();left();
                ImGui.TableNextColumn();right();
                ImGui.EndTable();
            }
        }
        else
        {
            left();ImGui.Separator();right();
        }
    }

    private void DrawStyleCollection(bool cues,TableDestination target,bool dismissOnSelect,float unit)
    {
        DrawAppearanceColumns(unit,1.7f,()=>
        {
            if(cues){DrawCueInspection(unit);return;}
            AccentText(StyleName(inspectedTable));
            DrawTablePreview(inspectedTable,unit);
            ImGui.TextWrapped("Cabinet and cloth finish. The playing dimensions and pocket geometry are shared by every table.");
            bool editable=target!=TableDestination.Local||(matchMode&&!onlineMode&&!localStarted);
            ImGui.BeginDisabled(!editable||target==TableDestination.Practice&&settings.PracticeTable==inspectedTable);
            if(CyanButton(target switch
                {
                    TableDestination.Local=>"Select for local rack",
                    TableDestination.Public=>"Select for new room",
                    _=>"Use in practice"
                },new Vector2(0,32*unit)))
            {
                switch(target)
                {
                    case TableDestination.Local:match.Configure(match.Options with {Table=inspectedTable});ResetAim();break;
                    case TableDestination.Public:createOptions=createOptions with {Table=inspectedTable};break;
                    default:settings.PracticeTable=inspectedTable;saveSettings();break;
                }
                if(dismissOnSelect)collections=false;
            }
            ImGui.EndDisabled();
            if(!editable)ImGui.TextDisabled("Table style is set before the rack starts.");
            else if(target==TableDestination.Practice)
                ImGui.TextWrapped("Choose a shared match table style when creating a public room or starting a local rack.");
        },()=>
        {
            AccentText(cues?"CUE COLLECTION":"TABLE COLLECTION");
            if(cues)
            {
                foreach(var item in Enum.GetValues<CueStyle>())
                    if(ImGui.Selectable(StyleName(item)+(item==settings.Cue?"  ·  Equipped":"")+"###cue-"+item,item==inspectedCue,ImGuiSelectableFlags.None,new Vector2(0,28*unit)))inspectedCue=item;
            }
            else
            {
                foreach(var item in Enum.GetValues<TableStyle>())
                {
                    var palette=Palette(item);
                    var p=ImGui.GetCursorScreenPos();float width=Math.Max(1,ImGui.GetContentRegionAvail().X);
                    ImGui.PushID((int)item);
                    if(ImGui.InvisibleButton("##table-style",new Vector2(width,42*unit)))inspectedTable=item;
                    var d=ImGui.GetWindowDrawList();
                    d.AddRectFilled(p,p+new Vector2(width,42*unit),CircuitPanel,4*unit);
                    d.AddRect(p,p+new Vector2(width,42*unit),inspectedTable==item?CircuitCyan:CircuitEdge,4*unit);
                    d.AddRectFilled(p+new Vector2(7*unit,6*unit),p+new Vector2(62*unit,36*unit),palette.Rail,4*unit);
                    d.AddRectFilled(p+new Vector2(12*unit,11*unit),p+new Vector2(57*unit,31*unit),palette.Top,2*unit);
                    d.AddText(p+new Vector2(72*unit,(42*unit-ImGui.GetTextLineHeight())*.5f),0xffe9e5df,StyleName(item));
                    ImGui.PopID();
                }
            }
        });
    }

    private static void AccentText(string text) => ImGui.TextColored(CircuitCyan,text);

    private void DrawCueInspection(float unit)
    {
        AccentText(StyleName(inspectedCue));
        foreach(var (label,index) in new[] { ("Assembled",0),("Two-piece",1),("Inlay detail",2) })
        {
            if(index!=0 && ImGui.GetContentRegionAvail().X>=ImGui.CalcTextSize(label).X+16*unit) ImGui.SameLine();
            if(ImGui.Selectable(label,cueView==index,ImGuiSelectableFlags.None,new(ImGui.CalcTextSize(label).X+12*unit,0))) cueView=index;
        }
        ImGui.TextDisabled("58 in assembled");
        switch(cueView)
        {
            case 0: PreviewPiece(0,1,32,"Tip","29 in · joint","58 in · bumper"); break;
            case 1:
                PreviewPiece(0,.5f,25,"Tip","29 in shaft","Joint");
                PreviewPiece(.5f,1,32,"Joint","29 in butt","Bumper");
                break;
            default:
                PreviewPiece(0,.5f,37,"","Shaft finish","");
                PreviewPiece(.5f,1,53,"","Forearm · wrap · sleeve","");
                break;
        }
        ImGui.TextWrapped(CueLook(inspectedCue).Label);
        ImGui.BeginDisabled(settings.Cue==inspectedCue);
        if(CyanButton("Equip cue",new Vector2(0,32*unit))) { settings.Cue=inspectedCue; saveSettings(); nextAim=0; }
        ImGui.EndDisabled();

        void PreviewPiece(float from,float to,float thickness,string left,string middle,string right)
        {
            float w=Math.Max(1,ImGui.GetContentRegionAvail().X);
            var p=ImGui.GetCursorScreenPos();
            var dl=ImGui.GetWindowDrawList();
            float h=67*unit,pad=8*unit;
            dl.AddRectFilled(p,p+new Vector2(w,h),CircuitInk,5*unit);
            float span=Math.Max(1,w-pad*2);
            RenderCue(dl,p+new Vector2(pad,h*.40f),new(span/(to-from),0),from,to,thickness*unit,inspectedCue,true);
            float y=p.Y+h-24*unit;
            dl.AddLine(new(p.X+pad,y),new(p.X+w-pad,y),CircuitEdge);
            dl.AddText(new(p.X+(w-ImGui.CalcTextSize(middle).X)*.5f,y+4*unit),CircuitCyan,middle);
            if(w>=285*unit)
            {
                dl.AddText(new(p.X+pad,y+4*unit),CircuitMuted,left);
                dl.AddText(new(p.X+w-pad-ImGui.CalcTextSize(right).X,y+4*unit),CircuitMuted,right);
            }
            ImGui.Dummy(new(w,h));
        }
    }

    private static void DrawTablePreview(TableStyle style,float unit)
    {
        float w=MathF.Max(1,MathF.Min(ImGui.GetContentRegionAvail().X,640*unit));
        float h=w*1.55f/2.82f;
        var p=ImGui.GetCursorScreenPos();
        var dl=ImGui.GetWindowDrawList();
        float scale=w/2.82f;
        var origin=p+new Vector2(.14f*scale);
        var far=origin+new Vector2((float)Practice.Width,(float)Practice.Height)*scale;
        var palette=Palette(style);
        DrawCabinet(dl,p,p+new Vector2(w,h),origin,far,unit,style);
        dl.AddRectFilledMultiColor(origin,far,palette.Top,palette.Top,palette.Bottom,palette.Bottom);
        DrawCushions(dl,origin,scale,palette.Cushion,palette.Nose);
        for(int i=0;i<Practice.Pockets.Count;i++)
        {
            var pocket=Practice.PocketWell(i);
            dl.AddCircleFilled(origin+new Vector2((float)pocket.X,(float)pocket.Y)*scale,(float)Practice.PocketRadius(i)*scale,0xff0e141d);
        }
        ImGui.Dummy(new(w,h));
    }
}

