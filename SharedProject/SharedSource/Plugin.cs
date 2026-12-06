using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using PokerMod.Poker;

namespace PokerMod;

public partial class Plugin : IBarotraumaPlugin
{
    public static readonly IDebugConsole DebugConsole = PluginServiceProvider.GetService<IDebugConsole>();
    public static readonly IItemComponentRegistrar ItemComponentRegistrar = PluginServiceProvider.GetService<IItemComponentRegistrar>();
    public static readonly IGameNetwork GameNetwork = PluginServiceProvider.GetService<IGameNetwork>();

    public void Init()
    {
        DebugConsole.NewMessage("Plugin loaded", Color.Lime);
        ItemComponentRegistrar.RegisterItemComponent<PokerTable>();
        GameNetwork.RegisterNetworkHeaders<PokerNetHeader>();

        InitProjectSpecific();
    }

    public partial void InitProjectSpecific();

    public void Dispose() 
    { 
        DebugConsole.NewMessage("Plugin unloaded", Color.Red); 
    }

    public void OnContentLoaded()
    {
        
    }
}