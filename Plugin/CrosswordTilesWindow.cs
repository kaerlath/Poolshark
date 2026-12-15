using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private void DrawCrosswordTiles(BoardGameView state,bool canAct,float unit,Action<BoardMove> act)
    {
        if(state.Grid is not { } grid)return;
        ImGui.TextUnformatted($"{state.Bag} tiles in bag");
        ImGui.SameLine();
        ImGui.TextDisabled("2L / 3L letter bonus   ·   2W / 3W word bonus");
        bool hasRack=state.Rack is { Length:>0 };
        if(ImGui.BeginChild("##crossword-layout",Vector2.Zero,false))
        {
            float width=ImGui.GetContentRegionAvail().X;
            float height=ImGui.GetContentRegionAvail().Y;
            float rackTile=Math.Clamp(Math.Min(width/8f,height*.105f),48*unit,86*unit);
            float rackSpace=hasRack?rackTile+90*unit:0;
            float side=Math.Min(Math.Max(1,width-14*unit),Math.Max(390*unit,height-rackSpace-16*unit));
            DrawCrosswordBoard(state,grid,canAct,side,unit);
            if(hasRack)DrawCrosswordRack(state.Rack!,canAct,Math.Min(rackTile,width/8f),unit,act);
        }
        ImGui.EndChild();
    }

    private void DrawCrosswordBoard(BoardGameView state,string grid,bool canAct,float side,float unit)
    {
        const int columns=BoardGame.GridSize;
        float pitch=side/columns;
        float gap=Math.Clamp(pitch*.055f,1,3*unit);
        float size=Math.Max(1,pitch-gap);
        float width=ImGui.GetContentRegionAvail().X;
        var edge=ImGui.GetCursorScreenPos();
        var start=edge+new Vector2(Math.Max(0,(width-side)*.5f),5*unit);
        var draw=ImGui.GetWindowDrawList();
        draw.AddRectFilled(start-new Vector2(5*unit),start+new Vector2(side+5*unit),0xff282017,7*unit);
        draw.AddRect(start-new Vector2(5*unit),start+new Vector2(side+5*unit),0xff78634f,7*unit);
        ImGui.PushStyleColor(ImGuiCol.Button,0);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered,0);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive,0);
        for(int cell=0;cell<grid.Length;cell++)
        {
            var draft=placedLetters.FirstOrDefault(t=>t.Cell==cell);
            bool blank=draft is not null?state.Rack![draft.RackIndex]=='?':state.BlankCells?.Contains(cell)==true;
            char letter=draft is null?grid[cell]:blank?draft.Letter:state.Rack![draft.RackIndex];
            var bonus=BoardGame.Bonus(cell);
            string label=letter!='.'?letter.ToString():bonus.Word>1?$"{bonus.Word}W":bonus.Letter>1?$"{bonus.Letter}L":"";
            var p=start+new Vector2(cell%columns,cell/columns)*pitch+new Vector2(gap*.5f);
            ImGui.SetCursorScreenPos(p);
            bool clicked=ImGui.Button($"##crossword-cell-{cell}",new(size));
            if(clicked&&canAct&&!boardExchange)
            {
                if(draft is not null)placedLetters.Remove(draft);
                else if(letter=='.'&&selectedLetter>=0&&state.Rack is { } rack&&
                        selectedLetter<rack.Length&&!placedLetters.Any(t=>t.RackIndex==selectedLetter))
                {
                    char assigned=blankLetter.Length==1?char.ToUpperInvariant(blankLetter[0]):' ';
                    if(rack[selectedLetter]!='?'||assigned is >= 'A' and <= 'Z')
                    {placedLetters.Add(new(cell,selectedLetter,assigned));selectedLetter=-1;}
                }
            }
            if(letter!='.')
            {
                int? points=draft is null&&state.BlankCells is null?null:blank?0:BoardGame.LetterValue(letter);
                DrawCrosswordTile(draw,p,size,label,points,draft is not null,false);
            }
            else
            {
                uint fill=bonus.Word switch {3=>0xff513466,2=>0xff4d3c59,_=>bonus.Letter switch
                    {3=>0xff71441f,2=>0xff5b4629,_=>0xff40342a}};
                draw.AddRectFilled(p,p+new Vector2(size),fill,size*.09f);
                if(label.Length>0)PokerLabel(draw,label,p+new Vector2(size*.5f),size*.39f,0xfff4eff0);
            }
            if(ImGui.IsItemFocused()||(ImGui.IsItemHovered()&&canAct&&!boardExchange))
                draw.AddRect(p+new Vector2(1),p+new Vector2(size-1),CircuitCyan,size*.09f);
        }
        ImGui.PopStyleColor(3);
        ImGui.SetCursorScreenPos(new Vector2(edge.X,start.Y+side+12*unit));
        ImGui.Dummy(Vector2.Zero);
    }

    private void DrawCrosswordRack(string rack,bool canAct,float size,float unit,Action<BoardMove> act)
    {
        AccentText(boardExchange?"SELECT TILES TO EXCHANGE":"YOUR LETTER TILES");
        float gap=5*unit;
        float width=ImGui.GetContentRegionAvail().X;
        size=Math.Max(1,Math.Min(size,(width-gap*(rack.Length-1))/rack.Length));
        var edge=ImGui.GetCursorScreenPos();
        var start=edge+new Vector2(Math.Max(0,(width-rack.Length*size-(rack.Length-1)*gap)*.5f),0);
        ImGui.PushStyleColor(ImGuiCol.Button,0);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered,0);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive,0);
        for(int i=0;i<rack.Length;i++)
        {
            char letter=rack[i];
            bool used=placedLetters.Any(t=>t.RackIndex==i);
            bool selected=boardExchange?(exchangeMask&(1<<i))!=0:selectedLetter==i;
            var p=start+new Vector2(i*(size+gap),0);
            ImGui.SetCursorScreenPos(p);
            ImGui.BeginDisabled(!canAct||used);
            if(ImGui.Button($"##crossword-rack-{i}",new(size)))
            {
                if(boardExchange)exchangeMask^=1<<i;
                else selectedLetter=selected?-1:i;
            }
            ImGui.EndDisabled();
            DrawCrosswordTile(ImGui.GetWindowDrawList(),p,size,letter.ToString(),letter=='?'?0:BoardGame.LetterValue(letter),
                selected||ImGui.IsItemFocused(),used);
        }
        ImGui.PopStyleColor(3);
        ImGui.SetCursorScreenPos(edge+new Vector2(0,size+7*unit));
        ImGui.BeginDisabled(!canAct);
        if(selectedLetter>=0&&selectedLetter<rack.Length&&rack[selectedLetter]=='?')
        {
            ImGui.SetNextItemWidth(76*unit);
            ImGui.InputText("Blank letter (A–Z)",ref blankLetter,4);
        }
        if(ImGui.Button(boardExchange?"Cancel exchange":"Exchange mode"))
        {boardExchange=!boardExchange;exchangeMask=0;selectedLetter=-1;placedLetters.Clear();}
        ImGui.SameLine();
        if(boardExchange)
        {
            ImGui.BeginDisabled(exchangeMask==0);
            if(CyanButton("Exchange selected"))act(new("exchange",exchangeMask));
            ImGui.EndDisabled();
        }
        else
        {
            ImGui.BeginDisabled(placedLetters.Count==0);
            if(CyanButton("Play word"))act(new("place",Tiles:[..placedLetters]));
            ImGui.SameLine();
            if(ImGui.Button("Clear tiles"))ResetBoardDraft();
            ImGui.EndDisabled();
        }
        ImGui.SameLine();
        if(ImGui.Button("Pass"))act(new("pass"));
        ImGui.EndDisabled();
    }

    private static void DrawCrosswordTile(ImDrawListPtr draw,Vector2 p,float size,string letter,int? points,bool highlighted,bool used)
    {
        float rounding=size*.085f;
        var end=p+new Vector2(size);
        uint ink=used?0xffb3bac0:0xff271a10;
        draw.AddRectFilled(p,end,used?0xff49403a:highlighted?0xffc7f4fa:0xffd2e5f5,rounding);
        draw.AddRect(p+new Vector2(1),end-new Vector2(1),highlighted?CircuitCyan:0xff80715b,rounding,ImDrawFlags.None,highlighted?2:1);
        PokerLabel(draw,letter,p+new Vector2(size*.45f,size*.47f),size*.65f,ink);
        if(points is int value)PokerLabel(draw,value.ToString(),p+new Vector2(size*.81f,size*.79f),size*.29f,ink);
    }
}
