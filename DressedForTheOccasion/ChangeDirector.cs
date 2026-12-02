using System;
using System.Text;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace DressedForTheOccasion;

/// <summary>What the character should be wearing.</summary>
public readonly record struct Outfit(OutfitKind Kind, Guid Design, string Name)
{
    public static readonly Outfit Nothing = new(OutfitKind.LeaveAsIs, Guid.Empty, string.Empty);
    public static readonly Outfit Revert = new(OutfitKind.Revert, Guid.Empty, "Glamourer's default");
    public static Outfit Wear(Guid design, string name) => new(OutfitKind.Design, design, name);
    public override string ToString() => Kind switch
    {
        OutfitKind.Design => Name.Length > 0 ? Name : Design.ToString(),
        OutfitKind.Revert => Name,
        _ => "(leave as is)",
    };
}

public enum OutfitKind { LeaveAsIs, Revert, Design }

/// <summary>
/// Puts an outfit on, either straight away or as a little scene:
/// /twirl (new outfit goes on half-way round) then /examineself; or, without /twirl,
/// /me (point to yourself), the swap, then /examineself. An optional /em line can go first.
/// </summary>
public sealed unsafe class ChangeDirector
{
    private enum Phase { Idle, EmoteStarting, EmotePlaying, WaitingToExamine }

    private readonly Plugin plugin;
    private Phase phase = Phase.Idle;
    private DateTime phaseStart;
    private DateTime examineAt;
    private Outfit target;
    private bool swapped;
    private DateTime lastShown = DateTime.MinValue;   // when the last shown change finished

    // A change that came in while the character was moving: played once they stand still.
    private Outfit? waiting;
    private string waitingWhy = string.Empty;
    private bool waitingTry;
    private DateTime waitingSince;
    private DateTime stillSince = DateTime.MaxValue;

    // The emote carrying the change (/twirl, or /me when /twirl isn't known).
    private ushort sceneEmote;
    private string sceneName = string.Empty;
    private float sceneSwapAt;
    private float sceneLength;

    public string Status { get; private set; } = "Waiting";
    public string? LastNote { get; private set; }
    public bool Running => phase != Phase.Idle || waiting != null;

    private Configuration Config => plugin.Configuration;

    public ChangeDirector(Plugin plugin) => this.plugin = plugin;

    /// <summary>Change into <paramref name="outfit"/>. <paramref name="quiet"/> = just swap, no emotes.</summary>
    public void Request(Outfit outfit, bool quiet, string why, bool tryingOut = false)
    {
        if (outfit.Kind == OutfitKind.LeaveAsIs) return;

        // Mid-scene and the outfit hasn't gone on yet: just put the newest choice on at the swap point.
        if (phase is Phase.EmoteStarting or Phase.EmotePlaying && !swapped)
        {
            target = outfit;
            Note($"Changed my mind mid-{sceneName}: {outfit} ({why})");
            return;
        }

        var now = DateTime.UtcNow;
        waiting = null;
        string? reason = null;
        if (quiet) reason = "quiet change";
        else if (!Config.PlayChange && !tryingOut) reason = "change scene turned off";
        else if (!tryingOut && Config.CooldownSeconds > 0 && (now - lastShown).TotalSeconds < Config.CooldownSeconds) reason = "too soon after the last change";
        else if (GameInfo.IsMoving())
        {
            if (Config.WaitForStill)
            {
                // Walking out of the water and so on: change once they stop, so the scene still plays.
                Stop();
                waiting = outfit;
                waitingWhy = why;
                waitingTry = tryingOut;
                waitingSince = now;
                stillSince = DateTime.MaxValue;
                Status = "Waiting for you to stand still";
                Note($"{outfit}: waiting for you to stand still ({why})");
                return;
            }
            reason = "moving";
        }
        else if (!CanEmote(GameInfo.ExamineSelfEmote)) reason = "can't emote right now";

        if (reason != null)
        {
            Stop();
            PutOn(outfit);
            Note($"{outfit}: swapped quietly ({reason}; {why})");
            return;
        }

        target = outfit;
        swapped = false;

        if (Config.PostChangeLine) SendEm(Config.ChangeLine);

        var twirl = GameInfo.TwirlEmote;
        if (Config.UseTwirl && GameInfo.KnowsEmote(twirl) && StartScene(twirl, "/twirl", Config.SwapAtSeconds, Config.TwirlSeconds))
        {
            Note($"{outfit}: twirling ({why})");
            return;
        }

        var me = GameInfo.MeEmote;
        if (Config.UseMe && StartScene(me, "/me", Config.MeSwapAtSeconds, Config.MeSeconds))
        {
            Note($"{outfit}: /me ({why})");
            return;
        }

        // Neither emote: swap, then look yourself over.
        PutOn(outfit);
        examineAt = now.AddSeconds(0.8);
        Begin(Phase.WaitingToExamine, "About to /examineself");
        Note($"{outfit}: swapped, then /examineself ({why})");
    }

    private bool StartScene(ushort emote, string name, float swapAt, float length)
    {
        if (!CanEmote(emote) || !PlayEmote(emote)) return false;
        sceneEmote = emote;
        sceneName = name;
        sceneSwapAt = swapAt;
        sceneLength = Math.Max(length, swapAt);
        Begin(Phase.EmoteStarting, $"Starting {name}");
        return true;
    }

    public void Tick()
    {
        var now = DateTime.UtcNow;
        var elapsed = (now - phaseStart).TotalSeconds;

        if (waiting is { } w)
        {
            if (GameInfo.IsMoving())
            {
                stillSince = DateTime.MaxValue;
                if ((now - waitingSince).TotalSeconds > Config.MaxWaitSeconds)
                {
                    waiting = null;
                    Stop();
                    PutOn(w);
                    Note($"{w}: still moving after {Config.MaxWaitSeconds:0} s, swapped quietly ({waitingWhy})");
                }
            }
            else
            {
                if (stillSince == DateTime.MaxValue) stillSince = now;
                if ((now - stillSince).TotalSeconds >= 0.4)
                {
                    waiting = null;
                    Request(w, quiet: false, waitingWhy + ", after you stopped", waitingTry);
                }
            }
            return;
        }

        switch (phase)
        {
            case Phase.EmoteStarting:
                if (GameInfo.CurrentEmote() == sceneEmote)
                {
                    Begin(Phase.EmotePlaying, $"Playing {sceneName}");
                }
                else if (elapsed > 1.5)
                {
                    // The game never started it (or cancelled it straight away): don't keep them waiting.
                    PutOn(target);
                    Note($"{target}: {sceneName} didn't start, swapped straight away");
                    Stop();
                }
                break;

            case Phase.EmotePlaying:
                if (!swapped && elapsed >= sceneSwapAt)
                {
                    PutOn(target);
                    Status = $"Playing {sceneName} (new outfit on)";
                }
                var stillPlaying = GameInfo.CurrentEmote() == sceneEmote;
                if (!stillPlaying && elapsed > 0.3)
                {
                    if (!swapped)
                    {
                        // Interrupted (moved, got attacked...): put the outfit on now and skip the rest.
                        PutOn(target);
                        Note($"{target}: {sceneName} was interrupted, swapped straight away");
                        Stop();
                    }
                    else
                    {
                        examineAt = now.AddSeconds(0.3);
                        Begin(Phase.WaitingToExamine, "About to /examineself");
                    }
                }
                else if (elapsed >= sceneLength)
                {
                    if (!swapped) PutOn(target);
                    examineAt = now.AddSeconds(0.2);
                    Begin(Phase.WaitingToExamine, "About to /examineself");
                }
                break;

            case Phase.WaitingToExamine:
                if (now < examineAt) break;
                var examine = GameInfo.ExamineSelfEmote;
                if (Config.PlayExamineSelf && !GameInfo.IsMoving() && CanEmote(examine))
                    PlayEmote(examine);
                Stop();
                break;
        }
    }

    public void Stop()
    {
        if (phase != Phase.Idle) lastShown = DateTime.UtcNow;
        phase = Phase.Idle;
        Status = "Waiting";
    }

    /// <summary>Loading screen, turning rules off: drop any scene, but put a waiting outfit on right away.</summary>
    public void Interrupt()
    {
        if (waiting is { } w)
        {
            waiting = null;
            PutOn(w);
            Note($"{w}: swapped during the loading screen ({waitingWhy})");
        }
        if (phase is Phase.EmoteStarting or Phase.EmotePlaying && !swapped) PutOn(target);
        Stop();
    }

    /// <summary>Forget everything without changing clothes (logging out).</summary>
    public void Reset()
    {
        waiting = null;
        phase = Phase.Idle;
        Status = "Waiting";
    }

    private void Begin(Phase p, string status)
    {
        phase = p;
        phaseStart = DateTime.UtcNow;
        Status = status;
    }

    private void PutOn(Outfit outfit)
    {
        swapped = true;
        var ok = outfit.Kind switch
        {
            OutfitKind.Design => plugin.Glamourer.Apply(outfit.Design),
            OutfitKind.Revert => plugin.Glamourer.Revert(),
            _ => true,
        };
        if (!ok) Note($"Couldn't put on {outfit}: {plugin.Glamourer.LastError}");
    }

    private void Note(string text)
    {
        LastNote = $"{DateTime.Now:HH:mm:ss}  {text}";
        Plugin.Log.Debug(text);
    }

    // ---- Game calls --------------------------------------------------------------------------

    private static bool CanEmote(ushort id)
    {
        if (id == 0) return false;
        var em = EmoteManager.Instance();
        return em != null && em->CanExecuteEmote(id);
    }

    /// <summary>Plays an emote with no chat message (same as "/emote motion").</summary>
    private static bool PlayEmote(ushort id)
    {
        var em = EmoteManager.Instance();
        if (em == null || id == 0) return false;
        var option = new EmoteController.PlayEmoteOption
        {
            TargetId = 0xE0000000, // no target, so the emote isn't aimed at whoever is selected
        };
        option.DisableLogMessage = true;
        return em->ExecuteEmote(id, &option);
    }

    /// <summary>Sends "/em text" through the chat box, like the player typing it.</summary>
    private static void SendEm(string text)
    {
        var clean = Sanitize(text);
        if (clean.Length == 0) return;
        var ui = UIModule.Instance();
        if (ui == null) return;
        var line = Utf8String.FromString("/em " + clean);
        try
        {
            ui->ProcessChatBoxEntry(line);
        }
        finally
        {
            line->Dtor(true);
        }
    }

    /// <summary>One line, printable characters only, short enough for the chat box.</summary>
    public static string Sanitize(string text)
    {
        var sb = new StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsControl(ch)) continue;
            sb.Append(ch);
        }
        var s = sb.ToString().Trim();
        return Encoding.UTF8.GetByteCount(s) > 400 ? s[..Math.Min(s.Length, 200)] : s;
    }
}
