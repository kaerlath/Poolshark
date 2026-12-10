using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private static bool PickArcadeOpponent(string id,ref int mode,bool solo,float unit)
    {
        string Label(int value)=>value switch
        {
            0=>solo?"Solo":"Two players (local)",
            1 when solo=>"Two players (local)",
            _=>$"Computer · {(ComputerSkill)(value-(solo?2:1))}"
        };
        ImGui.SetNextItemWidth(199*unit);
        if(!ImGui.BeginCombo($"Opponent##{id}",Label(mode))) return false;
        int previous=mode;
        for(int i=0;i<(solo?5:4);i++)
            if(ImGui.Selectable(Label(i),i==mode)) mode=i;
        ImGui.EndCombo();
        return mode!=previous;
    }
}
