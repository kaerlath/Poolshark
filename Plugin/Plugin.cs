using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Poolshark;

public sealed class Plugin : IDalamudPlugin
{
    private readonly IDalamudPluginInterface pi;
    private readonly ICommandManager commands;
    private readonly TableWindow window;
    private readonly List<string> registered = new();

    public Plugin(IDalamudPluginInterface pi, ICommandManager commands,IPlayerState player,ITextureProvider textures)
    {
        this.pi = pi; this.commands = commands;
        var settings=pi.GetPluginConfig() as PoolsharkConfig??new();
        if(!Enum.IsDefined(settings.Cue)) settings.Cue=default;
        if(!Enum.IsDefined(settings.PracticeTable)) settings.PracticeTable=default;
        var fonts=new PoolFonts(pi.UiBuilder,pi.AssemblyLocation.DirectoryName??AppContext.BaseDirectory);
        window=new TableWindow(settings,()=>pi.SavePluginConfig(settings),()=>player.IsLoaded ? $"{player.CharacterName} @ {player.HomeWorld.ValueNullable?.Name.ToString() ?? "Unknown"}" : "",fonts,textures,pi.AssemblyLocation.DirectoryName??AppContext.BaseDirectory);
        try
        {
            foreach(var name in new[] { "/pool", "/poolshark" })
            {
                if(!commands.AddHandler(name,new CommandInfo((_,args)=>
                {
                    if(string.Equals(args.Trim(),"help",StringComparison.OrdinalIgnoreCase)) window.OpenHelp();
                    else if(string.Equals(args.Trim(),"end",StringComparison.OrdinalIgnoreCase)) window.RequestEndTable();
                    else window.Toggle();
                }) { HelpMessage="Toggle Poolshark, add help for controls or end to close a table you own." }))
                    throw new InvalidOperationException($"Poolshark could not register {name}.");
                registered.Add(name);
            }
            pi.UiBuilder.Draw += window.Draw;
            pi.UiBuilder.OpenMainUi += window.Open;
        }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        pi.UiBuilder.Draw -= window.Draw;
        pi.UiBuilder.OpenMainUi -= window.Open;
        foreach(var name in registered) commands.RemoveHandler(name);
        registered.Clear();
        window.Dispose();
    }
}





