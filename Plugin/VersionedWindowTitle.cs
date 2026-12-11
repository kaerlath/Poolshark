namespace Poolshark;

internal sealed partial class TableWindow
{
    private static readonly string VersionedWindowTitle=MakeVersionedWindowTitle();

    private static string MakeVersionedWindowTitle()
    {
        var version=typeof(TableWindow).Assembly.GetName().Version;
        if(version is null)return "Poolshark###Poolshark";
        var label=version.Revision>0?version.ToString(4):version.Build>=0?version.ToString(3):version.ToString(2);
        // Keep the existing ImGui identity so updates preserve size and position.
        return $"Poolshark  v{label}###Poolshark";
    }
}
