using System;

namespace DressedForTheOccasion;

/// <summary>
/// Every half second: which rule wins right now? When the answer changes and holds for a moment,
/// hand the new outfit to the <see cref="ChangeDirector"/>.
/// </summary>
public sealed class RuleEngine
{
    private readonly Plugin plugin;
    private DateTime nextCheck = DateTime.MinValue;

    /// <summary>What we last put on (null = nothing yet this session/zone-in).</summary>
    private Outfit? current;
    private Outfit? candidate;
    private DateTime candidateSince;
    private DateTime arrivedAt = DateTime.MinValue;
    private bool wasBusy;

    public GameSnapshot? Last { get; private set; }
    public Rule? Winning { get; private set; }
    public Outfit Wanted { get; private set; } = Outfit.Nothing;
    public Outfit? Current => current;
    public bool PausedForDuty { get; private set; }
    public bool HeldForCombat { get; private set; }

    private Configuration Config => plugin.Configuration;

    public RuleEngine(Plugin plugin) => this.plugin = plugin;

    /// <summary>Forget what we put on, so the next check applies the winner again (quietly).</summary>
    public void Reset()
    {
        current = null;
        candidate = null;
        nextCheck = DateTime.MinValue;
    }

    public void Tick()
    {
        var now = DateTime.UtcNow;
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null)
        {
            Reset();
            return;
        }

        if (GameInfo.Busy())
        {
            if (GameInfo.InLoadingScreen()) plugin.Director.Interrupt();
            wasBusy = true;
            return;
        }
        if (wasBusy)
        {
            wasBusy = false;
            arrivedAt = now;
        }

        if (now < nextCheck) return;
        nextCheck = now.AddSeconds(Math.Clamp(Config.CheckSeconds, 0.5f, 5f));

        var snap = GameInfo.Read();
        Last = snap;
        if (snap == null) return;

        (Winning, Wanted) = Decide(snap);
        if (!Config.Enabled) return;
        PausedForDuty = Config.PauseInDuties && snap.Activities.Contains(Activity.InDuty);
        HeldForCombat = Config.HoldInCombat && snap.Activities.Contains(Activity.InCombat);
        if (PausedForDuty || HeldForCombat)
        {
            // Leave whatever they're wearing alone; nothing queued from before the duty either.
            candidate = null;
            return;
        }
        if (Wanted.Kind == OutfitKind.LeaveAsIs)
        {
            // Nothing to wear: remember that, so coming back into a rule changes again.
            current = Wanted;
            candidate = null;
            return;
        }

        if (!Same(candidate, Wanted))
        {
            candidate = Wanted;
            candidateSince = now;
        }
        if (Same(current, Wanted)) return;
        if ((now - candidateSince).TotalSeconds < Config.SettleSeconds) return;

        var first = current == null;
        var justArrived = (now - arrivedAt).TotalSeconds < 5;
        var quiet = first || (Winning?.QuietChange ?? false) || (Config.QuietAfterZoning && justArrived);
        var why = Winning != null ? "rule matched" : "no rule matched";
        if (first) why = "first check";
        else if (justArrived && Config.QuietAfterZoning) why = "just arrived";

        current = Wanted;
        plugin.Director.Request(Wanted, quiet, why);
    }

    /// <summary>
    /// Something outside the rules (the quick bar, "Try it") just put an outfit on. Treat whatever the rules
    /// want right now as already worn, so they only step in again at their next change.
    /// </summary>
    public void AcceptCurrent()
    {
        var snap = GameInfo.Read();
        if (snap == null) return;
        (Winning, Wanted) = Decide(snap);
        current = Wanted;
        candidate = Wanted;
        candidateSince = DateTime.UtcNow;
    }

    private static bool Same(Outfit? a, Outfit b) => a is { } x && x.Kind == b.Kind && x.Design == b.Design;

    public (Rule? Rule, Outfit Outfit) Decide(GameSnapshot snap)
    {
        foreach (var rule in Config.Rules)
        {
            if (!rule.Enabled || rule.DesignId == Guid.Empty) continue;
            if (rule.Matches(snap, Config)) return (rule, Outfit.Wear(rule.DesignId, rule.DesignName));
        }
        if (Config.ManualDesign != Guid.Empty)
            return (null, Outfit.Wear(Config.ManualDesign, Config.ManualDesignName));
        return (null, Config.Otherwise switch
        {
            OtherwiseMode.RevertToGlamourer => Outfit.Revert,
            OtherwiseMode.WearDesign when Config.OtherwiseDesign != Guid.Empty => Outfit.Wear(Config.OtherwiseDesign, Config.OtherwiseDesignName),
            _ => Outfit.Nothing,
        });
    }
}
