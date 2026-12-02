using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Ipc;

namespace DressedForTheOccasion;

/// <summary>
/// Talks to Glamourer through its public IPC (labels from Glamourer.Api). Only reads the design list and
/// applies/reverts the local player; never edits designs.
/// </summary>
public sealed class GlamourerBridge
{
    // Glamourer.Api: ApplyFlag Once|Equipment|Customization (DesignDefault) and Equipment|Customization (RevertDefault).
    private const ulong DesignDefault = 0x01 | 0x02 | 0x04;
    private const ulong RevertDefault = 0x02 | 0x04;
    private const int LocalPlayerIndex = 0;

    private readonly ICallGateSubscriber<(int, int)> apiVersion;
    private readonly ICallGateSubscriber<Dictionary<Guid, (string, string, uint, bool)>> designListExtended;
    private readonly ICallGateSubscriber<Dictionary<Guid, string>> designList;
    private readonly ICallGateSubscriber<Guid, int, uint, ulong, int> applyDesign;
    private readonly ICallGateSubscriber<int, uint, ulong, int> revertToAutomation;

    private List<DesignInfo> designs = [];
    private DateTime lastRefresh = DateTime.MinValue;

    public bool Available { get; private set; }
    public string? LastError { get; private set; }

    /// <param name="InGlamourerQuickBar">Marked "show in quick design bar" in Glamourer itself.</param>
    public record DesignInfo(Guid Id, string Name, string Path, bool InGlamourerQuickBar = false);

    public GlamourerBridge()
    {
        var pi = Plugin.PluginInterface;
        apiVersion = pi.GetIpcSubscriber<(int, int)>("Glamourer.ApiVersion.V2");
        designListExtended = pi.GetIpcSubscriber<Dictionary<Guid, (string, string, uint, bool)>>("Glamourer.GetDesignListExtended");
        designList = pi.GetIpcSubscriber<Dictionary<Guid, string>>("Glamourer.GetDesignList.V2");
        applyDesign = pi.GetIpcSubscriber<Guid, int, uint, ulong, int>("Glamourer.ApplyDesign");
        revertToAutomation = pi.GetIpcSubscriber<int, uint, ulong, int>("Glamourer.RevertToAutomation.V2");
        Check();
    }

    public bool Check()
    {
        try
        {
            var (major, _) = apiVersion.InvokeFunc();
            Available = major >= 1;
        }
        catch
        {
            Available = false;
        }
        return Available;
    }

    /// <summary>Designs sorted by their folder path. Cached for a few seconds.</summary>
    public IReadOnlyList<DesignInfo> Designs(bool force = false)
    {
        if (!force && DateTime.UtcNow - lastRefresh < TimeSpan.FromSeconds(5)) return designs;
        lastRefresh = DateTime.UtcNow;
        if (!Check()) return designs = [];
        try
        {
            designs = designListExtended.InvokeFunc()
                .Select(kv => new DesignInfo(kv.Key, kv.Value.Item1, kv.Value.Item2, kv.Value.Item4))
                .OrderBy(d => d.Path, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch
        {
            try
            {
                designs = designList.InvokeFunc()
                    .Select(kv => new DesignInfo(kv.Key, kv.Value, kv.Value))
                    .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                designs = [];
            }
        }
        return designs;
    }

    public DesignInfo? Find(Guid id) => id == Guid.Empty ? null : Designs().FirstOrDefault(d => d.Id == id);

    public bool Apply(Guid design)
    {
        try
        {
            var ec = applyDesign.InvokeFunc(design, LocalPlayerIndex, 0, DesignDefault);
            LastError = ec is 0 or 1 ? null : $"Glamourer said {Describe(ec)}";
            return ec is 0 or 1;
        }
        catch (Exception ex)
        {
            LastError = "Glamourer isn't responding: " + ex.Message;
            Available = false;
            return false;
        }
    }

    public bool Revert()
    {
        try
        {
            var ec = revertToAutomation.InvokeFunc(LocalPlayerIndex, 0, RevertDefault);
            LastError = ec is 0 or 1 ? null : $"Glamourer said {Describe(ec)}";
            return ec is 0 or 1;
        }
        catch (Exception ex)
        {
            LastError = "Glamourer isn't responding: " + ex.Message;
            Available = false;
            return false;
        }
    }

    private static string Describe(int ec) => ec switch
    {
        2 => "the character wasn't found",
        3 => "the character isn't human",
        4 => "the design doesn't exist any more",
        6 => "the character is locked by another plugin",
        7 => "the state is invalid",
        _ => $"error {ec}",
    };
}
