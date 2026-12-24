using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private bool editLayout;
    private int editId=1,drillSlot=1;
    private string drillHint="";
    private bool EditingLayout=>!IsMatch&&editLayout;
    private Practice? beforePracticeShot;
    private PoolStats practiceStatistics=new();
    private (double Angle,float Power,float X,float Y,float Lift) practiceAim;

    private static MatchOptions PickConditions(MatchOptions options)
    {
        float unit=ImGui.GetFontSize()/16;
        bool wide=ImGui.GetContentRegionAvail().X>=420*unit;
        ImGui.SetNextItemWidth(112*unit);
        if(ImGui.BeginCombo("Cloth speed",options.Cloth.ToString()))
        {
            foreach(var speed in Enum.GetValues<ClothSpeed>())
                if(ImGui.Selectable(speed.ToString(),speed==options.Cloth))options=options with {Cloth=speed};
            ImGui.EndCombo();
        }
        if(wide)ImGui.SameLine();
        ImGui.SetNextItemWidth(132*unit);
        if(ImGui.BeginCombo("Pockets",options.Pockets.ToString()))
        {
            foreach(var size in Enum.GetValues<PocketSize>())
                if(ImGui.Selectable(size.ToString(),size==options.Pockets))options=options with {Pockets=size};
            ImGui.EndCombo();
        }
        return options;
    }

    private bool ShootPractice(double speed,V offset)
    {
        var copy=practice.CopyLayout();
        if(!practice.Shoot(angle,speed,offset,Elevation))return false;
        beforePracticeShot=copy;
        practiceAim=(angle,power,spinX,spinY,elevation);
        return true;
    }
    private void RecordPracticeStats()
    {
        bool scratch=practice.Events.Any(e=>e.Kind==ShotEventKind.Pocket&&e.Ball==0);
        practiceStatistics=practiceStatistics.Record(practice.Events,new(default,scratch?Foul.Scratch:Foul.None));
    }
    private void ClearPracticeShot()
    {
        beforePracticeShot=null;
        drillHint="";
        ResetAim();
    }
    private void EditPracticeBall(V location)
    {
        if(!practice.EditBall(editId,location))
        {
            drillHint="Choose a clear spot on the cloth.";
            return;
        }
        ClearPracticeShot();
        if(editId<15)editId++;
    }
    private void DrawPracticeTools(float unit)
    {
        ImGui.SameLine();
        ImGui.BeginDisabled(practice.Active||PoolReplaying);
        ImGui.BeginDisabled(beforePracticeShot is null);
        if(ImGui.SmallButton("Retry shot")&&beforePracticeShot is { } previous&&practice.RestoreLayout(previous))
        {
            editLayout=false;
            ResetAim();
            (angle,power,spinX,spinY,elevation)=practiceAim;
            locked=true;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if(ImGui.SmallButton(editLayout?"Finish layout":"Edit layout"))
        {
            editLayout=!editLayout;
            drillHint="";
            ResetAim();
        }
        ImGui.SameLine();
        if(ImGui.SmallButton("Saved drills"))ImGui.OpenPopup("##drillStorage");
        if(ImGui.BeginPopup("##drillStorage"))
        {
            ImGui.SetNextItemWidth(115*unit);
            ImGui.SliderInt("Slot",ref drillSlot,1,5,"%d / 5");
            drillSlot=Math.Clamp(drillSlot,1,5);
            var saved=settings.SavedDrills.ElementAtOrDefault(drillSlot-1);
            bool filled=!string.IsNullOrEmpty(saved);
            ImGui.BeginDisabled(!filled);
            if(ImGui.Button("Load")&&PracticeDrill.TryLoad(practice,saved))
            {
                ClearPracticeShot();
                editLayout=false;
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.BeginDisabled(practice.Cue.Pocketed);
            if(ImGui.Button(filled?"Replace saved drill":"Save layout"))
            {
                var drills=settings.SavedDrills;
                Array.Resize(ref drills,5);
                drills[drillSlot-1]=PracticeDrill.Save(practice);
                settings.SavedDrills=drills;
                saveSettings();
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndDisabled();
            if(practice.Cue.Pocketed)ImGui.TextDisabled("Place the cue ball before saving.");
            ImGui.EndPopup();
        }
        ImGui.SameLine();
        if(ImGui.SmallButton($"{practice.Cloth} cloth · {practice.PocketsSetting} pockets"))ImGui.OpenPopup("##conditions");
        if(ImGui.BeginPopup("##conditions"))
        {
            var options=new MatchOptions(Cloth:practice.Cloth,Pockets:practice.PocketsSetting);
            var choice=PickConditions(options);
            if(options!=choice)
            {
                practice.ConfigureConditions(choice.Cloth,choice.Pockets);
                preview=null;
            }
            ImGui.EndPopup();
        }
        if(editLayout)
        {
            ImGui.SetNextItemWidth(90*unit);
            if(ImGui.BeginCombo("##practiceBall",editId==0?"Cue ball":$"Ball {editId}"))
            {
                for(int id=0;id<=15;id++)
                    if(ImGui.Selectable(id==0?"Cue ball":$"Ball {id}",editId==id))editId=id;
                ImGui.EndCombo();
            }
            ImGui.SameLine();
            ImGui.BeginDisabled(editId==0);
            if(ImGui.Button("Remove ball")&&practice.EditBall(editId,null))ClearPracticeShot();
            ImGui.EndDisabled();
            ImGui.SameLine();
            if(ImGui.Button("Clear objects"))
            {
                for(int i=1;i<=15;i++)practice.EditBall(i,null);
                editId=1;
                ClearPracticeShot();
            }
            ImGui.SameLine();
            ImGui.TextWrapped(drillHint.Length>0?drillHint:"Click the cloth to place the selected ball.");
        }
        ImGui.EndDisabled();
    }

    private void DrawPoolStandings(TableFrame? live)
    {
        var current=live?.State??match.State;
        if(current.Lives is not { } counts)return;
        var names=new List<string>();
        for(int seat=0;seat<counts.Length;seat++)
        {
            string name=live is null?LocalPlayer(seat):SeatName(live,seat,true);
            string group=Options.Game==GameKind.Cutthroat?$" ({5*seat+1}–{5*seat+5})":"";
            string amount=counts[seat]==0?"out":Options.Game==GameKind.Cutthroat?$"{counts[seat]} left":counts[seat]==1?"1 life":$"{counts[seat]} lives";
            names.Add($"{(seat==current.Shooter?"> ":"")}{name}{group} · {amount}");
        }
        ImGui.TextWrapped(string.Join("    /    ",names));
    }

    private void DrawPoolStatistics()
    {
        if(ImGui.SmallButton("Statistics"))ImGui.OpenPopup("##poolStats");
        if(!ImGui.BeginPopup("##poolStats"))return;
        AccentText(IsMatch?"RACK STATISTICS":"PRACTICE STATISTICS");
        PoolStats[] stats=onlineMode?frame?.Statistics??[]:matchMode?match.Statistics:[practiceStatistics];
        if(stats.Length==0)ImGui.TextDisabled("Statistics unavailable on this relay.");
        for(int seat=0;seat<stats.Length;seat++)
        {
            var s=stats[seat];
            string label=onlineMode&&frame is {} f?SeatName(f,seat):matchMode?LocalPlayer(seat):"You";
            string accuracy=s.Shots==0?"—":$"{100d*s.ScoringShots/s.Shots:0.#}%";
            ImGui.Separator();
            AccentText($"{label}   ·   {accuracy} scoring shots");
            ImGui.TextUnformatted($"Shots {s.Shots}    Pots {s.Pots}    Scratches {s.Scratches}    Banks {s.Banks}");
            ImGui.TextUnformatted($"Current streak {s.Run}    Longest streak {s.BestRun}");
        }
        ImGui.EndPopup();
    }
}
