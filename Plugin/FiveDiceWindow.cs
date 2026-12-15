using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private const int DiceRollDuration=1450;
    private long diceAnimationEnd;
    private (string Game,int Turn,int Rolls) diceTrayState;
    private readonly DiceMotion[] diceMotions=new DiceMotion[5];

    private void DrawFiveDice(BoardGameView state,int viewer,bool canAct,float unit,string game,Func<int,string> player,Action<BoardMove> act)
    {
        long now=Environment.TickCount64;
        var key=(game,state.Turn,state.Rolls);
        if(diceTrayState!=key)
        {
            bool newRoll=diceTrayState.Game==game&&state.Rolls>0&&
                (diceTrayState.Turn!=state.Turn||state.Rolls>diceTrayState.Rolls);
            diceTrayState=key;
            diceAnimationEnd=newRoll&&state.DiceHeld!=31?now+DiceRollDuration:0;
            uint seed=(uint)Random.Shared.NextInt64(0,1L<<32);
            int rollingCount=Enumerable.Range(0,5).Count(i=>(state.DiceHeld&(1<<i))==0);
            int index=0;
            for(int i=0;i<5;i++)
                if((state.DiceHeld&(1<<i))==0)diceMotions[i]=DiceMotion.For(seed,index++,rollingCount,DiceRollDuration);
            if(newRoll)boardHeld=state.DiceHeld;
        }
        bool rolling=now<diceAnimationEnd;
        float trayHeight=174*unit;
        float scoreHeight=Math.Clamp(ImGui.GetContentRegionAvail().Y-trayHeight-75*unit,120*unit,460*unit);
        AccentText("SCORECARD");
        if(ImGui.BeginChild("##dice-scorecard",new(0,scoreHeight),true))
        {
            if(ImGui.BeginTable("##dice-scores",state.SeatCount+1,ImGuiTableFlags.Borders|ImGuiTableFlags.RowBg))
            {
                ImGui.TableSetupColumn("Category");
                for(int i=0;i<state.SeatCount;i++)ImGui.TableSetupColumn(player(i));
                ImGui.TableHeadersRow();
                for(int row=0;row<BoardGame.DiceCategories.Count;row++)
                {
                    ImGui.TableNextRow();ImGui.TableNextColumn();ImGui.TextUnformatted(BoardGame.DiceCategories[row]);
                    for(int i=0;i<state.SeatCount;i++)
                    {
                        ImGui.TableNextColumn();
                        int? score=state.Cards![i][row];
                        if(i==viewer&&canAct&&state.Rolls>0&&!score.HasValue)
                        {
                            ImGui.BeginDisabled(rolling);
                            string label=rolling?"Score":$"Score {BoardGame.DiceScore(state.Dice!,row)}";
                            if(ImGui.SmallButton($"{label}##dice-score-{row}"))act(new("score",row));
                            ImGui.EndDisabled();
                        }
                        else ImGui.TextUnformatted(score?.ToString()??"—");
                    }
                }
                ImGui.EndTable();
            }
        }
        ImGui.EndChild();

        AccentText("DICE TRAY");
        var origin=ImGui.GetCursorScreenPos();
        float width=Math.Max(1,ImGui.GetContentRegionAvail().X);
        var draw=ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin,origin+new Vector2(width,trayHeight),0xff42604c,10*unit);
        draw.AddRect(origin,origin+new Vector2(width,trayHeight),0xff577d91,10*unit);
        draw.AddRect(origin+new Vector2(5*unit),origin+new Vector2(width-5*unit,trayHeight-5*unit),0xff70907b,7*unit);
        float stride=Math.Min(width/5.5f,133*unit);
        float size=Math.Min(stride*.68f,82*unit);
        var cell=new Vector2(stride,trayHeight);
        float elapsed=DiceRollDuration-(diceAnimationEnd-now);
        draw.PushClipRect(origin,origin+new Vector2(width,trayHeight),true);
        for(int i=0;i<5;i++)
        {
            var center=origin+new Vector2(width/2+(i-2)*stride,trayHeight*.58f);
            bool held=(boardHeld&(1<<i))!=0;
            bool animated=rolling&&(state.DiceHeld&(1<<i))==0;
            ImGui.SetCursorScreenPos(center-new Vector2(size/2));
            ImGui.BeginDisabled(!canAct||rolling||state.Rolls is 0 or >=3);
            if(ImGui.InvisibleButton($"##die-{i}",new(size)))boardHeld^=1<<i;
            ImGui.EndDisabled();
            var motion=diceMotions[i];
            float progress=animated?motion.Progress(elapsed):1;
            var offset=animated?motion.Offset(progress,cell):Vector2.Zero;
            var rotation=animated?motion.Rotation(progress,Quaternion.Identity):Quaternion.Identity;
            draw.AddCircleFilled(center+new Vector2(offset.X,8*unit),size*.43f,0x400f1812);
            DrawTrayDie(draw,center+offset,size,state.Dice![i],rotation,held&&!animated);
            if(held&&!animated)
                PokerLabel(draw,"HELD",center+new Vector2(0,size*.61f),Math.Min(13*unit,size*.2f),0xffc4f5f5);
        }
        draw.PopClipRect();
        ImGui.SetCursorScreenPos(origin+new Vector2(0,trayHeight+6*unit));
        ImGui.BeginDisabled(!canAct||rolling||state.Rolls>=3||state.Rolls>0&&boardHeld==31);
        if(ImGui.Button(state.Rolls==0?"Roll dice":$"Roll again ({3-state.Rolls} left)"))act(new("roll",boardHeld));
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.TextDisabled(rolling?"Rolling…":"Click a die to hold it. Use Score to assign the roll.");
    }

    private static void DrawTrayDie(ImDrawListPtr draw,Vector2 center,float size,int face,Quaternion rotation,bool held)
    {
        if(face==0)
        {
            draw.AddRect(center-new Vector2(size/2),center+new Vector2(size/2),0xff91b39f,6);
            return;
        }
        int adjacent=Enumerable.Range(1,6).First(n=>n!=face&&n!=7-face);
        int top=Enumerable.Range(1,6).First(n=>n!=face&&n!=7-face&&n!=adjacent&&n!=7-adjacent);
        DrawFace(Vector3.UnitZ,Vector3.UnitX,Vector3.UnitY,face,held?0xffb3ecf0:0xfff1e8d8);
        DrawFace(-Vector3.UnitZ,-Vector3.UnitX,Vector3.UnitY,7-face,0xffdbd0bd);
        DrawFace(Vector3.UnitX,-Vector3.UnitZ,Vector3.UnitY,adjacent,0xffc4b89f);
        DrawFace(-Vector3.UnitX,Vector3.UnitZ,Vector3.UnitY,7-adjacent,0xffc4b89f);
        DrawFace(-Vector3.UnitY,Vector3.UnitX,Vector3.UnitZ,top,0xffe6dcca);
        DrawFace(Vector3.UnitY,Vector3.UnitX,-Vector3.UnitZ,7-top,0xffaa9e87);

        Vector2 Project(Vector3 point)
        {
            var p=Vector3.Transform(point,rotation);
            return center+new Vector2(p.X,p.Y)*(size*.5f);
        }
        void DrawFace(Vector3 normal,Vector3 right,Vector3 down,int value,uint color)
        {
            if(Vector3.Transform(normal,rotation).Z<=.001f)return;
            var a=Project(normal-right-down);
            var b=Project(normal+right-down);
            var c=Project(normal+right+down);
            var d=Project(normal-right+down);
            draw.AddQuadFilled(a,b,c,d,color);
            draw.AddQuad(a,b,c,d,0xff594a3d);
            void Pip(float x,float y)
            {
                var p=normal+right*x+down*y;
                const float radius=.14f;
                draw.AddQuadFilled(Project(p-right*radius),Project(p-down*radius),
                    Project(p+right*radius),Project(p+down*radius),0xff392c23);
                draw.AddQuadFilled(Project(p-right*radius*.71f-down*radius*.71f),Project(p+right*radius*.71f-down*radius*.71f),
                    Project(p+right*radius*.71f+down*radius*.71f),Project(p-right*radius*.71f+down*radius*.71f),0xff392c23);
            }
            if(value%2!=0)Pip(0,0);
            if(value>=2){Pip(-.48f,-.48f);Pip(.48f,.48f);}
            if(value>=4){Pip(-.48f,.48f);Pip(.48f,-.48f);}
            if(value==6){Pip(-.48f,0);Pip(.48f,0);}
        }
    }
}
