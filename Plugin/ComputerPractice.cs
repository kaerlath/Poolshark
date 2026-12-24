using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private bool computerMode, computerSkipDelay;
    private ComputerSkill computerSkill=ComputerSkill.Beginner;
    private bool ComputerMatch=>computerMode&&matchMode&&!onlineMode;
    private bool ComputerTurn=>ComputerMatch&&localStarted&&!match.Aborted&&
        match.State.Phase!=EightBallPhase.Finished&&match.State.Shooter>0;
    private Task<ComputerShot>? computerJob;
    private CancellationTokenSource? computerCancel;
    private ComputerShot? computerAim;
    private long computerFireAt;
    private int computerOpportunity;

    private string LocalPlayer(int index)
    {
        if(!ComputerMatch)return $"Player {index+1}";
        if(index==0)return "You";
        return match.Options.SeatsRequired>2?$"CPU {index}":$"Computer ({computerSkill})";
    }
    private void CancelComputerTurn()
    {
        computerCancel?.Cancel();
        computerCancel?.Dispose();
        computerCancel=null; computerJob=null; computerAim=null;
    }
    private void DrawComputerSetup()
    {
        if(ComputerMatch&&!localStarted)
        {
            AccentText("PRACTICE  /  COMPUTER OPPONENT");
            ImGui.SetNextItemWidth(140);
            if(ImGui.BeginCombo("Computer skill",computerSkill.ToString()))
            {
                foreach(var skill in Enum.GetValues<ComputerSkill>())
                    if(ImGui.Selectable(skill.ToString(),computerSkill==skill)) computerSkill=skill;
                ImGui.EndCombo();
            }
            ImGui.Checkbox("Skip thinking delay",ref computerSkipDelay);
            if(match.Options.SeatsRequired>2)
                ImGui.TextUnformatted($"You and {match.Options.SeatsRequired-1} computer opponents");
        }
        else if(!onlineMode&&!matchMode)
        {
            ImGui.BeginDisabled(practice.Active);
            if(ImGui.SmallButton("Play computer"))
            {
                computerMode=matchMode=true; localStarted=false; localRack=0; localFeed.Clear();
                match.Configure(new(AimGuide:settings.PracticeAimGuide??
                    (settings.PracticeGuides?GuideMode.Full:GuideMode.Off),Table:settings.PracticeTable,
                    Cloth:practice.Cloth,Pockets:practice.PocketsSetting));
                ResetAim();
            }
            ImGui.EndDisabled();
        }
    }
    private void RunComputerTurn(long now)
    {
        if(!ComputerTurn||match.Table.Active)
        {
            if(computerJob is not null||computerAim is not null) CancelComputerTurn();
            return;
        }
        int shooter=match.State.Shooter;
        string player=LocalPlayer(shooter);
        if(match.State.PushDecision)
        {
            var pass=ComputerOpponent.ReturnPush(TableWire.Capture(match,0));
            string offer=match.State.MissedCallChoice?"position after the missed call":"push-out";
            if(match.DecidePush(pass)) LocalNote(pass?$"{player} returned the {offer}.":$"{player} accepted the {offer}.");
            return;
        }
        if(match.NeedsPlacement)
        {
            var placement=ComputerOpponent.Placement(TableWire.Capture(match,0),computerSkill);
            if(placement is V point&&match.PlaceCue(point)) LocalNote($"{player} placed the cue ball.");
            else
            {
                LocalNote($"{player} could not place the cue ball.");
                if(match.Forfeit(shooter)) EndLocalTurn();
            }
            return;
        }
        if(!match.CanShoot) return;
        if(computerAim is { } shot)
        {
            if(now<computerFireAt) return;
            computerAim=null;
            bool isCall=NeedsCall;
            if(match.Shoot(shot.Angle,shot.Speed,shot.English,false,shot.Ball,shot.Pocket,elevation:shot.Elevation))
            {
                if(isCall) LocalNote($"{player} called ball {shot.Ball} in the {PocketNames[shot.Pocket].ToLowerInvariant()} pocket.");
                LocalNote($"{player} · {shot.Intent}.");
                ResetAim();
            }
            else
            {
                LocalNote($"{player} could not take its planned shot.");
                if(match.Forfeit(shooter)) EndLocalTurn();
            }
            return;
        }
        if(computerJob is { IsCompleted:true } completed)
        {
            computerJob=null; computerCancel?.Dispose(); computerCancel=null;
            try
            {
                computerAim=completed.GetAwaiter().GetResult();
                computerFireAt=now+(computerSkipDelay?0:470);
            }
            catch(OperationCanceledException) {}
            catch(Exception)
            {
                LocalNote($"{player} could not plan a shot.");
                if(match.Forfeit(shooter)) EndLocalTurn();
            }
            return;
        }
        if(computerJob is not null) return;
        var frame=TableWire.Capture(match,0);
        var skill=computerSkill;
        int seed=unchecked(++computerOpportunity*69827+localRack*137);
        computerCancel=new();
        var stop=computerCancel.Token;
        computerJob=Task.Run(()=>ComputerOpponent.Plan(frame,skill,seed,stop),stop);
    }
}
