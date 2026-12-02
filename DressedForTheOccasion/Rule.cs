using System;
using System.Collections.Generic;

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
/// "Wear this design when ...". Every condition kind that has something picked must match (AND);
/// inside one kind, any picked value is enough (OR). A rule with nothing picked always matches.
/// Rules are checked top to bottom and the first match wins.
/// </summary>
[Serializable]
public class Rule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public bool Enabled { get; set; } = true;

    /// <summary>Glamourer design to wear. Empty = not chosen yet (rule is skipped).</summary>
    public Guid DesignId { get; set; } = Guid.Empty;

    /// <summary>Last known name of the design, shown if Glamourer is missing or the design was deleted.</summary>
    public string DesignName { get; set; } = string.Empty;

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

    /// <summary>Skip the twirl/examine sequence for this rule and just swap.</summary>
    public bool QuietChange { get; set; }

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

    public bool Matches(GameSnapshot s, Configuration config)
    {
        if (Areas.Count > 0 && !Areas.Exists(id => s.InArea(id, config))) return false;
        if (SubAreas.Count > 0 && !SubAreas.Contains(s.AreaPlace) && !SubAreas.Contains(s.SubAreaPlace)) return false;
        if (Activities.Count > 0 && !Activities.Exists(s.Activities.Contains)) return false;
        if (Places.Count > 0 && !Places.Contains(s.Territory)) return false;
        if (Uses(ConditionKind.Home))
        {
            var home = s.House != null && (
                AnyHouse ||
                (AnyOwnHome && s.HouseIsMine) ||
                (AnyFcHouse && s.HouseIsMyFc) ||
                Homes.Exists(h => GameInfo.SameHome(h, s.House.Value)));
            if (!home) return false;
        }
        if (Weathers.Count > 0 && !Weathers.Contains(s.Weather)) return false;
        if (Times.Count > 0 && !Times.Contains(s.Time)) return false;
        if (Jobs.Count > 0 && !Jobs.Contains(s.Job)) return false;
        return true;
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
