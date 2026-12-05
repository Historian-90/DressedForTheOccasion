using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Windowing;

namespace DressedForTheOccasion.Windows;

/// <summary>
/// Laid out like Outer Voice, EasyIsle and Creature Comforts: a header, an icon rail on the left, one page
/// at a time on the right. Each rule reads as a sentence: "Wear [design] when [Swimming] [Costa del Sol]".
/// </summary>
public sealed class MainWindow : Window
{
    private static readonly Vector4 Muted = new(0.65f, 0.65f, 0.65f, 1f);
    private static readonly Vector4 Warn = new(1f, 0.75f, 0.35f, 1f);
    private static readonly Vector4 Bad = new(1f, 0.45f, 0.45f, 1f);
    private static readonly Vector4 Good = new(0.55f, 0.9f, 0.55f, 1f);
    private static readonly Vector4 Accent = new(0.55f, 0.42f, 0.85f, 1f);
    private static readonly Vector4 Chip = new(0.30f, 0.25f, 0.45f, 1f);
    private static readonly Vector4 ChipHover = new(0.40f, 0.33f, 0.60f, 1f);
    private static readonly Vector4 ExceptChip = new(0.45f, 0.22f, 0.22f, 1f);
    private static readonly Vector4 ExceptChipHover = new(0.60f, 0.30f, 0.30f, 1f);
    private static readonly Vector4 ExceptText = new(1f, 0.6f, 0.55f, 1f);
    private static readonly Vector4 OrText = new(0.65f, 0.8f, 1f, 1f);
    private const float RailWidth = 46f;

    private enum Page { Outfits, Change, QuickBar, Areas, Homes, Now }

    private readonly Plugin plugin;
    private Page page = Page.Outfits;
    private string? pageError;

    private string designFilter = string.Empty;
    private string listFilter = string.Empty;
    private string barFilter = string.Empty;
    // Keyed by rule, row and kind. Rows: 0 = "when", -1 = "except when", 1.. = "or when" groups.
    private const int WhenRow = 0;
    private const int ExceptRow = -1;
    private (Guid Rule, int Row, ConditionKind Kind)? openEditor;   // picked from a "+" menu, opens this frame
    private (Guid Rule, int Row, ConditionKind Kind)? editing;      // editor showing (chip kept visible)
    private Guid tryDesign = Guid.Empty;
    private string tryDesignName = string.Empty;

    private Configuration Config => plugin.Configuration;

    public MainWindow(Plugin plugin) : base("Dressed for the Occasion###DressedForTheOccasionMain")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(620, 420) };
        Size = new Vector2(820, 600);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        DrawHeader();
        ImGui.Separator();

        ImGui.BeginChild("##rail", new Vector2(RailWidth, 0));
        RailButton(Page.Outfits, FontAwesomeIcon.Tshirt, "Outfits\nWhich Glamourer design to wear, and when.");
        RailButton(Page.Change, FontAwesomeIcon.SyncAlt, "The change\nHow your character shows a change: /twirl or /me, an optional /em line, /examineself.");
        RailButton(Page.QuickBar, FontAwesomeIcon.Bolt, "Quick bar\nChoose which designs the quick bar offers.");
        RailButton(Page.Areas, FontAwesomeIcon.DrawPolygon, "Drawn areas\nDraw your own shapes on a zone's map (just the beach, not the jungle) for \"Drawn area\" rules.");
        RailButton(Page.Homes, FontAwesomeIcon.Home, "Homes\nHouses and apartments your rules can name.");
        RailButton(Page.Now, FontAwesomeIcon.Eye, "Right now\nWhat the plugin sees, and which rule is winning.");
        ImGui.EndChild();

        ImGui.SameLine();
        ImGui.BeginChild("##page", Vector2.Zero);
        try
        {
            switch (page)
            {
                case Page.Outfits: DrawOutfits(); break;
                case Page.Change: DrawChange(); break;
                case Page.QuickBar: DrawQuickBarPage(); break;
                case Page.Areas: DrawAreas(); break;
                case Page.Homes: DrawHomes(); break;
                case Page.Now: DrawNow(); break;
            }
            pageError = null;
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, $"{page} page failed");
            pageError = ex.ToString();
        }
        if (pageError != null)
        {
            Colored(Bad, $"Something went wrong drawing the {page} page.");
            if (ImGui.Button("Copy error")) ImGui.SetClipboardText(pageError);
        }
        ImGui.EndChild();
    }

    private void RailButton(Page target, FontAwesomeIcon icon, string tooltip)
    {
        var size = new Vector2(RailWidth - 8, RailWidth - 8);
        var clicked = page == target
            ? ImGuiComponents.IconButton((int)target, icon, Accent, Accent, Accent, size)
            : ImGuiComponents.IconButton((int)target, icon, new Vector4(0, 0, 0, 0), null, null, size);
        if (clicked) page = target;
        if (ImGui.IsItemHovered()) Tip(tooltip);
        ImGui.Spacing();
    }

    /// <summary>Next header item on the same line, or a new line if it won't fit.</summary>
    private static void HeaderSameLine(float width)
    {
        ImGui.SameLine();
        if (ImGui.GetContentRegionAvail().X < width) ImGui.NewLine();
    }

    private void DrawHeader()
    {
        var on = Config.Enabled;
        if (ImGui.Checkbox("Rules on", ref on))
        {
            Config.Enabled = on;
            Config.Save();
            if (on) plugin.Engine.Reset();
            else plugin.Director.Interrupt();
        }
        if (ImGui.IsItemHovered()) Tip("Untick to stop all automatic outfit changes. Nothing you're wearing changes when you untick it.");

        ImGui.SameLine();
        var duty = Config.PauseInDuties;
        if (ImGui.Checkbox("Pause in duties", ref duty))
        {
            Config.PauseInDuties = duty;
            Config.Save();
        }
        if (ImGui.IsItemHovered()) Tip("Inside dungeons, trials, raids and other duties, no rule changes your outfit (so a puddle mid-fight doesn't put you in swimwear). Your outfit is sorted out again when you leave.");

        HeaderSameLine(150);
        var hold = Config.HoldInCombat;
        if (ImGui.Checkbox("Hold in combat", ref hold))
        {
            Config.HoldInCombat = hold;
            Config.Save();
        }
        if (ImGui.IsItemHovered()) Tip("When combat starts, whatever you're wearing stays on until the fight is over, in either direction: a mob won't knock you out of your swimsuit, and a fight won't put you into one. The rules check again once combat ends.");

        HeaderSameLine(150);
        var scene = Config.PlayChange;
        if (ImGui.Checkbox("Show the change", ref scene))
        {
            Config.PlayChange = scene;
            Config.Save();
        }
        if (ImGui.IsItemHovered()) Tip("Your character twirls (or points to themselves with /me) and looks themselves over when an outfit changes. Untick to just swap.");

        HeaderSameLine(110);
        var bar = Config.ShowQuickBar;
        if (ImGui.Checkbox("Quick bar", ref bar))
        {
            Config.ShowQuickBar = bar;
            Config.Save();
        }
        if (ImGui.IsItemHovered()) Tip("A small bar to change into any design now, like Glamourer's quick design bar. Its pick is worn whenever no rule fits, until you press its refresh button. \"/occasion bar\" also shows or hides it.");

        HeaderSameLine(40);
        if (ImGuiComponents.IconButton("recheck", FontAwesomeIcon.Redo)) plugin.Engine.Reset();
        if (ImGui.IsItemHovered()) Tip("Put on whatever the rules want right now (quietly).");

        HeaderSameLine(160);
        ImGui.AlignTextToFramePadding();
        if (plugin.Glamourer.Available) ImGui.TextColored(Good, "Glamourer connected");
        else ImGui.TextColored(Warn, "Glamourer not found");
    }

    // ---- Outfits -------------------------------------------------------------------------------

    private void DrawOutfits()
    {
        Title("Outfits");
        Note("Rules are checked from the top; the first one that fits wins. Inside one chip any choice counts; different chips must all fit.");
        ImGui.Spacing();

        Rule? moveUp = null, moveDown = null, remove = null;
        for (var i = 0; i < Config.Rules.Count; i++)
        {
            var rule = Config.Rules[i];
            ImGui.PushID(rule.Id.ToString());
            var winning = plugin.Engine.Winning == rule;
            var cardStart = ImGui.GetCursorScreenPos();
            var pad = ImGui.GetStyle().FramePadding;
            ImGui.SetCursorScreenPos(cardStart + pad);
            ImGui.BeginGroup();

            var enabled = rule.Enabled;
            if (ImGui.Checkbox("##on", ref enabled))
            {
                rule.Enabled = enabled;
                Config.Save();
            }
            if (ImGui.IsItemHovered()) Tip(enabled ? "On. Untick to skip this rule." : "Off: skipped.");
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Wear");
            ImGui.SameLine();
            DesignCombo("##design", rule.DesignId, rule.DesignName, 230, (id, name) =>
            {
                rule.DesignId = id;
                rule.DesignName = name;
            });
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(rule.UsesAny() || rule.OrWhen.Exists(g => g.UsesAny()) ? "when" : "always");

            // Buttons on the right.
            var right = ImGui.GetWindowContentRegionMax().X - 3 * (ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X);
            ImGui.SameLine(right);
            if (ImGuiComponents.IconButton("up", FontAwesomeIcon.ArrowUp) && i > 0) moveUp = rule;
            if (ImGui.IsItemHovered()) Tip("Move up (checked earlier).");
            ImGui.SameLine();
            if (ImGuiComponents.IconButton("down", FontAwesomeIcon.ArrowDown) && i < Config.Rules.Count - 1) moveDown = rule;
            if (ImGui.IsItemHovered()) Tip("Move down.");
            ImGui.SameLine();
            if (ImGuiComponents.IconButton("del", FontAwesomeIcon.Trash) && ImGui.GetIO().KeyCtrl) remove = rule;
            if (ImGui.IsItemHovered()) Tip("Hold Ctrl and click to delete this rule.");

            DrawChips(rule);

            var quiet = rule.QuietChange;
            if (ImGui.Checkbox("Change quietly##quiet", ref quiet))
            {
                rule.QuietChange = quiet;
                Config.Save();
            }
            if (ImGui.IsItemHovered()) Tip("For this rule, swap without any emotes or chat line (handy for combat or mount outfits).");
            if (rule.DesignId == Guid.Empty)
            {
                ImGui.SameLine();
                ImGui.TextColored(Warn, "Pick a design for this rule to work.");
            }
            ImGui.EndGroup();
            // A rounded frame around the card; green while this rule is the one being worn.
            var cardEnd = new Vector2(cardStart.X + ImGui.GetContentRegionAvail().X, ImGui.GetItemRectMax().Y + pad.Y);
            ImGui.GetWindowDrawList().AddRect(cardStart, cardEnd,
                ImGui.GetColorU32(winning ? Good : new Vector4(1, 1, 1, 0.18f)), 6f, ImDrawFlags.None, winning ? 2f : 1f);
            ImGui.SetCursorScreenPos(new Vector2(cardStart.X, cardEnd.Y + 2));
            ImGui.Dummy(new Vector2(0, 0));
            ImGui.PopID();
            ImGui.Spacing();
        }

        if (moveUp != null) Move(moveUp, -1);
        if (moveDown != null) Move(moveDown, 1);
        if (remove != null)
        {
            Config.Rules.Remove(remove);
            Config.Save();
        }

        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Plus, "New rule"))
        {
            Config.Rules.Add(new Rule());
            Config.Save();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("When no rule fits:");
        ImGui.SameLine();
        string[] modes = ["Leave the outfit as it is", "Hand back to Glamourer", "Wear a design"];
        var mode = (int)Config.Otherwise;
        ImGui.SetNextItemWidth(210);
        if (ImGui.Combo("##otherwise", ref mode, modes, modes.Length))
        {
            Config.Otherwise = (OtherwiseMode)mode;
            Config.Save();
        }
        if (ImGui.IsItemHovered())
            Tip("Leave: keep wearing whatever the last rule put on.\nHand back: undo our changes and let Glamourer's own automation (or your real gear) show.\nWear a design: your everyday outfit.\n\nA design picked on the quick bar takes this place until you press the bar's refresh button.");
        if (Config.Otherwise == OtherwiseMode.WearDesign)
        {
            ImGui.SameLine();
            DesignCombo("##otherwiseDesign", Config.OtherwiseDesign, Config.OtherwiseDesignName, 230, (id, name) =>
            {
                Config.OtherwiseDesign = id;
                Config.OtherwiseDesignName = name;
            });
        }
        DrawManualNote();
    }

    private void DrawManualNote()
    {
        if (Config.ManualDesign == Guid.Empty) return;
        var name = plugin.Glamourer.Find(Config.ManualDesign)?.Name ?? Config.ManualDesignName;
        Colored(Accent, $"Right now the quick bar's \"{name}\" is used instead. Press refresh on the quick bar to go back to this.");
    }

    private void Move(Rule rule, int by)
    {
        var i = Config.Rules.IndexOf(rule);
        var j = i + by;
        if (i < 0 || j < 0 || j >= Config.Rules.Count) return;
        (Config.Rules[i], Config.Rules[j]) = (Config.Rules[j], Config.Rules[i]);
        Config.Save();
    }

    private void DrawChips(Rule rule)
    {
        var indent = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X;
        ImGui.Indent(indent);
        DrawChipRow(rule, rule, WhenRow);
        for (var i = 0; i < rule.OrWhen.Count; i++)
            DrawChipRow(rule, rule.OrWhen[i], i + 1);
        if (RowShown(rule, rule.Except, ExceptRow)) DrawChipRow(rule, rule.Except, ExceptRow);
        ImGui.Unindent(indent);

        // An "or when" group left empty (all chips removed, or its first editor closed unused) goes away.
        for (var i = rule.OrWhen.Count - 1; i >= 0; i--)
        {
            if (RowShown(rule, rule.OrWhen[i], i + 1)) continue;
            rule.OrWhen.RemoveAt(i);
            // Rows below it move up one.
            if (editing is { } e && e.Rule == rule.Id && e.Row > i + 1) editing = (e.Rule, e.Row - 1, e.Kind);
            if (openEditor is { } o && o.Rule == rule.Id && o.Row > i + 1) openEditor = (o.Rule, o.Row - 1, o.Kind);
            Config.Save();
        }
    }

    private bool RowShown(Rule rule, ConditionSet set, int row) =>
        set.UsesAny() ||
        editing is { } e && e.Rule == rule.Id && e.Row == row ||
        openEditor is { } o && o.Rule == rule.Id && o.Row == row;

    /// <summary>One row of chips: the rule's "when" conditions, an "or when" group, or its "except when" ones.</summary>
    private void DrawChipRow(Rule rule, ConditionSet set, int row)
    {
        var except = row == ExceptRow;
        ImGui.PushID($"row{row}");
        // A condition picked from a "+" menu: open its editor right away, in this same frame.
        if (openEditor is { } oe && oe.Rule == rule.Id && oe.Row == row)
        {
            ImGui.OpenPopup($"edit{oe.Kind}");
            editing = oe;
            openEditor = null;
        }

        var first = true;
        if (except)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ExceptText, "except when");
            if (ImGui.IsItemHovered()) Tip("If any one of these fits, this rule is skipped (the next rule down gets a chance).");
            first = false;
        }
        else if (row > 0)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(OrText, "or when");
            if (ImGui.IsItemHovered()) Tip("The rule also fits when everything on this row fits, even if the row above doesn't.\nRemove every chip on the row to remove the row.");
            first = false;
        }

        foreach (var kind in Enum.GetValues<ConditionKind>())
        {
            // Keep a new, still-empty chip on screen while its editor is open.
            if (!set.Uses(kind) && editing != (rule.Id, row, kind)) continue;
            var label = $"{KindLabel(kind)}: {Summary(set, kind)}";
            FlowSameLine(ref first, ImGui.CalcTextSize(label).X + ImGui.GetFrameHeight() * 1.6f);
            ImGui.PushStyleColor(ImGuiCol.Button, except ? ExceptChip : Chip);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, except ? ExceptChipHover : ChipHover);
            if (ImGui.SmallButton($"{label}##chip{kind}"))
            {
                listFilter = string.Empty;
                ImGui.OpenPopup($"edit{kind}");
                editing = (rule.Id, row, kind);
            }
            ImGui.PopStyleColor(2);
            // The editor opens right under its chip, wherever the mouse was.
            var anchor = new Vector2(ImGui.GetItemRectMin().X, ImGui.GetItemRectMax().Y + 2);
            if (ImGui.IsItemHovered()) Tip("Click to change.");
            ImGui.SameLine(0, 2);
            if (ImGui.SmallButton($"x##clear{kind}"))
            {
                set.Clear(kind);
                Config.Save();
            }
            if (ImGui.IsItemHovered()) Tip($"Remove the {KindLabel(kind).ToLowerInvariant()} {(except ? "exception" : "condition")}.");
            DrawEditor(rule, set, row, kind, anchor);
        }

        if (!except)
        {
            FlowSameLine(ref first, row == WhenRow ? 220 : 90);
            if (ImGui.SmallButton("+ condition")) ImGui.OpenPopup("addCondition");
            if (ImGui.IsItemHovered())
                Tip(row == WhenRow ? "Add something that has to fit for this outfit." : "Add something else that has to fit on this \"or when\" row.");
            AddKindPopup("addCondition", rule, set, row);
        }
        if (row == WhenRow)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("+ or")) ImGui.OpenPopup("addOr");
            if (ImGui.IsItemHovered())
                Tip("Add another, separate way for this rule to fit, on its own \"or when\" row.\nExample: wear the swimsuit at home OR in an inn, OR while swimming.\n(Several picks inside one chip mean \"any of these\", but different chips on one row must ALL fit.)");
            AddKindPopup("addOr", rule, null, rule.OrWhen.Count + 1);
            ImGui.SameLine();
            if (ImGui.SmallButton("+ except")) ImGui.OpenPopup("addExcept");
            if (ImGui.IsItemHovered()) Tip("Add somewhere or something where this rule should NOT apply, like one area of a zone the rule otherwise covers.");
            AddKindPopup("addExcept", rule, rule.Except, ExceptRow);
        }
        ImGui.PopID();
    }

    /// <summary>Menu of condition kinds. A null set means "a new or-when group" (made when a kind is picked).</summary>
    private void AddKindPopup(string id, Rule rule, ConditionSet? set, int row)
    {
        if (!ImGui.BeginPopup(id)) return;
        if (row == ExceptRow) ImGui.TextColored(ExceptText, "Skip this rule when...");
        else if (set == null) ImGui.TextColored(OrText, "Or wear it when...");
        foreach (var kind in Enum.GetValues<ConditionKind>())
        {
            if (set != null && set.Uses(kind)) continue;
            var picked = ImGui.Selectable($"{KindLabel(kind)}##kind{kind}");
            if (KindHint(kind) is { } hint)
            {
                ImGui.SameLine(130);
                ImGui.TextColored(Muted, hint);
            }
            if (picked)
            {
                listFilter = string.Empty;
                if (set == null)
                {
                    rule.OrWhen.Add(new ConditionSet());
                    row = rule.OrWhen.Count;
                }
                openEditor = (rule.Id, row, kind);
            }
        }
        ImGui.EndPopup();
    }

    private static void FlowSameLine(ref bool first, float width)
    {
        if (first)
        {
            first = false;
            return;
        }
        ImGui.SameLine();
        if (ImGui.GetContentRegionAvail().X < width) ImGui.NewLine();
    }

    private static string? ActivityTip(Activity a) => a switch
    {
        Activity.Wading => "Standing or walking in water that isn't deep enough to swim.",
        Activity.Swimming => "On the surface of the water, moving or not.",
        Activity.Floating => "On the surface and not moving. A rule with Swimming also covers this.",
        Activity.Diving => "Under the water, not on a mount.",
        Activity.Flying => "On a mount in the air.",
        Activity.RidingUnderwater => "On a mount under the water.",
        Activity.Dead => "Knocked out, waiting to be raised.",
        Activity.InDuty => "Only works with \"Pause in duties\" turned off at the top of the window.",
        Activity.InCombat => "Only works with \"Hold in combat\" turned off at the top of the window.",
        _ => null,
    };

    private static string KindLabel(ConditionKind kind) => kind switch
    {
        ConditionKind.Activity => "Doing",
        ConditionKind.Place => "In zone",
        ConditionKind.Home => "At home",
        ConditionKind.Weather => "Weather",
        ConditionKind.Time => "Time",
        ConditionKind.Job => "Job",
        ConditionKind.Area => "Drawn area",
        ConditionKind.SubArea => "At landmark",
        _ => kind.ToString(),
    };

    /// <summary>Short grey hint beside a kind in the "+" menus, so the three place kinds don't get mixed up.</summary>
    private static string? KindHint(ConditionKind kind) => kind switch
    {
        ConditionKind.Place => "a whole map: a field, city, inn room, dungeon",
        ConditionKind.SubArea => "a place the game names on its map",
        ConditionKind.Area => "a shape you drew on the Drawn areas page",
        _ => null,
    };

    private string Summary(ConditionSet rule, ConditionKind kind)
    {
        IEnumerable<string> names = kind switch
        {
            ConditionKind.Activity => rule.Activities.Select(GameInfo.ActivityName),
            ConditionKind.Place => rule.Places.Select(GameInfo.PlaceName),
            ConditionKind.Home => HomeNames(rule),
            ConditionKind.Weather => rule.Weathers.Select(GameInfo.WeatherName).Distinct(),
            ConditionKind.Time => rule.Times.Select(t => t.ToString()),
            ConditionKind.Job => rule.Jobs.Select(GameInfo.JobName),
            ConditionKind.Area => rule.Areas.Select(id => Config.Areas.Find(a => a.Id == id)?.Name ?? "(deleted area)"),
            ConditionKind.SubArea => rule.SubAreas.Select(GameInfo.PlaceNameText),
            _ => [],
        };
        var list = names.ToList();
        if (list.Count == 0) return "(pick...)";
        return list.Count <= 3 ? string.Join(", ", list) : $"{string.Join(", ", list.Take(2))} +{list.Count - 2} more";
    }

    private IEnumerable<string> HomeNames(ConditionSet rule)
    {
        if (rule.AnyOwnHome) yield return "any of mine";
        if (rule.AnyFcHouse) yield return "FC house";
        if (rule.AnyHouse) yield return "any house";
        foreach (var h in rule.Homes)
            yield return Config.SavedHomes.FirstOrDefault(s => s.HouseId == h)?.Label is { Length: > 0 } l ? l : "a saved home";
    }

    // ---- Condition editors ---------------------------------------------------------------------

    private void DrawEditor(Rule owner, ConditionSet rule, int row, ConditionKind kind, Vector2 anchor)
    {
        ImGui.SetNextWindowPos(anchor, ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(new Vector2(260, 0), new Vector2(460, 460));
        if (!ImGui.BeginPopup($"edit{kind}"))
        {
            // Editor closed: an empty chip disappears again.
            if (editing == (owner.Id, row, kind)) editing = null;
            return;
        }
        if (row == ExceptRow) ImGui.TextColored(ExceptText, $"Skip this rule when {KindLabel(kind).ToLowerInvariant()}:");
        else if (row > 0) ImGui.TextColored(OrText, $"Or when {KindLabel(kind).ToLowerInvariant()}:");
        var snap = plugin.Engine.Last;
        var changed = false;
        switch (kind)
        {
            case ConditionKind.Activity:
                foreach (var a in GameInfo.ActivityOrder)
                {
                    changed |= Toggle(GameInfo.ActivityName(a), rule.Activities, a);
                    if (ImGui.IsItemHovered() && ActivityTip(a) is { } tip) Tip(tip);
                }
                if (GameInfo.WadingBroken) Colored(Warn, "Wading can't be detected after the last game patch; it'll come back with a plugin update.");
                break;

            case ConditionKind.Time:
                changed |= Toggle("Morning (6:00-12:00 ET)", rule.Times, TimeOfDay.Morning);
                changed |= Toggle("Afternoon (12:00-18:00 ET)", rule.Times, TimeOfDay.Afternoon);
                changed |= Toggle("Evening (18:00-22:00 ET)", rule.Times, TimeOfDay.Evening);
                changed |= Toggle("Night (22:00-6:00 ET)", rule.Times, TimeOfDay.Night);
                break;

            case ConditionKind.Place:
                Note("A whole zone: the map you're on, like Eastern La Noscea, Limsa Lominsa Lower Decks, an inn room or a dungeon. For part of a zone, use \"At landmark\" or \"Drawn area\".");
                if (snap != null && !rule.Places.Contains(snap.Territory) && ImGui.Button($"Add where I am ({GameInfo.PlaceName(snap.Territory)})"))
                {
                    rule.Places.Add(snap.Territory);
                    changed = true;
                }
                changed |= FilteredList(rule.Places, GameInfo.Places().Select(p => (p.Id, p.Name, p.Region)));
                break;

            case ConditionKind.Weather:
                if (snap != null && snap.Weather != 0 && !rule.Weathers.Contains(snap.Weather) &&
                    ImGui.Button($"Add the weather now ({GameInfo.WeatherName(snap.Weather)})"))
                {
                    AddWeatherGroup(rule, GameInfo.WeatherName(snap.Weather));
                    changed = true;
                }
                ImGui.SetNextItemWidth(-1);
                ImGui.InputTextWithHint("##filter", "Search...", ref listFilter, 64);
                ImGui.BeginChild("##list", new Vector2(0, 300));
                foreach (var (name, ids) in GameInfo.Weathers())
                {
                    if (listFilter.Length > 0 && !name.Contains(listFilter, StringComparison.CurrentCultureIgnoreCase)) continue;
                    var on = ids.Any(rule.Weathers.Contains);
                    if (ImGui.Checkbox(name, ref on))
                    {
                        rule.Weathers.RemoveAll(ids.Contains);
                        if (on) rule.Weathers.AddRange(ids);
                        changed = true;
                    }
                }
                ImGui.EndChild();
                break;

            case ConditionKind.Job:
                if (snap != null && !rule.Jobs.Contains(snap.Job) && ImGui.Button($"Add my job ({GameInfo.JobName(snap.Job)})"))
                {
                    rule.Jobs.Add(snap.Job);
                    changed = true;
                }
                var col = 0;
                foreach (var (id, name, abbr) in GameInfo.Jobs())
                {
                    var c = col++ % 5;
                    if (c != 0) ImGui.SameLine(c * 72);
                    var on = rule.Jobs.Contains(id);
                    if (ImGui.Checkbox($"{abbr}##{id}", ref on))
                    {
                        if (on) rule.Jobs.Add(id); else rule.Jobs.Remove(id);
                        changed = true;
                    }
                    if (ImGui.IsItemHovered()) Tip(name);
                }
                break;

            case ConditionKind.Area:
                Note("Shapes you drew yourself on a zone's map, on the Drawn areas page.");
                if (Config.Areas.Count == 0) Note("None drawn yet.");
                foreach (var a in Config.Areas)
                {
                    changed |= Toggle($"{a.Name}  ({GameInfo.PlaceName(a.Territory)})", rule.Areas, a.Id);
                    if (!a.IsUsable)
                    {
                        ImGui.SameLine();
                        ImGui.TextColored(Warn, "(not finished)");
                    }
                }
                if (snap != null && ImGui.Button("Draw a new area here..."))
                {
                    var created = NewAreaHere(snap);
                    if (created != null)
                    {
                        rule.Areas.Add(created.Id);
                        changed = true;
                        ImGui.CloseCurrentPopup();
                    }
                }
                Note("Edit or delete them on the Drawn areas page.");
                break;

            case ConditionKind.SubArea:
                if (snap != null)
                {
                    foreach (var here in new[] { snap.AreaPlace, snap.SubAreaPlace })
                    {
                        if (here == 0 || rule.SubAreas.Contains(here)) continue;
                        if (ImGui.Button($"Add where I am: {GameInfo.PlaceNameText(here)}##add{here}"))
                        {
                            rule.SubAreas.Add(here);
                            changed = true;
                        }
                    }
                }
                foreach (var id in rule.SubAreas.ToList())
                    changed |= Toggle(GameInfo.PlaceNameText(id), rule.SubAreas, id);
                Note("Places the game itself names inside a zone, like Costa del Sol or Bokaisen Hot Springs (the name under the zone at the top of the map). Nothing to draw: go there and add it with the button. For a shape of your own, use \"Drawn area\".");
                break;

            case ConditionKind.Home:
                var own = rule.AnyOwnHome;
                if (ImGui.Checkbox("Any of my own homes", ref own)) { rule.AnyOwnHome = own; changed = true; }
                if (ImGui.IsItemHovered()) Tip("Your house, apartment, private chamber (your FC room) or shared houses. Not the rest of the FC house: that's shared with your whole FC, so pick it below if you want it.");
                var fcHouse = rule.AnyFcHouse;
                if (ImGui.Checkbox("My Free Company's house", ref fcHouse)) { rule.AnyFcHouse = fcHouse; changed = true; }
                if (ImGui.IsItemHovered()) Tip("Anywhere in your FC's house: the main rooms, the workshop and any private chamber.");
                var any = rule.AnyHouse;
                if (ImGui.Checkbox("Inside any house", ref any)) { rule.AnyHouse = any; changed = true; }
                if (Config.SavedHomes.Count > 0) ImGui.Separator();
                foreach (var h in Config.SavedHomes)
                    changed |= Toggle(h.Label.Length > 0 ? h.Label : GameInfo.HouseName((FFXIVClientStructs.FFXIV.Client.Game.HouseId)h.HouseId), rule.Homes, h.HouseId);
                Note("Save other houses (a friend's place, a venue) on the Homes page.");
                break;
        }
        if (changed) Config.Save();
        ImGui.EndPopup();
    }

    private void AddWeatherGroup(ConditionSet rule, string name)
    {
        var group = GameInfo.Weathers().FirstOrDefault(w => w.Name == name);
        if (group.Ids == null) return;
        foreach (var id in group.Ids)
            if (!rule.Weathers.Contains(id)) rule.Weathers.Add(id);
    }

    private static bool Toggle<T>(string label, List<T> list, T value)
    {
        var on = list.Contains(value);
        if (!ImGui.Checkbox($"{label}##{value}", ref on)) return false;
        if (on) list.Add(value); else list.Remove(value);
        return true;
    }

    private bool FilteredList(List<uint> picked, IEnumerable<(uint Id, string Name, string Group)> items)
    {
        var changed = false;
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##filter", "Search...", ref listFilter, 64);
        ImGui.BeginChild("##list", new Vector2(0, 300));
        var shown = 0;
        foreach (var (id, name, group) in items.OrderByDescending(x => picked.Contains(x.Id)))
        {
            var on = picked.Contains(id);
            if (!on && listFilter.Length > 0 &&
                !name.Contains(listFilter, StringComparison.CurrentCultureIgnoreCase) &&
                !group.Contains(listFilter, StringComparison.CurrentCultureIgnoreCase)) continue;
            if (!on && ++shown > 200) continue;
            if (ImGui.Checkbox($"{name}##{id}", ref on))
            {
                if (on) picked.Add(id); else picked.Remove(id);
                changed = true;
            }
            if (group.Length > 0)
            {
                ImGui.SameLine();
                ImGui.TextColored(Muted, group);
            }
        }
        if (shown > 200) Note("Keep typing to narrow it down.");
        ImGui.EndChild();
        return changed;
    }

    // ---- Design picker -------------------------------------------------------------------------

    private void DesignCombo(string id, Guid current, string savedName, float width, Action<Guid, string> set)
    {
        DesignPicker.Combo(plugin, id, current, savedName, width, ref designFilter, (pid, name) =>
        {
            set(pid, name);
            Config.Save();
        });
    }

    // ---- The change ----------------------------------------------------------------------------

    private void DrawChange()
    {
        Title("The change");
        Note("When a rule changes your outfit, your character shows it to everyone around.");
        ImGui.Spacing();

        Check("Show the change", Config.PlayChange, v => Config.PlayChange = v,
            "Off: designs just swap with no emotes or chat line.");
        if (!Config.PlayChange) ImGui.BeginDisabled();

        ImGui.Spacing();
        Heading("/twirl");
        var twirl = GameInfo.TwirlEmote;
        var knows = GameInfo.KnowsEmote(twirl);
        Check("Twirl when you know it", Config.UseTwirl, v => Config.UseTwirl = v,
            "Your character spins and the new outfit goes on half-way round.");
        ImGui.SameLine();
        if (twirl == 0) ImGui.TextColored(Warn, "(couldn't find /twirl in the game data)");
        else if (knows) ImGui.TextColored(Good, "You know /twirl.");
        else ImGui.TextColored(Muted, "Not learned yet: Ballroom Etiquette - Fashion Forward, sold in the Occult Crescent.");
        Slider("Swap at##swap", Config.SwapAtSeconds, 0.5f, 8f, "%.1f s", v => Config.SwapAtSeconds = v,
            "Seconds into the spin when the new outfit appears. 4 s is half a turn, facing away from where you started.");
        Slider("Twirl length##len", Config.TwirlSeconds, 2f, 12f, "%.1f s", v => Config.TwirlSeconds = v,
            "How long the spin lasts. /examineself starts after this if the game doesn't say the spin ended first.");

        ImGui.Spacing();
        Heading("Without /twirl");
        Check("Point to yourself with /me", Config.UseMe, v => Config.UseMe = v,
            "When /twirl isn't learned (or is turned off), /me plays instead and the new outfit goes on during it. Off: the outfit just swaps before /examineself.");
        Slider("Swap at##meswap", Config.MeSwapAtSeconds, 0.2f, 4f, "%.1f s", v => Config.MeSwapAtSeconds = v,
            "Seconds into /me when the new outfit appears.");
        Slider("/me length##melen", Config.MeSeconds, 1f, 6f, "%.1f s", v => Config.MeSeconds = v,
            "How long /me lasts. /examineself starts after this if the game doesn't say it ended first.");

        ImGui.Spacing();
        Heading("Chat line (optional)");
        Check("Also post a line in chat", Config.PostChangeLine, v => Config.PostChangeLine = v,
            "Sends \"/em <line>\" as the change starts, with either emote. People nearby see it.");
        if (!Config.PostChangeLine) ImGui.BeginDisabled();
        var line = Config.ChangeLine;
        ImGui.SetNextItemWidth(320);
        if (ImGui.InputText("##line", ref line, 200)) Config.ChangeLine = line;
        if (ImGui.IsItemDeactivatedAfterEdit()) Config.Save();
        ImGui.SameLine();
        ImGui.TextColored(Muted, $"Thancred {ChangeDirector.Sanitize(Config.ChangeLine)}");
        if (!Config.PostChangeLine) ImGui.EndDisabled();

        ImGui.Spacing();
        Heading("Afterwards");
        Check("Look yourself over with /examineself", Config.PlayExamineSelf, v => Config.PlayExamineSelf = v,
            "Plays after /twirl or /me, unless you've started moving.");

        ImGui.Spacing();
        Heading("Timing");
        Check("Wait until you stand still", Config.WaitForStill, v => Config.WaitForStill = v,
            "If you're moving when an outfit should change (walking out of the water, say), the change plays once you stop instead of swapping quietly.");
        if (Config.WaitForStill)
        {
            ImGui.SameLine();
            Slider("Give up after##maxwait", Config.MaxWaitSeconds, 3f, 60f, "%.0f s", v => Config.MaxWaitSeconds = v,
                "Still moving after this long: the outfit just swaps.");
        }
        Slider("Rest between shown changes##cool", Config.CooldownSeconds, 0f, 120f, Config.CooldownSeconds < 0.5f ? "off" : "%.0f s", v => Config.CooldownSeconds = v,
            "After a change finishes, changes within this time swap quietly so you're not emoting all the time. Off: every change plays.");
        Slider("Hold before changing##settle", Config.SettleSeconds, 0f, 10f, "%.1f s", v => Config.SettleSeconds = v,
            "A new choice has to stay the same this long first. Stops flicker at weather changes or zone edges.");
        Slider("Check every##check", Config.CheckSeconds, 0.5f, 5f, "%.1f s", v => Config.CheckSeconds = v,
            "How often the rules look at where you are and what you're doing. Higher = a little lighter on your PC, a little slower to react. Checks never write to the log.");
        Check("Change quietly right after a loading screen", Config.QuietAfterZoning, v => Config.QuietAfterZoning = v,
            "Arriving somewhere new swaps straight away instead of twirling.");
        if (!Config.PlayChange) ImGui.EndDisabled();

        ImGui.Spacing();
        ImGui.Separator();
        Heading("Try it");
        DesignCombo("##try", tryDesign, tryDesignName, 230, (id, name) => { tryDesign = id; tryDesignName = name; });
        ImGui.SameLine();
        var canTry = tryDesign != Guid.Empty && !plugin.Director.Running;
        if (!canTry) ImGui.BeginDisabled();
        if (ImGui.Button("Change into it now"))
        {
            plugin.Director.Request(Outfit.Wear(tryDesign, tryDesignName), quiet: false, "trying it out", tryingOut: true);
            plugin.Engine.AcceptCurrent();
        }
        if (!canTry) ImGui.EndDisabled();
        Note("Plays the full change once. Your rules take over again at their next change (or press the redo button at the top).");
        if (plugin.Director.LastNote != null) Colored(Muted, plugin.Director.LastNote);
    }

    // ---- Quick bar -----------------------------------------------------------------------------

    private void DrawQuickBarPage()
    {
        Title("Quick bar");
        Note("Pick a design on the quick bar and press play to change into it now. Here you choose which designs it offers, so it only lists the ones you'd actually switch to.");
        ImGui.Spacing();

        Check("Show the quick bar", Config.ShowQuickBar, v => Config.ShowQuickBar = v,
            "Also at the top of this window, or \"/occasion bar\". Right-click the bar to lock or hide it.");

        ImGui.Spacing();
        var onlyChosen = Config.QuickBarOnlyChosen ? 1 : 0;
        if (ImGui.RadioButton("Offer every Glamourer design", ref onlyChosen, 0))
        {
            Config.QuickBarOnlyChosen = false;
            Config.Save();
        }
        if (ImGui.RadioButton("Offer only the designs I pick", ref onlyChosen, 1))
        {
            Config.QuickBarOnlyChosen = true;
            Config.Save();
        }
        if (!Config.QuickBarOnlyChosen) return;

        var designs = plugin.Glamourer.Designs();
        if (designs.Count == 0)
        {
            Colored(Warn, plugin.Glamourer.Available ? "No designs in Glamourer yet." : "Glamourer isn't running, so the list can't be shown.");
            return;
        }

        // Picked designs that Glamourer no longer has.
        var missing = Config.QuickBarDesigns.Count(id => designs.All(d => d.Id != id));
        if (missing > 0)
        {
            Colored(Warn, $"{missing} picked design{(missing == 1 ? " is" : "s are")} no longer in Glamourer.");
            ImGui.SameLine();
            if (ImGui.SmallButton("Forget them"))
            {
                Config.QuickBarDesigns.RemoveAll(id => designs.All(d => d.Id != id));
                Config.Save();
            }
        }

        ImGui.Spacing();
        ImGui.SetNextItemWidth(260);
        ImGui.InputTextWithHint("##barFilter", "Search designs or folders...", ref barFilter, 64);
        var shown = designs.Where(d => barFilter.Length == 0 || d.Path.Contains(barFilter, StringComparison.CurrentCultureIgnoreCase)).ToList();
        ImGui.SameLine();
        if (ImGui.Button("Pick all shown"))
        {
            foreach (var d in shown)
                if (!Config.QuickBarDesigns.Contains(d.Id)) Config.QuickBarDesigns.Add(d.Id);
            Config.Save();
        }
        ImGui.SameLine();
        if (ImGui.Button("Unpick all shown"))
        {
            Config.QuickBarDesigns.RemoveAll(id => shown.Any(d => d.Id == id));
            Config.Save();
        }
        var glamourerPicks = designs.Where(d => d.InGlamourerQuickBar).ToList();
        if (glamourerPicks.Count > 0)
        {
            ImGui.SameLine();
            if (ImGui.Button("Add Glamourer's picks"))
            {
                foreach (var d in glamourerPicks)
                    if (!Config.QuickBarDesigns.Contains(d.Id)) Config.QuickBarDesigns.Add(d.Id);
                Config.Save();
            }
            if (ImGui.IsItemHovered()) Tip($"Pick the {glamourerPicks.Count} design{(glamourerPicks.Count == 1 ? "" : "s")} marked \"show in quick design bar\" in Glamourer itself.");
        }
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Muted, $"{designs.Count(d => Config.QuickBarDesigns.Contains(d.Id))} of {designs.Count} picked");

        ImGui.BeginChild("##barDesigns", new Vector2(0, 0));
        foreach (var group in shown.GroupBy(d => Folder(d.Path)))
        {
            var ids = group.Select(d => d.Id).ToList();
            var picked = ids.Count(Config.QuickBarDesigns.Contains);
            ImGui.PushID(group.Key);

            // Folder checkbox: ticked = all picked; ticking picks the whole folder, unticking clears it.
            var all = picked == ids.Count;
            if (picked > 0 && !all) ImGui.PushStyleColor(ImGuiCol.CheckMark, Muted);
            var folderOn = picked > 0;
            if (ImGui.Checkbox("##folder", ref folderOn))
            {
                if (all) Config.QuickBarDesigns.RemoveAll(ids.Contains);
                else foreach (var id in ids) if (!Config.QuickBarDesigns.Contains(id)) Config.QuickBarDesigns.Add(id);
                Config.Save();
            }
            if (picked > 0 && !all) ImGui.PopStyleColor();
            if (ImGui.IsItemHovered()) Tip(all ? "Unpick everything in this folder." : "Pick everything in this folder.");
            ImGui.SameLine();
            var open = ImGui.TreeNodeEx($"{(group.Key.Length == 0 ? "(no folder)" : group.Key)}  ({picked}/{ids.Count})###tree",
                barFilter.Length > 0 ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None);
            if (open)
            {
                foreach (var d in group)
                {
                    var on = Config.QuickBarDesigns.Contains(d.Id);
                    if (ImGui.Checkbox($"{d.Name}##{d.Id}", ref on))
                    {
                        if (on) Config.QuickBarDesigns.Add(d.Id); else Config.QuickBarDesigns.Remove(d.Id);
                        Config.Save();
                    }
                }
                ImGui.TreePop();
            }
            ImGui.PopID();
        }
        ImGui.EndChild();
    }

    /// <summary>Glamourer folder part of a design path ("Beach/W25 - Maro" -> "Beach").</summary>
    private static string Folder(string path)
    {
        var i = path.LastIndexOf('/');
        return i < 0 ? string.Empty : path[..i];
    }

    // ---- Areas ---------------------------------------------------------------------------------

    private DrawnArea? NewAreaHere(GameSnapshot snap)
    {
        if (MapGeometry.For(snap.MapId) == null) return null;
        var area = new DrawnArea
        {
            Name = $"{GameInfo.PlaceName(snap.Territory)} area {Config.Areas.Count(a => a.Territory == snap.Territory) + 1}",
            Territory = snap.Territory,
            MapId = snap.MapId,
        };
        Config.Areas.Add(area);
        Config.Save();
        plugin.AreaEditor.Edit(area);
        return area;
    }

    private void DrawAreas()
    {
        Title("Drawn areas");
        Note("Draw part of a zone on its map, like just the beach and docks of Costa del Sol, then use it in a rule with \"Drawn area\". (For places the game already names on its map, like Costa del Sol, use \"At landmark\" instead; no drawing needed.) Height is ignored: the shape covers everything above and below it.");
        ImGui.Spacing();

        var snap = plugin.Engine.Last;
        var canDraw = snap != null && MapGeometry.For(snap.MapId) != null;
        if (!canDraw) ImGui.BeginDisabled();
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Plus, "Draw a new area here") && snap != null)
            NewAreaHere(snap);
        if (!canDraw) ImGui.EndDisabled();
        if (snap != null)
        {
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Muted, canDraw ? $"on the map of {MapGeometry.For(snap.MapId)!.Value.Name}" : "This place has no map to draw on.");
        }

        ImGui.Spacing();
        DrawnArea? remove = null;
        foreach (var a in Config.Areas.OrderBy(a => GameInfo.PlaceName(a.Territory)).ThenBy(a => a.Name))
        {
            ImGui.PushID(a.Id.ToString());
            if (ImGuiComponents.IconButton("edit", FontAwesomeIcon.Pen)) plugin.AreaEditor.Edit(a);
            if (ImGui.IsItemHovered()) Tip("Open the map and edit this area.");
            ImGui.SameLine();
            if (ImGuiComponents.IconButton("del", FontAwesomeIcon.Trash) && ImGui.GetIO().KeyCtrl) remove = a;
            if (ImGui.IsItemHovered()) Tip("Hold Ctrl and click to delete this area. Rules using it stop matching it.");
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(a.Name);
            ImGui.SameLine();
            ImGui.TextColored(Muted, $"{GameInfo.PlaceName(a.Territory)}, {a.Points.Count} corners");
            if (snap != null && snap.Territory == a.Territory && a.Contains(snap.Position))
            {
                ImGui.SameLine();
                ImGui.TextColored(Good, "you're inside");
            }
            else if (!a.IsUsable)
            {
                ImGui.SameLine();
                ImGui.TextColored(Warn, "needs at least 3 corners");
            }
            var users = Config.Rules.Count(r => r.AllSets().Any(set => set.Areas.Contains(a.Id)));
            if (users > 0)
            {
                ImGui.SameLine();
                ImGui.TextColored(Muted, $"(used by {users} rule{(users == 1 ? "" : "s")})");
            }
            ImGui.PopID();
        }
        if (remove != null)
        {
            Config.Areas.Remove(remove);
            foreach (var r in Config.Rules)
            {
                foreach (var set in r.AllSets()) set.Areas.Remove(remove.Id);
            }
            Config.Save();
        }
    }

    // ---- Homes ---------------------------------------------------------------------------------

    private void DrawHomes()
    {
        Title("Homes");
        Note("Your own homes are covered by \"Any of my own homes\" and your FC's house by \"My Free Company's house\". Save other places here (a friend's house, a venue, a second apartment) to use them in rules.");
        ImGui.Spacing();

        var here = GameInfo.CurrentHouse();
        if (here is { } h)
        {
            var saved = Config.SavedHomes.FirstOrDefault(s => GameInfo.SameHome(s.HouseId, h));
            ImGui.TextUnformatted($"You're in: {GameInfo.HouseName(h)}{(GameInfo.IsOwnedByMe(h) ? " (yours)" : "")}");
            if (saved == null && ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Plus, "Save this place"))
            {
                Config.SavedHomes.Add(new SavedHome { HouseId = h.Id, Label = GameInfo.HouseName(h) });
                Config.Save();
            }
            else if (saved != null) Colored(Good, $"Saved as \"{saved.Label}\".");
        }
        else Note("Go inside a house or apartment to save it.");

        ImGui.Spacing();
        SavedHome? remove = null;
        foreach (var s in Config.SavedHomes)
        {
            ImGui.PushID(s.HouseId.ToString());
            var label = s.Label;
            ImGui.SetNextItemWidth(260);
            if (ImGui.InputText("##label", ref label, 64)) s.Label = label;
            if (ImGui.IsItemDeactivatedAfterEdit()) Config.Save();
            ImGui.SameLine();
            ImGui.TextColored(Muted, GameInfo.HouseName((FFXIVClientStructs.FFXIV.Client.Game.HouseId)s.HouseId));
            ImGui.SameLine();
            if (ImGuiComponents.IconButton("del", FontAwesomeIcon.Trash) && ImGui.GetIO().KeyCtrl) remove = s;
            if (ImGui.IsItemHovered()) Tip("Hold Ctrl and click to forget this place. Rules using it stop matching it.");
            ImGui.PopID();
        }
        if (remove != null)
        {
            Config.SavedHomes.Remove(remove);
            foreach (var r in Config.Rules)
            {
                foreach (var set in r.AllSets()) set.Homes.Remove(remove.HouseId);
            }
            Config.Save();
        }
    }

    // ---- Right now -----------------------------------------------------------------------------

    private void DrawNow()
    {
        Title("Right now");
        var e = plugin.Engine;
        var s = e.Last;
        if (s == null)
        {
            Note("Log in to see what the plugin sees.");
            return;
        }
        Line("Zone", GameInfo.PlaceName(s.Territory));
        var placeParts = new[] { s.AreaPlace, s.SubAreaPlace }.Where(id => id != 0).Select(GameInfo.PlaceNameText).ToList();
        if (placeParts.Count > 0) Line("Landmark", string.Join(" > ", placeParts));
        if (MapGeometry.For(s.MapId) is { } g)
        {
            var c = g.WorldToMapCoords(s.Position);
            Line("Map position", $"X: {c.X:0.0}  Y: {c.Y:0.0}");
        }
        var insideAreas = Config.Areas.Where(a => a.Territory == s.Territory && a.Contains(s.Position)).Select(a => a.Name).ToList();
        if (insideAreas.Count > 0) Line("Drawn areas", string.Join(", ", insideAreas));
        Line("Home", s.House is { } h ? GameInfo.HouseName(h) + (s.HouseIsMine ? " (yours)" : "") + (s.HouseIsMyFc ? " (your FC's house)" : "") : "not inside a house");
        Line("Weather", s.Weather == 0 ? "none" : GameInfo.WeatherName(s.Weather));
        Line("Eorzea time", $"{s.EorzeaHour}:00 ({s.Time})");
        Line("Job", GameInfo.JobName(s.Job));
        Line("Doing", s.Activities.Count == 0 ? "nothing special" : string.Join(", ", s.Activities.Select(GameInfo.ActivityName)));
        ImGui.Spacing();
        Line("Winning rule", e.Winning != null ? $"#{Config.Rules.IndexOf(e.Winning) + 1}: {e.Winning.DesignName}" : "none");
        Line("Wants", e.Wanted.ToString());
        if (Config.ManualDesign != Guid.Empty)
            Line("Quick bar", $"{plugin.Glamourer.Find(Config.ManualDesign)?.Name ?? Config.ManualDesignName} (used when no rule fits)");
        Line("Last put on", e.Current?.ToString() ?? "nothing yet");
        Line("Change scene", plugin.Director.Status);
        if (plugin.Director.LastNote != null) Line("Last change", plugin.Director.LastNote);
        if (plugin.Glamourer.LastError != null) Colored(Warn, plugin.Glamourer.LastError);
        ImGui.Spacing();
        var twirl = GameInfo.TwirlEmote;
        Line("/twirl", twirl == 0 ? "not found" : GameInfo.KnowsEmote(twirl) ? $"known (emote {twirl})" : $"not learned (emote {twirl})");
        var me = GameInfo.MeEmote;
        Line("/me", me == 0 ? "not found" : $"emote {me}");
        Line("Emote playing", GameInfo.CurrentEmote() is var cur and > 0 ? $"{GameInfo.EmoteName(cur)} ({cur})" : "none");
        if (!Config.Enabled) Colored(Warn, "Rules are off (top of the window).");
        else if (e.PausedForDuty) Colored(Warn, "Paused: you're in a duty (\"Pause in duties\" at the top).");
        else if (e.HeldForCombat) Colored(Warn, "Holding your outfit: you're in combat (\"Hold in combat\" at the top).");
    }

    // ---- Small helpers -------------------------------------------------------------------------

    private void Check(string label, bool value, Action<bool> set, string tip)
    {
        if (ImGui.Checkbox(label, ref value))
        {
            set(value);
            Config.Save();
        }
        if (ImGui.IsItemHovered()) Tip(tip);
    }

    private void Slider(string label, float value, float min, float max, string format, Action<float> set, string tip)
    {
        ImGui.SetNextItemWidth(200);
        if (ImGui.SliderFloat(label, ref value, min, max, format)) set(value);
        if (ImGui.IsItemDeactivatedAfterEdit()) Config.Save();
        if (ImGui.IsItemHovered()) Tip(tip + " Ctrl+click to type.");
    }

    private static void Title(string text)
    {
        ImGui.SetWindowFontScale(1.15f);
        ImGui.TextWrapped(text);
        ImGui.SetWindowFontScale(1f);
    }

    private static void Heading(string text) => Colored(Accent, text);

    private static void Line(string label, string value)
    {
        ImGui.TextUnformatted(label + ":");
        ImGui.SameLine(130);
        ImGui.TextWrapped(value);
    }

    private static void Note(string text) => Colored(Muted, text);

    private static void Tip(string text)
    {
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private static void Colored(Vector4 color, string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }
}
