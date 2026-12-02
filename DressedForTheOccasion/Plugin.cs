using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using DressedForTheOccasion.Windows;

namespace DressedForTheOccasion;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;

    private const string Command = "/occasion";

    public Configuration Configuration { get; }
    public GlamourerBridge Glamourer { get; }
    public ChangeDirector Director { get; }
    public RuleEngine Engine { get; }

    private readonly WindowSystem windows = new("DressedForTheOccasion");
    private readonly MainWindow mainWindow;
    private readonly QuickBar quickBar;
    public AreaEditor AreaEditor { get; }

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Configuration.Migrate();
        Glamourer = new GlamourerBridge();
        Director = new ChangeDirector(this);
        Engine = new RuleEngine(this);

        mainWindow = new MainWindow(this);
        windows.AddWindow(mainWindow);
        quickBar = new QuickBar(this);
        windows.AddWindow(quickBar);
        AreaEditor = new AreaEditor(this);
        windows.AddWindow(AreaEditor);

        CommandManager.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open Dressed for the Occasion. \"/occasion on\" or \"/occasion off\" turns the rules on or off; \"/occasion recheck\" puts on whatever the rules want right now; \"/occasion bar\" shows or hides the quick bar.",
        });

        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMain;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleMain;
        ClientState.Logout += OnLogout;
        Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        ClientState.Logout -= OnLogout;
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMain;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleMain;
        CommandManager.RemoveHandler(Command);
        windows.RemoveAllWindows();
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "on":
                Configuration.Enabled = true;
                Configuration.Save();
                Engine.Reset();
                break;
            case "off":
                Configuration.Enabled = false;
                Configuration.Save();
                Director.Interrupt();
                break;
            case "recheck":
                Engine.Reset();
                break;
            case "bar":
                Configuration.ShowQuickBar = !Configuration.ShowQuickBar;
                Configuration.Save();
                break;
            default:
                ToggleMain();
                break;
        }
    }

    public void ToggleMain() => mainWindow.Toggle();

    private void OnLogout(int type, int code)
    {
        Director.Reset();
        Engine.Reset();
    }

    private void OnUpdate(IFramework framework)
    {
        try
        {
            quickBar.IsOpen = Configuration.ShowQuickBar && ClientState.IsLoggedIn;
            Engine.Tick();
            Director.Tick();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Update failed");
        }
    }
}
