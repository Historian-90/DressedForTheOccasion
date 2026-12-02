using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace DressedForTheOccasion;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>When false, no rule is checked and nothing changes.</summary>
    public bool Enabled { get; set; } = true;

    public List<Rule> Rules { get; set; } = [];

    public OtherwiseMode Otherwise { get; set; } = OtherwiseMode.LeaveAsIs;
    public Guid OtherwiseDesign { get; set; } = Guid.Empty;
    public string OtherwiseDesignName { get; set; } = string.Empty;

    public List<SavedHome> SavedHomes { get; set; } = [];

    // ---- The change itself ----

    /// <summary>Show the outfit change with emotes. Off = designs just swap.</summary>
    public bool PlayChange { get; set; } = true;

    /// <summary>Use /twirl when the character knows it.</summary>
    public bool UseTwirl { get; set; } = true;

    /// <summary>Seconds into /twirl when the new design goes on (half a turn, facing away).</summary>
    public float SwapAtSeconds { get; set; } = 4.0f;

    /// <summary>Length of /twirl; /examineself starts after this even if the game doesn't report the end.</summary>
    public float TwirlSeconds { get; set; } = 8.0f;

    /// <summary>Finish with /examineself.</summary>
    public bool PlayExamineSelf { get; set; } = true;

    /// <summary>Text after the character's name when /twirl isn't known: "/em &lt;this&gt;".</summary>
    public string ChangeLine { get; set; } = "changes into something new.";

    /// <summary>Post the /em line when /twirl isn't available. Off = swap quietly, then /examineself.</summary>
    public bool PostChangeLine { get; set; } = true;

    /// <summary>Within this many seconds of the last shown change, the next one swaps quietly.</summary>
    public float CooldownSeconds { get; set; } = 20f;

    /// <summary>A new choice must hold this long before it's acted on (stops flicker at weather or zone edges).</summary>
    public float SettleSeconds { get; set; } = 1.5f;

    /// <summary>Also swap quietly right after arriving in a zone (the loading screen already hid it).</summary>
    public bool QuietAfterZoning { get; set; } = true;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
