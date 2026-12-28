using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;
namespace Poolshark;

internal sealed partial class TableWindow
{
    private BowlMode localMode;
    private LaneOil localOil;
    private BowlingMatch localLane=new(BowlingFormat.Singles2,solo:true);
    private bool ghost=true,guide,closeup=true;
    private float spinRate=1;
    private ComputerBowl lastDelivery;
    private double lastDeck=-100;
    private string bowlBanner="";
    private int soundStage;
    private static readonly string[] bowlOpponents=["Solo","Local players","Beginner","Intermediate","Advanced","Expert"];
    private static string LaneLabel(BowlMode m)=>m switch{BowlMode.NoTap=>"Nine-pin no-tap",BowlMode.SpareChallenge=>"Spare challenge",BowlMode.Baker=>"Baker doubles",BowlMode.Drills=>"Practice drills",_=>m.ToString()};
    private static T LanePick<T>(string text,T current,float width,Func<T,bool>? allow=null) where T:struct,Enum
    {
        string Label(T v)=>v is BowlMode mode?LaneLabel(mode):v.ToString();
        ImGui.SetNextItemWidth(width);
        if(ImGui.BeginCombo(text,Label(current))){
            foreach(var v in Enum.GetValues<T>())if((allow==null||allow(v))&&ImGui.Selectable(Label(v),v.Equals(current)))current=v;
            ImGui.EndCombo();
        }
        return current;
    }
    private static MatchOptions LaneSetup(MatchOptions o)
    {
        var f=o.Bowling!.Value;
        float w=ImGui.GetFontSize()*10;
        var m=LanePick("Game",BowlingMatch.Supports(o.LaneMode,f)?o.LaneMode:0,w,k=>BowlingMatch.Supports(k,f));
        var oil=LanePick("Oil",o.Oil,w);
        var lane=LanePick("Lane",o.Lane,w);
        return o with {LaneMode=m,Oil=oil,Lane=lane};
    }
    private void BowlWardrobe(float u)
    {
        DisplayHeading("BOWLING   /   PRO SHOP");
        var ball=LanePick("Construction",settings.BowlingBall,185*u);
        var skin=LanePick("Ball finish",settings.BowlingSkin,185*u);
        var lane=LanePick("Lane finish",settings.BowlingLaneStyle,185*u);
        bool left=settings.LeftBowl;
        ImGui.Checkbox("Left-handed release",ref left);
        if(ball!=settings.BowlingBall||skin!=settings.BowlingSkin||lane!=settings.BowlingLaneStyle||left!=settings.LeftBowl){
            settings.BowlingBall=ball;settings.BowlingSkin=skin;settings.BowlingLaneStyle=lane;settings.LeftBowl=left;saveSettings();
        }
        ImGui.TextWrapped(ball switch{BallType.Plastic=>"Minimal hook for straight spare attempts.",BallType.Urethane=>"Smooth, controlled turn.",BallType.Pearl=>"Delayed turn with a stronger finish.",BallType.Heavyweight=>"More momentum at a lower release speed.",BallType.Lightweight=>"Higher release speed and more deflection.",_=>"Balanced speed and grip."});
        var p=ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(190,190)*u);
        PaintBall(ImGui.GetWindowDrawList(),p+new Vector2(94)*u,78*u,skin,(float)BowlingTime);
        ImGui.TextWrapped("Construction affects handling. The finish is cosmetic. Public games use the host's lane settings.");
    }
    private static void PaintBall(ImDrawListPtr d,Vector2 pos,float r,BowlSkin skin,float angle)
    {
        uint color=skin switch{BowlSkin.Ruby=>0xff4534d0,BowlSkin.Marble=>0xff72cafa,BowlSkin.Crystal=>0xffdbc447,BowlSkin.Obsidian=>0xff564333,BowlSkin.Lightning=>0xffc43975,BowlSkin.Flame=>0xff227af7,BowlSkin.Prismatic=>0xffc951ad,_=>0xffde6532};
        d.AddCircleFilled(pos+new Vector2(.18f,.25f)*r,r,0x60090910,36);
        d.AddCircleFilled(pos,r,0xff181020,40);
        d.AddCircleFilled(pos-new Vector2(.04f,.05f)*r,r*.92f,color,40);
        d.AddCircleFilled(pos-new Vector2(.17f,.2f)*r,r*.72f,0x32fffdf0,32);
        for(int k=0;k<4;k++){
            var a=pos;
            for(int i=-8;i<=8;i++){
                float x=i/10f,y=(k-1.5f)*.24f+.14f*MathF.Sin(x*5+angle+k);
                if(skin==BowlSkin.Lightning)y+=.075f*(i%2);
                var b=pos+new Vector2(x,y)*r;
                if(i>-8)d.AddLine(a,b,skin==BowlSkin.Flame?0xb066efff:skin==BowlSkin.Prismatic?(k%2==0?0xc0fff857:0xb06bcdff):0x87ffffff,Math.Max(1,r*.047f));
                a=b;
            }
        }
        for(int i=0;i<3;i++){
            float t=angle+(i==2?.53f:0);
            if(MathF.Cos(t)>0)d.AddCircleFilled(pos+r*new Vector2((i==0?-.22f:i==1?.22f:0),.77f*MathF.Sin(t)),r*.115f,0xff150e12,12);
        }
        d.AddCircleFilled(pos-r*new Vector2(.38f,.48f),r*.16f,0xafffffff,16);
    }
    private void LaneControls(float u)
    {
        var mode=LanePick("##lane-mode",localMode,160*u);
        ImGui.SameLine();
        var oil=LanePick("Oil",localOil,100*u);
        bool reset=mode!=localMode||oil!=localOil;
        localMode=mode;localOil=oil;
        ImGui.SameLine();
        if(mode==BowlMode.Drills)bowlingOpponent=0;
        else{
            if(mode is BowlMode.Baker or BowlMode.Elimination&&bowlingOpponent==0)bowlingOpponent=1;
            ImGui.SetNextItemWidth(155*u);
            if(ImGui.BeginCombo("Opponent",bowlOpponents[bowlingOpponent])){
                for(int i=mode is BowlMode.Baker or BowlMode.Elimination?1:0;i<6;i++)
                    if(ImGui.Selectable(bowlOpponents[i],i==bowlingOpponent)){bowlingOpponent=i;reset=true;}
                ImGui.EndCombo();
            }
        }
        if(reset)ResetBowling();
        if(localMode==BowlMode.Drills){
            ImGui.TextUnformatted("Standing pins");
            for(int i=0;i<10;i++){
                ImGui.SameLine();
                if(NavTab((i+1).ToString()+"##practice-pin"+i,(localLane.DrillMask&(1<<i))!=0,u)&&!bowlingAnimating){
                    int mask=localLane.DrillMask^(1<<i);if(mask!=0)localLane.DrillMask=mask;
                }
            }
        }
    }
    private void LaneAudio(int sample,BowlingRoll r)
    {
        int stage=sample>=r.Frames.Length?3:r.Gutter>=0&&sample>=r.Gutter||r.Contact>=0&&sample>=r.Contact?2:1;
        if(stage<=soundStage)return;
        soundStage=stage;
        if(settings.BowlingSounds)PlayGameSound(stage switch{1=>"bowl-roll.wav",3=>"bowl-rack.wav",_=>r.Contact>=0?"bowl-hit.wav":"bowl-gutter.wav"});
    }

    private void DrawLaneScore(BowlingFrame frame,BowlMode mode,TableFrame? live,float unit)
    {
        bool challenge=mode is BowlMode.SpareChallenge or BowlMode.Elimination or BowlMode.Precision;
        if(mode==BowlMode.Baker)ImGui.TextWrapped("Baker doubles · Players 1 and 3 vs 2 and 4 · Alternate frames");
        if(mode==BowlMode.Elimination)ImGui.TextWrapped("One roll each. The lowest score drops out. Ties survive. Highest surviving total wins after ten rounds.");
        if(mode==BowlMode.Precision)ImGui.TextWrapped("Hit gold pins for 10 points each. Other pins cost 2 points each.");
        if(mode==BowlMode.SpareChallenge)ImGui.TextWrapped("One shot per leave · Clear all standing pins for 10 points.");
        if(mode!=BowlMode.Drills&&ImGui.BeginTable("##bowling-score",11,ImGuiTableFlags.Borders|ImGuiTableFlags.RowBg)){
            ImGui.TableSetupColumn("Bowler",ImGuiTableColumnFlags.WidthFixed,Math.Min(175*unit,ImGui.GetContentRegionAvail().X*.23f));
            for(int f=0;f<10;f++)ImGui.TableSetupColumn((f+1).ToString());
            ImGui.TableHeadersRow();
            for(int row=0;row<frame.Rolls.Length;row++){
                ImGui.TableNextRow();ImGui.TableNextColumn();
                string label=mode==BowlMode.Baker?$"Team {row+1}":live!=null?$"{(live.Options.TeamPlay?$"T{row%2+1} · ":"")}{SeatName(live,row)}":BowlingPlayer(row);
                if((frame.Eliminated&(1<<row))!=0)label="OUT · "+label;
                if(row==(mode==BowlMode.Baker?bowlingPlayer%2:bowlingPlayer)&&!frame.Complete)label="> "+label;
                uint[] colors=[0xfffada80,0xff83cfff,0xffb4f196,0xffefacf7,0xffaea5ff,0xff9fe4e8,0xffbfcdda,0xffcca997];
                ImGui.PushStyleColor(ImGuiCol.Text,colors[live?.Options.TeamPlay==true&&mode!=BowlMode.Baker?row%2:row]);
                ImGui.TextUnformatted(label);ImGui.PopStyleColor();
                if(ImGui.IsItemHovered())ImGui.SetTooltip(label);
                for(int f=0;f<10;f++){
                    ImGui.TableNextColumn();
                    int? total=frame.Totals[row][f];
                    ImGui.TextUnformatted(challenge?total.HasValue?frame.Rolls[row][f][0].ToString():" ":BowlingMatch.MarksFor(frame.Rolls[row][f]));
                    ImGui.TextDisabled(total?.ToString()??" ");
                }
            }
            ImGui.EndTable();
        }
    }
}
