using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace DressedForTheOccasion;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 4;

    /// <summary>When false, no rule is checked and nothing changes.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Don't check rules inside duties (dungeons, trials, raids...). Outfits stay as they were.</summary>
    public bool PauseInDuties { get; set; } = true;

    /// <summary>
    /// Once combat starts, keep whatever you're wearing until it ends (no changes either way).
    /// The rules check again when combat is over.
    /// </summary>
    public bool HoldInCombat { get; set; } = true;

    public List<Rule> Rules { get; set; } = [];

    public OtherwiseMode Otherwise { get; set; } = OtherwiseMode.LeaveAsIs;
    public Guid OtherwiseDesign { get; set; } = Guid.Empty;
    public string OtherwiseDesignName { get; set; } = string.Empty;

    public List<SavedHome> SavedHomes { get; set; } = [];

    /// <summary>Shapes drawn on zone maps (Areas page).</summary>
    public List<DrawnArea> Areas { get; set; } = [];

    /// <summary>How often the rules look at the game. Checks are cheap and never write to the log.</summary>
    public float CheckSeconds { get; set; } = 1.0f;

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

    /// <summary>Without /twirl, point to yourself with /me and swap during it.</summary>
    public bool UseMe { get; set; } = true;

    /// <summary>Seconds into /me when the new design goes on.</summary>
    public float MeSwapAtSeconds { get; set; } = 1.0f;

    /// <summary>Length of /me; /examineself starts after this if the game doesn't report the end first.</summary>
    public float MeSeconds { get; set; } = 3.0f;

    /// <summary>Also post "/em &lt;ChangeLine&gt;" when a change starts (with either emote).</summary>
    public bool PostChangeLine { get; set; } = false;

    /// <summary>Text after the character's name: "/em &lt;this&gt;".</summary>
    public string ChangeLine { get; set; } = "changes into something new.";

    /// <summary>Within this many seconds after a shown change ends, the next one swaps quietly. 0 = off.</summary>
    public float CooldownSeconds { get; set; } = 0f;

    /// <summary>If you're moving when an outfit should change, wait until you stand still to play the scene.</summary>
    public bool WaitForStill { get; set; } = true;

    /// <summary>Give up waiting after this long and swap quietly.</summary>
    public float MaxWaitSeconds { get; set; } = 15f;

    // ---- Quick bar ----

    public bool ShowQuickBar { get; set; } = true;
    public bool QuickBarLocked { get; set; }

    /// <summary>The quick bar offers only <see cref="QuickBarDesigns"/> instead of every design.</summary>
    public bool QuickBarOnlyChosen { get; set; }

    /// <summary>Designs picked for the quick bar (starts empty; see the Newtonsoft list note in Rule).</summary>
    public List<Guid> QuickBarDesigns { get; set; } = [];

    /// <summary>
    /// Design picked on the quick bar. Worn whenever no rule fits (instead of "When no rule fits")
    /// until it's cleared with the bar's refresh button.
    /// </summary>
    public Guid ManualDesign { get; set; } = Guid.Empty;
    public string ManualDesignName { get; set; } = string.Empty;

    /// <summary>A new choice must hold this long before it's acted on (stops flicker at weather or zone edges).</summary>
    public float SettleSeconds { get; set; } = 1.5f;

    /// <summary>Also swap quietly right after arriving in a zone (the loading screen already hid it).</summary>
    public bool QuietAfterZoning { get; set; } = true;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);

    public void Migrate()
    {
        if (Version < 2)
        {
            // 0.1.0 posted the /em line by default; it's an optional extra now that /me is the fallback.
            PostChangeLine = false;
            Version = 2;
            Save();
        }
        if (Version < 3)
        {
            // 0.1.2 split "Flying" into Flying (air) and Riding underwater; keep old rules matching both.
            foreach (var r in Rules)
                if (r.Activities.Contains(Activity.Flying) && !r.Activities.Contains(Activity.RidingUnderwater))
                    r.Activities.Add(Activity.RidingUnderwater);
            Version = 3;
            Save();
        }
        if (Version < 4)
        {
            // 0.1.3: the 20 s cooldown made changing back (leaving the water) quiet. Off by default now.
            if (Math.Abs(CooldownSeconds - 20f) < 0.01f) CooldownSeconds = 0f;
            Version = 4;
            Save();
        }
    }
}
