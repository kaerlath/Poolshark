using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private readonly PoolPlayback practiceShots=new(),matchShots=new();
    private PoolPlayback? currentPlayback;
    private PoolPlayback.View poolView;
    private double? replayPosition;
    private float replaySpeed=.5f;
    private bool replayPaused,replaySeek;
    private V replayCue;
    private long replayUpdated;
    private bool PoolReplaying=>replayPosition.HasValue;
    private IReadOnlyList<Ball> DisplayedPoolBalls=>poolView.Balls??game.Balls;

    private void RecordLocalPoolSample(Practice table)
        =>(table==practice?practiceShots:matchShots).Record(table);

    private void UpdatePoolPlayback(long now)
    {
        var playback=onlineMode?online.Playback:matchMode?matchShots:practiceShots;
        bool changed=playback!=currentPlayback;
        currentPlayback=playback;
        if(changed||game.Active||game.Cue.Position!=replayCue||onlineMode&&!online.Connected)
            replayPosition=null;
        if(playback is null){poolView=default;return;}
        if(!onlineMode)playback.Record(game);

        if(replayPosition.HasValue&&!replayPaused)
            replayPosition+=Math.Max(0,now-replayUpdated)*replaySpeed/(1000*Practice.StepSeconds);
        replayUpdated=now;
        var previous=poolView;
        poolView=playback.Read(now,replayPosition,previous.Tick);
        bool newShot=changed||previous.Rack!=poolView.Rack||previous.Shot!=poolView.Shot;
        if(PoolReplaying&&(newShot||poolView.Moving))
        {
            // An online opponent can shoot or re-rack during a private replay.
            replayPosition=null;
            poolView=playback.Read(now,null,-1);
        }
        bool strike=newShot&&poolView.FirstTick==0&&poolView.Moving&&poolView.Tick<48;
        if(!replaySeek)PlayPoolImpact(now,strike,poolView.Impact);
        replaySeek=false;
        if(PoolReplaying&&poolView.Tick>=poolView.LastTick)replayPaused=true;
    }

    private void DrawPoolReplayButton()
    {
        bool available=poolView.LastTick>poolView.FirstTick&&!poolView.Moving&&!game.Active&&
            !waitingForShot&&!EditingLayout&&(!onlineMode||online.Connected);
        ImGui.BeginDisabled(!available);
        if(ImGui.SmallButton("Replay last shot"))
        {
            replayCue=game.Cue.Position;
            RestartPoolReplay();
        }
        ImGui.EndDisabled();
    }

    private void RestartPoolReplay()
    {
        replayPosition=poolView.FirstTick;
        replayPaused=false;
        replayUpdated=Environment.TickCount64;
        replaySeek=true;
        Array.Clear(pocketFade);
        if(poolView.FirstTick==0)PlayPoolImpact(replayUpdated,true,null);
    }

    private void DrawPoolReplayControls()
    {
        AccentText(poolView.FirstTick>0?"SHOT REPLAY · FROM JOIN":"SHOT REPLAY");
        ImGui.SameLine();
        if(CyanButton("Return to table"))
        {
            replayPosition=null;
            replaySeek=true;
            Array.Clear(pocketFade);
            return;
        }
        ImGui.SameLine();
        if(ImGui.Button(replayPaused?"Play":"Pause"))
        {
            if(poolView.Tick>=poolView.LastTick)RestartPoolReplay();
            else replayPaused=!replayPaused;
        }
        ImGui.SameLine();
        if(ImGui.Button("Restart"))RestartPoolReplay();
        foreach(float speed in new[]{.25f,.5f,1f})
        {
            ImGui.SameLine();
            if(ImGui.RadioButton($"{speed:0.##}x",replaySpeed==speed))replaySpeed=speed;
        }
        float elapsed=(float)((poolView.Tick-poolView.FirstTick)*Practice.StepSeconds);
        float duration=(float)((poolView.LastTick-poolView.FirstTick)*Practice.StepSeconds);
        ImGui.SetNextItemWidth(-1);
        if(ImGui.SliderFloat("##shot-playback",ref elapsed,0,duration,$"%.2f / {duration:F2} s"))
        {
            replayPosition=poolView.FirstTick+elapsed/Practice.StepSeconds;
            replaySeek=true;
            Array.Clear(pocketFade);
        }
        if(onlineMode)ImGui.TextDisabled("Live play and the shot clock continue during replay.");
    }
}
