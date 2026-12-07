using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private const uint CircuitInk=0xff101724, CircuitPanel=0xff1a273a, CircuitEdge=0xff483b2b,
        CircuitCyan=0xffffea94, CircuitMuted=0xffb6ab97;
    private bool collections;
    private int collectionTab, cueView=1;
    private CueStyle inspectedCue;
    private TableStyle inspectedTable;
    private enum TableDestination { Practice, Local, Public }
    private TableDestination destination;

    private void OpenCollection(int tab,TableDestination target=TableDestination.Practice)
    {
        if(!collections) { inspectedCue=settings.Cue; inspectedTable=settings.PracticeTable; }
        collectionTab=tab;
        if(tab==1)
        {
            destination=target;
            inspectedTable=target switch
            {
                TableDestination.Local=>match.Options.Table, TableDestination.Public=>createOptions.Table,
                _=>settings.PracticeTable
            };
        }
        collections=true;
    }

    private void DrawCollections(float unit,Vector2 view)
    {
        if(!collections) return;
        ImGui.SetNextWindowSize(Vector2.Min(new Vector2(950,630)*unit,view*.94f),ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(Vector2.Min(new Vector2(470,320)*unit,view*.94f),new(float.MaxValue));
        var shown=ImGui.Begin("After Hours · Collections###PoolsharkCollections",ref collections);
        try
        {
            if(!shown) return;
            DisplayHeading("POOLSHARK   /   AFTER HOURS");
            if(NavTab("Cues",collectionTab==0,unit)) collectionTab=0;
            ImGui.SameLine();
            if(NavTab("Tables",collectionTab==1,unit)) collectionTab=1;
            ImGui.Separator();
            bool cues=collectionTab==0;
            ImGui.TextUnformatted(cues?"The cue collection":"The table collection");
            var available=ImGui.GetContentRegionAvail();
            float listWidth=Math.Clamp(available.X*.34f,135*unit,310*unit);
            if(ImGui.BeginChild("##inspection",new(available.X-listWidth-ImGui.GetStyle().ItemSpacing.X,0),true))
            {
                if(cues) DrawCueInspection(unit);
                else
                {
                    AccentText(StyleName(inspectedTable));
                    DrawTablePreview(inspectedTable,unit);
                    ImGui.TextWrapped("Cabinet and felt finish only. Playing surface and pocket geometry stay the same.");
                    bool editable=destination!=TableDestination.Local||(matchMode&&!onlineMode&&!localStarted);
                    ImGui.BeginDisabled(!editable);
                    if(ImGui.Button(destination switch
                    {
                        TableDestination.Local=>"Select for local rack",TableDestination.Public=>"Select for new room",_=>"Use in practice"
                    }))
                    {
                        switch(destination)
                        {
                            case TableDestination.Local: match.Configure(match.Options with {Table=inspectedTable}); ResetAim(); break;
                            case TableDestination.Public: createOptions=createOptions with {Table=inspectedTable}; break;
                            default: settings.PracticeTable=inspectedTable; saveSettings(); break;
                        }
                        collections=false;
                    }
                    ImGui.EndDisabled();
                    if(!editable) ImGui.TextDisabled("Table style is set before the rack starts.");
                }
            }
            ImGui.EndChild();
            ImGui.SameLine();
            if(ImGui.BeginChild("##collectioncatalog",new(0,0),true))
            {
                if(cues)
                {
                    foreach(var item in Enum.GetValues<CueStyle>())
                        if(ImGui.Selectable(StyleName(item)+(item==settings.Cue?"  ·  Equipped":"")+"###cue-"+item,item==inspectedCue)) inspectedCue=item;
                }
                else
                {
                    foreach(var item in Enum.GetValues<TableStyle>())
                        if(ImGui.Selectable(StyleName(item),item==inspectedTable)) inspectedTable=item;
                }
            }
            ImGui.EndChild();
        }
        finally { ImGui.End(); }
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
        if(ImGui.Button("Equip cue")) { settings.Cue=inspectedCue; saveSettings(); nextAim=0; }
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
