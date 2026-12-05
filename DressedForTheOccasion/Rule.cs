using System;
using System.Collections.Generic;
using System.Linq;

namespace DressedForTheOccasion;

/// <summary>Things your character can be doing. A rule with several of these matches any one of them.</summary>
public enum Activity
{
    Swimming,
    Diving,
    Mounted,
    Flying,
    InCombat,
    WeaponDrawn,
    Crafting,
    Gathering,
    Fishing,
    InDuty,
    Performing,
    // Added in 0.1.2 (kept at the end: saved rules store these as numbers).
    Wading,
    Floating,
    RidingUnderwater,
    Dead,
}

/// <summary>Eorzea time of day. Morning 6-12, Afternoon 12-18, Evening 18-22, Night 22-6.</summary>
public enum TimeOfDay
{
    Morning,
    Afternoon,
    Evening,
    Night,
}

/// <summary>The kinds of condition a rule can have. Each kind is one "chip" in the rule's sentence.</summary>
public enum ConditionKind
{
    Activity,
    Place,
    Home,
    Weather,
    Time,
    Job,
    Area,      // drawn on the map
    SubArea,   // the game's own named areas inside a zone
}

/// <summary>
/// A set of conditions ("chips"). Inside one kind any picked value is enough (OR).
/// <see cref="MatchesAll"/>: every used kind must fit (the "when" row; nothing used = always).
/// <see cref="MatchesAny"/>: any one used kind fitting is enough (the "except when" row).
/// </summary>
[Serializable]
public class ConditionSet
{
    // Lists start empty on purpose: Newtonsoft appends saved items to pre-filled lists.
    public List<Activity> Activities { get; set; } = [];
    public List<uint> Places { get; set; } = [];          // TerritoryType rows
    public List<ulong> Homes { get; set; } = [];          // registered HouseId values
    public bool AnyOwnHome { get; set; }
    public bool AnyFcHouse { get; set; }
    public bool AnyHouse { get; set; }
    public List<uint> Weathers { get; set; } = [];        // Weather rows
    public List<TimeOfDay> Times { get; set; } = [];
    public List<uint> Jobs { get; set; } = [];            // ClassJob rows
    public List<Guid> Areas { get; set; } = [];           // DrawnArea ids
    public List<uint> SubAreas { get; set; } = [];        // PlaceName rows

    public bool Uses(ConditionKind kind) => kind switch
    {
        ConditionKind.Activity => Activities.Count > 0,
        ConditionKind.Place => Places.Count > 0,
        ConditionKind.Home => Homes.Count > 0 || AnyOwnHome || AnyFcHouse || AnyHouse,
        ConditionKind.Weather => Weathers.Count > 0,
        ConditionKind.Time => Times.Count > 0,
        ConditionKind.Job => Jobs.Count > 0,
        ConditionKind.Area => Areas.Count > 0,
        ConditionKind.SubArea => SubAreas.Count > 0,
        _ => false,
    };

    public bool UsesAny() => Enum.GetValues<ConditionKind>().Any(Uses);

    public void Clear(ConditionKind kind)
    {
        switch (kind)
        {
            case ConditionKind.Activity: Activities.Clear(); break;
            case ConditionKind.Place: Places.Clear(); break;
            case ConditionKind.Home: Homes.Clear(); AnyOwnHome = false; AnyFcHouse = false; AnyHouse = false; break;
            case ConditionKind.Weather: Weathers.Clear(); break;
            case ConditionKind.Time: Times.Clear(); break;
            case ConditionKind.Job: Jobs.Clear(); break;
            case ConditionKind.Area: Areas.Clear(); break;
            case ConditionKind.SubArea: SubAreas.Clear(); break;
        }
    }

    /// <summary>Does this one kind fit right now? (Only meaningful when the kind is used.)</summary>
    public bool KindFits(ConditionKind kind, GameSnapshot s, Configuration config) => kind switch
    {
        ConditionKind.Activity => Activities.Exists(s.Activities.Contains),
        ConditionKind.Place => Places.Contains(s.Territory),
        ConditionKind.Home => s.House != null && (
            AnyHouse ||
            (AnyOwnHome && s.HouseIsMine) ||
            (AnyFcHouse && s.HouseIsMyFc) ||
            Homes.Exists(h => GameInfo.SameHome(h, s.House.Value))),
        ConditionKind.Weather => Weathers.Contains(s.Weather),
        ConditionKind.Time => Times.Contains(s.Time),
        ConditionKind.Job => Jobs.Contains(s.Job),
        ConditionKind.Area => Areas.Exists(id => s.InArea(id, config)),
        ConditionKind.SubArea => SubAreas.Contains(s.AreaPlace) || SubAreas.Contains(s.SubAreaPlace),
        _ => false,
    };

    // Cheap kinds first so most checks end before the area test.
    private static readonly ConditionKind[] CheckOrder =
    [
        ConditionKind.Activity, ConditionKind.Place, ConditionKind.Job, ConditionKind.Time,
        ConditionKind.Weather, ConditionKind.Home, ConditionKind.SubArea, ConditionKind.Area,
    ];

    public bool MatchesAll(GameSnapshot s, Configuration config)
    {
        foreach (var kind in CheckOrder)
            if (Uses(kind) && !KindFits(kind, s, config)) return false;
        return true;
    }

    public bool MatchesAny(GameSnapshot s, Configuration config)
    {
        foreach (var kind in CheckOrder)
            if (Uses(kind) && KindFits(kind, s, config)) return true;
        return false;
    }
}

/// <summary>
/// "Wear this design when [conditions], or when [other conditions], except when [exceptions]". The "when" chips must all fit (or all of one "or when" group);
/// if any "except when" chip fits, the rule is skipped. Rules are checked top to bottom; first match wins.
/// </summary>
[Serializable]
public class Rule : ConditionSet
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public bool Enabled { get; set; } = true;

    /// <summary>Glamourer design to wear. Empty = not chosen yet (rule is skipped).</summary>
    public Guid DesignId { get; set; } = Guid.Empty;

    /// <summary>Last known name of the design, shown if Glamourer is missing or the design was deleted.</summary>
    public string DesignName { get; set; } = string.Empty;

    /// <summary>Skip the twirl/examine sequence for this rule and just swap.</summary>
    public bool QuietChange { get; set; }

    /// <summary>"Except when": if any of these fits, the rule doesn't apply.</summary>
    public ConditionSet Except { get; set; } = new();

    /// <summary>
    /// "Or when" groups (0.1.10): extra sets of conditions. The rule fits if its own "when" row fits
    /// OR any one of these groups fits (each group: all its kinds must fit, like the "when" row).
    /// </summary>
    public List<ConditionSet> OrWhen { get; set; } = [];

    public bool Matches(GameSnapshot s, Configuration config)
    {
        if (Except.MatchesAny(s, config)) return false;
        var anyUsed = false;
        if (UsesAny())
        {
            anyUsed = true;
            if (MatchesAll(s, config)) return true;
        }
        foreach (var group in OrWhen)
        {
            if (!group.UsesAny()) continue;   // an empty group isn't "always"
            anyUsed = true;
            if (group.MatchesAll(s, config)) return true;
        }
        return !anyUsed;                     // no conditions anywhere = always
    }

    /// <summary>Every condition set of this rule ("when", "or when" groups, "except when").</summary>
    public IEnumerable<ConditionSet> AllSets()
    {
        yield return this;
        foreach (var g in OrWhen) yield return g;
        yield return Except;
    }
}

/// <summary>A house the player registered so rules can name it.</summary>
[Serializable]
public class SavedHome
{
    public ulong HouseId { get; set; }
    public string Label { get; set; } = string.Empty;
}

/// <summary>What to do when no rule matches.</summary>
public enum OtherwiseMode
{
    /// <summary>Leave whatever the character is wearing.</summary>
    LeaveAsIs,
    /// <summary>Hand the character back to Glamourer (its automation, or the game's own gear).</summary>
    RevertToGlamourer,
    /// <summary>Wear a chosen design.</summary>
    WearDesign,
}
