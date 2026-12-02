using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using Lumina.Excel.Sheets;
using IntendedUse = FFXIVClientStructs.FFXIV.Client.Enums.TerritoryIntendedUse;

namespace DressedForTheOccasion;

/// <summary>Everything a rule can look at, read once per check.</summary>
public sealed class GameSnapshot
{
    public HashSet<Activity> Activities { get; } = [];
    public uint Territory { get; init; }
    public HouseId? House { get; init; }
    public bool HouseIsMine { get; init; }
    public bool HouseIsMyFc { get; init; }
    public uint Weather { get; init; }
    public TimeOfDay Time { get; init; }
    public int EorzeaHour { get; init; }
    public uint Job { get; init; }
    public bool Moving { get; init; }

    public uint MapId { get; init; }
    public System.Numerics.Vector2 Position { get; init; }   // world X, Z
    public uint AreaPlace { get; init; }                     // e.g. Bloodshore
    public uint SubAreaPlace { get; init; }                  // e.g. Costa del Sol

    // Last answer per area. Reused until you move more than a step or the area is edited,
    // so standing still costs nothing.
    private static readonly Dictionary<Guid, (System.Numerics.Vector2 Pos, uint Territory, int Version, bool Hit)> AreaCache = [];

    /// <summary>Inside a drawn area? Only areas in this zone are ever tested.</summary>
    public bool InArea(Guid id, Configuration config)
    {
        var area = config.Areas.Find(a => a.Id == id);
        if (area == null || area.Territory != Territory) return false;
        if (AreaCache.TryGetValue(id, out var c) && c.Territory == Territory && c.Version == area.Version &&
            System.Numerics.Vector2.DistanceSquared(c.Pos, Position) < 0.25f)
            return c.Hit;
        var hit = area.Contains(Position);
        AreaCache[id] = (Position, Territory, area.Version, hit);
        return hit;
    }
}

/// <summary>Read-only game questions and the lists the pickers show. All polling, no hooks.</summary>
public static unsafe class GameInfo
{
    // ---- Snapshot ----------------------------------------------------------------------------

    public static GameSnapshot? Read()
    {
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null) return null;
        var c = Plugin.Condition;
        var house = CurrentHouse();
        var hour = EorzeaHour();
        var chara = (Character*)me.Address;

        var s = new GameSnapshot
        {
            Territory = Plugin.ClientState.TerritoryType,
            House = house,
            HouseIsMine = house is { } h && IsOwnedByMe(h),
            HouseIsMyFc = house is { } fc && IsMyFcHouse(fc),
            Weather = CurrentWeather(),
            EorzeaHour = hour,
            Time = hour switch { >= 6 and < 12 => TimeOfDay.Morning, >= 12 and < 18 => TimeOfDay.Afternoon, >= 18 and < 22 => TimeOfDay.Evening, _ => TimeOfDay.Night },
            Job = me.ClassJob.RowId,
            Moving = IsMoving(),
            MapId = Plugin.ClientState.MapId,
            Position = new System.Numerics.Vector2(me.Position.X, me.Position.Z),
            AreaPlace = PlaceIds().Area,
            SubAreaPlace = PlaceIds().Sub,
        };

        var mounted = c[ConditionFlag.Mounted];
        var swimming = c[ConditionFlag.Swimming];
        var diving = c[ConditionFlag.Diving];
        if (swimming && !mounted) s.Activities.Add(Activity.Swimming);
        if (swimming && !mounted && !s.Moving) s.Activities.Add(Activity.Floating);
        if (diving && !mounted) s.Activities.Add(Activity.Diving);
        if (!swimming && !diving && !mounted && InShallowWater(chara)) s.Activities.Add(Activity.Wading);
        if (mounted && !c[ConditionFlag.InFlight] && !diving) s.Activities.Add(Activity.Mounted);
        if (mounted && c[ConditionFlag.InFlight] && !diving) s.Activities.Add(Activity.Flying);
        if (mounted && diving) s.Activities.Add(Activity.RidingUnderwater);
        if (me.IsDead) s.Activities.Add(Activity.Dead);
        if (c[ConditionFlag.InCombat]) s.Activities.Add(Activity.InCombat);
        if (chara->IsWeaponDrawn) s.Activities.Add(Activity.WeaponDrawn);
        if (c[ConditionFlag.Crafting] || c[ConditionFlag.ExecutingCraftingAction]) s.Activities.Add(Activity.Crafting);
        if (c[ConditionFlag.Gathering] || c[ConditionFlag.ExecutingGatheringAction]) s.Activities.Add(Activity.Gathering);
        if (c[ConditionFlag.Fishing]) s.Activities.Add(Activity.Fishing);
        if (InDuty()) s.Activities.Add(Activity.InDuty);
        if (c[ConditionFlag.Performing]) s.Activities.Add(Activity.Performing);
        return s;
    }

    /// <summary>
    /// Byte on the character that is 1 while standing in water (not yet swimming). ClientStructs doesn't
    /// name it; this is the same offset ECommons' CharacterFunctions.IsInWater uses (inside MoveController).
    /// Anything other than 0/1 means a game patch moved it, so we stop trusting it.
    /// </summary>
    private const int InWaterOffset = 0x5AC;
    public static bool WadingBroken { get; private set; }

    private static bool InShallowWater(Character* chara)
    {
        if (WadingBroken) return false;
        var value = *((byte*)chara + InWaterOffset);
        if (value > 1)
        {
            WadingBroken = true;
            Plugin.Log.Warning($"In-water flag read {value}; wading detection turned off until the plugin is updated.");
            return false;
        }
        return value == 1;
    }

    /// <summary>Times the rules shouldn't be checked: loading screens, cutscenes, GPose, logging out.</summary>
    public static bool Busy()
    {
        var c = Plugin.Condition;
        return c[ConditionFlag.BetweenAreas] || c[ConditionFlag.BetweenAreas51] || c[ConditionFlag.LoggingOut] ||
               c[ConditionFlag.OccupiedInCutSceneEvent] || c[ConditionFlag.WatchingCutscene] ||
               c[ConditionFlag.WatchingCutscene78] || Plugin.ClientState.IsGPosing;
    }

    public static bool InLoadingScreen()
    {
        var c = Plugin.Condition;
        return c[ConditionFlag.BetweenAreas] || c[ConditionFlag.BetweenAreas51];
    }

    /// <summary>The game's named area and sub-area you're standing in (what the map header shows).</summary>
    public static (uint Area, uint Sub) PlaceIds()
    {
        var ti = TerritoryInfo.Instance();
        return ti == null ? (0, 0) : (ti->AreaPlaceNameId, ti->SubAreaPlaceNameId);
    }

    public static string PlaceNameText(uint id) =>
        id != 0 && Plugin.DataManager.GetExcelSheet<PlaceName>().TryGetRow(id, out var p) && p.Name.ExtractText() is { Length: > 0 } n
            ? n : $"place {id}";

    public static int EorzeaHour()
    {
        var fw = Framework.Instance();
        if (fw == null) return 12;
        var et = fw->ClientTime.EorzeaTime;
        return (int)(et / 3600 % 24);
    }

    public static uint CurrentWeather()
    {
        var wm = WeatherManager.Instance();
        return wm == null ? 0u : wm->GetCurrentWeather();
    }

    public static bool IsMoving()
    {
        var agent = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentMap.Instance();
        return agent != null && agent->IsPlayerMoving;
    }

    public static bool InDuty()
    {
        if (PlaceKind() is IntendedUse.IslandSanctuary or IntendedUse.Inn or IntendedUse.HousingIndoor or IntendedUse.GoldSaucer)
            return false;
        var c = Plugin.Condition;
        return c[ConditionFlag.BoundByDuty] || c[ConditionFlag.BoundByDuty56] || c[ConditionFlag.BoundByDuty95];
    }

    public static IntendedUse? PlaceKind()
    {
        if (!Plugin.DataManager.GetExcelSheet<TerritoryType>().TryGetRow(Plugin.ClientState.TerritoryType, out var t))
            return null;
        return (IntendedUse)t.TerritoryIntendedUse.RowId;
    }

    // ---- Houses (same rules as Creature Comforts) --------------------------------------------

    public static HouseId? CurrentHouse()
    {
        var hm = HousingManager.Instance();
        if (hm == null || !hm->IsInside()) return null;
        var id = hm->GetCurrentIndoorHouseId();
        return id.Id == 0 || id.Id == ulong.MaxValue ? null : id;
    }

    public static bool SameHome(ulong saved, HouseId here) => SameHome((HouseId)saved, here);

    public static bool SameHome(HouseId a, HouseId b)
    {
        if (a.WorldId != 0 && b.WorldId != 0 && a.WorldId != b.WorldId) return false;
        if (a.TerritoryTypeId != b.TerritoryTypeId || a.WardIndex != b.WardIndex || a.IsApartment != b.IsApartment)
            return false;
        // Houses: same plot AND same room, so a private chamber isn't the same place as the house around it.
        return a.IsApartment
            ? a.ApartmentDivision == b.ApartmentDivision && a.RoomNumber == b.RoomNumber
            : a.PlotIndex == b.PlotIndex && Room(a) == Room(b);
    }

    /// <summary>Room inside a house: 0 for the house itself (the workshop counts as the house), else a chamber.</summary>
    private static int Room(HouseId h) => h.IsWorkshop ? 0 : h.RoomNumber;

    /// <summary>Anywhere in your Free Company's house: the house, its workshop, or any private chamber in it.</summary>
    public static bool IsMyFcHouse(HouseId here)
    {
        var fc = HousingManager.GetOwnedHouseId(EstateType.FreeCompanyEstate, 0);
        if (fc.Id == 0 || fc.Id == ulong.MaxValue || here.IsApartment) return false;
        if (fc.WorldId != 0 && here.WorldId != 0 && fc.WorldId != here.WorldId) return false;
        return fc.TerritoryTypeId == here.TerritoryTypeId && fc.WardIndex == here.WardIndex && fc.PlotIndex == here.PlotIndex;
    }

    /// <summary>
    /// Places that are really yours: your house, apartment, private chamber and shared houses.
    /// The FC house is left out on purpose (it's shared with the whole FC); rules can pick it separately.
    /// </summary>
    public static bool IsOwnedByMe(HouseId here)
    {
        var owned = new[]
        {
            HousingManager.GetOwnedHouseId(EstateType.PersonalEstate, 0),
            HousingManager.GetOwnedHouseId(EstateType.ApartmentRoom, 0),
            HousingManager.GetOwnedHouseId(EstateType.SharedEstate, 0),
            HousingManager.GetOwnedHouseId(EstateType.SharedEstate, 1),
        };
        if (owned.Any(o => Valid(o) && SameHome(o, here))) return true;

        // Private chamber: must be inside a room of that house (never the FC house's main hall), and the
        // right room if the game tells us which one.
        var chamber = HousingManager.GetOwnedHouseId(EstateType.PersonalChambers, 0);
        if (!Valid(chamber) || here.IsApartment || Room(here) == 0) return false;
        if (chamber.WorldId != 0 && here.WorldId != 0 && chamber.WorldId != here.WorldId) return false;
        return chamber.TerritoryTypeId == here.TerritoryTypeId && chamber.WardIndex == here.WardIndex &&
               chamber.PlotIndex == here.PlotIndex && (Room(chamber) == 0 || Room(chamber) == Room(here));
    }

    private static bool Valid(HouseId h) => h.Id != 0 && h.Id != ulong.MaxValue;

    public static string HouseName(HouseId id)
    {
        var district = Plugin.DataManager.GetExcelSheet<TerritoryType>().TryGetRow(id.TerritoryTypeId, out var t)
            ? t.PlaceName.ValueNullable?.Name.ExtractText() ?? "Housing"
            : "Housing";
        if (id.IsApartment)
            return $"{district}, Ward {id.WardIndex + 1}{(id.ApartmentDivision == 1 ? " (Subdivision)" : "")}, Apartment {id.RoomNumber}";
        var room = Room(id);
        return $"{district}, Ward {id.WardIndex + 1}, Plot {id.PlotIndex + 1}{(room > 0 ? $", Room {room}" : "")}";
    }

    // ---- Emotes ------------------------------------------------------------------------------

    private static ushort? twirl, examine, pointMe;

    /// <summary>Emote rows found by their English command, so other client languages work too.</summary>
    public static ushort TwirlEmote => twirl ??= FindEmote("/twirl");
    public static ushort ExamineSelfEmote => examine ??= FindEmote("/examineself");
    public static ushort MeEmote => pointMe ??= FindEmote("/me");

    private static ushort FindEmote(string command)
    {
        foreach (var e in Plugin.DataManager.GetExcelSheet<Emote>(ClientLanguage.English))
        {
            var cmd = e.TextCommand.ValueNullable;
            if (cmd == null) continue;
            if (string.Equals(cmd.Value.Command.ExtractText(), command, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(cmd.Value.Alias.ExtractText(), command, StringComparison.OrdinalIgnoreCase))
                return (ushort)e.RowId;
        }
        Plugin.Log.Warning($"Couldn't find the emote for {command}");
        return 0;
    }

    public static bool KnowsEmote(ushort id)
    {
        if (id == 0) return false;
        var ui = UIState.Instance();
        return ui != null && ui->IsEmoteUnlocked(id);
    }

    public static ushort CurrentEmote()
    {
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null) return 0;
        return ((Character*)me.Address)->EmoteController.EmoteId;
    }

    public static string EmoteName(ushort id) =>
        Plugin.DataManager.GetExcelSheet<Emote>().TryGetRow(id, out var e) && e.Name.ExtractText() is { Length: > 0 } n ? n : $"emote {id}";

    // ---- Picker lists ------------------------------------------------------------------------

    private static List<(uint Id, string Name, string Region)>? places;
    private static List<(string Name, List<uint> Ids)>? weathers;
    private static List<(uint Id, string Name, string Abbr)>? jobs;

    /// <summary>Overworld zones, cities, housing districts and residential areas, by name.</summary>
    public static List<(uint Id, string Name, string Region)> Places()
    {
        if (places != null) return places;
        var seen = new HashSet<string>();
        var list = new List<(uint, string, string)>();
        var wanted = new IntendedUse[] { IntendedUse.Town, IntendedUse.Overworld, IntendedUse.Inn, IntendedUse.HousingOutdoor,
                             IntendedUse.HousingIndoor, IntendedUse.GoldSaucer, IntendedUse.IslandSanctuary };
        foreach (var t in Plugin.DataManager.GetExcelSheet<TerritoryType>())
        {
            var name = t.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty;
            if (name.Length == 0) continue;
            var use = (IntendedUse)t.TerritoryIntendedUse.RowId;
            if (Array.IndexOf(wanted, use) < 0) continue;
            var region = t.PlaceNameRegion.ValueNullable?.Name.ExtractText() ?? string.Empty;
            if (!seen.Add(name + "|" + region)) continue;
            list.Add((t.RowId, name, region));
        }
        places = list.OrderBy(x => x.Item2, StringComparer.CurrentCultureIgnoreCase).ToList();
        return places;
    }

    public static string PlaceName(uint id) =>
        Plugin.DataManager.GetExcelSheet<TerritoryType>().TryGetRow(id, out var t)
            ? t.PlaceName.ValueNullable?.Name.ExtractText() is { Length: > 0 } n ? n : $"zone {id}"
            : $"zone {id}";

    /// <summary>Weathers grouped by name (the game has several rows for "Clear Skies" and so on).</summary>
    public static List<(string Name, List<uint> Ids)> Weathers()
    {
        if (weathers != null) return weathers;
        var byName = new Dictionary<string, List<uint>>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var w in Plugin.DataManager.GetExcelSheet<Weather>())
        {
            var name = w.Name.ExtractText();
            if (name.Length == 0) continue;
            if (!byName.TryGetValue(name, out var ids)) byName[name] = ids = [];
            ids.Add(w.RowId);
        }
        weathers = byName.Select(kv => (kv.Key, kv.Value)).OrderBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        return weathers;
    }

    public static string WeatherName(uint id) =>
        Plugin.DataManager.GetExcelSheet<Weather>().TryGetRow(id, out var w) && w.Name.ExtractText() is { Length: > 0 } n ? n : $"weather {id}";

    public static List<(uint Id, string Name, string Abbr)> Jobs()
    {
        if (jobs != null) return jobs;
        var list = new List<(uint, string, string)>();
        foreach (var j in Plugin.DataManager.GetExcelSheet<ClassJob>())
        {
            if (j.RowId == 0) continue;
            var name = j.Name.ExtractText();
            if (name.Length == 0) continue;
            list.Add((j.RowId, Capitalize(name), j.Abbreviation.ExtractText()));
        }
        jobs = list.OrderBy(x => x.Item3).ToList();
        return jobs;
    }

    public static string JobName(uint id) =>
        Plugin.DataManager.GetExcelSheet<ClassJob>().TryGetRow(id, out var j) ? j.Abbreviation.ExtractText() : $"job {id}";

    private static string Capitalize(string s) =>
        string.Join(' ', s.Split(' ').Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..]));

    /// <summary>Order the activity checklist is shown in (grouped, not enum order).</summary>
    public static readonly Activity[] ActivityOrder =
    [
        Activity.Wading, Activity.Swimming, Activity.Floating, Activity.Diving,
        Activity.Mounted, Activity.Flying, Activity.RidingUnderwater,
        Activity.InCombat, Activity.WeaponDrawn, Activity.Dead, Activity.InDuty,
        Activity.Crafting, Activity.Gathering, Activity.Fishing, Activity.Performing,
    ];

    public static string ActivityName(Activity a) => a switch
    {
        Activity.InCombat => "In combat",
        Activity.WeaponDrawn => "Weapon drawn",
        Activity.InDuty => "In a duty",
        Activity.Performing => "Playing an instrument",
        Activity.Flying => "Flying",
        Activity.Wading => "Wading in water",
        Activity.Floating => "Floating (still on the water)",
        Activity.RidingUnderwater => "Riding underwater",
        Activity.Dead => "Knocked out",
        Activity.Mounted => "Mounted (on the ground)",
        _ => a.ToString(),
    };
}
