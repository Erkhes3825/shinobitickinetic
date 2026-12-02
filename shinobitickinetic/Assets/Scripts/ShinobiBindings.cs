using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The one list of player controls that can be rebound, and the place their display labels
/// come from.
///
/// Every action in the game is built in code, so before this the keys were fixed and the
/// prompts were hand-written strings. Scripts register their action here; the options
/// screen lists the entries and runs an interactive rebind. Overrides are stored as the
/// Input System's own JSON per action, so a player's keys survive a restart.
/// </summary>
public static class ShinobiBindings
{
    public sealed class Entry
    {
        public string Id;
        public string Label;
        public InputAction Action;
        public int Index;        // Keyboard/mouse binding that a rebind replaces
        public int PadIndex;     // Gamepad binding shown when a pad is in hand (-1 = none)
    }

    const string PrefPrefix = "shinobi.bind.";

    static readonly List<Entry> entries = new List<Entry>();
    static InputActionRebindingExtensions.RebindingOperation operation;
    static int version;

    /// <summary>Bumped whenever a binding changes, so cached labels can be refreshed.</summary>
    public static int Version => version;

    public static IReadOnlyList<Entry> All => entries;

    public static bool IsRebinding => operation != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        entries.Clear();
        operation = null;
        version++;
    }

    /// <summary>Register an action for display and rebinding. Safe to call on every scene load.</summary>
    public static void Register(string id, string label, InputAction action, int index = 0, int padIndex = -1)
    {
        if (string.IsNullOrEmpty(id) || action == null) return;

        // A scene reload builds new actions: replace the stale entry instead of keeping it.
        entries.RemoveAll(e => e.Id == id);

        string saved = PlayerPrefs.GetString(PrefPrefix + id, string.Empty);
        if (!string.IsNullOrEmpty(saved))
        {
            try
            {
                action.LoadBindingOverridesFromJson(saved);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Bindings] Could not restore '{id}': {e.Message}");
            }
        }

        entries.Add(new Entry { Id = id, Label = label, Action = action, Index = index, PadIndex = padIndex });
        version++;
    }

    public static Entry Find(string id)
    {
        for (int i = 0; i < entries.Count; i++)
            if (entries[i].Id == id) return entries[i];

        return null;
    }

    /// <summary>The label for the device in the player's hands ("SHIFT", "RB", ...).</summary>
    public static string Key(string id)
    {
        Entry entry = Find(id);
        if (entry == null) return "?";

        int index = ShinobiInputDevice.UsingGamepad && entry.PadIndex >= 0 ? entry.PadIndex : entry.Index;
        string raw = entry.Action.GetBindingDisplayString(index, InputBinding.DisplayStringOptions.DontIncludeInteractions);
        return Shorten(raw);
    }

    /// <summary>The device-specific label of a raw binding index, for the controls page.</summary>
    public static string Key(Entry entry)
    {
        int index = ShinobiInputDevice.UsingGamepad && entry.PadIndex >= 0 ? entry.PadIndex : entry.Index;
        string raw = entry.Action.GetBindingDisplayString(index, InputBinding.DisplayStringOptions.DontIncludeInteractions);
        return Shorten(raw);
    }

    /// <summary>Start listening for the player's next key or button on this entry.</summary>
    public static void Rebind(Entry entry, System.Action onDone = null)
    {
        Cancel();
        if (entry == null || entry.Action == null) return;

        entry.Action.Disable();
        operation = entry.Action.PerformInteractiveRebinding(entry.Index)
            .WithCancelingThrough("<Keyboard>/escape")
            .WithControlsExcluding("<Mouse>/position")
            .WithControlsExcluding("<Mouse>/delta")
            .OnMatchWaitForAnother(0.15f)
            .OnComplete(op => Finish(entry, true, onDone))
            .OnCancel(op => Finish(entry, false, onDone))
            .Start();
    }

    public static void Cancel()
    {
        if (operation == null) return;
        operation.Cancel();   // Runs OnCancel, which disposes and re-enables the action
    }

    static void Finish(Entry entry, bool store, System.Action onDone)
    {
        if (store)
        {
            PlayerPrefs.SetString(PrefPrefix + entry.Id, entry.Action.SaveBindingOverridesAsJson());
            PlayerPrefs.Save();
        }

        operation?.Dispose();
        operation = null;

        entry.Action.Enable();
        version++;
        onDone?.Invoke();
    }

    /// <summary>Put one action back to the bindings it was shipped with.</summary>
    public static void ResetEntry(Entry entry)
    {
        if (entry == null || entry.Action == null) return;

        entry.Action.RemoveAllBindingOverrides();
        PlayerPrefs.DeleteKey(PrefPrefix + entry.Id);
        PlayerPrefs.Save();
        version++;
    }

    public static void ResetAll()
    {
        for (int i = 0; i < entries.Count; i++)
            ResetEntry(entries[i]);
    }

    // Long Input System names do not fit a keycap or the controls line.
    static string Shorten(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "?";

        string text = raw.Trim();
        switch (text)
        {
            case "Left Shift": return "SHIFT";
            case "Right Shift": return "R-SHIFT";
            case "Left Ctrl": return "CTRL";
            case "Left Alt": return "ALT";
            case "Space": return "SPACE";
            case "Left Mouse Button": return "LMB";
            case "Right Mouse Button": return "RMB";
            case "Middle Mouse Button": return "MMB";
            case "Right Shoulder": return "RB";
            case "Left Shoulder": return "LB";
            case "Right Trigger": return "RT";
            case "Left Trigger": return "LT";
            case "Right Stick": return "R3";
            case "Left Stick": return "L3";
            case "D-Pad/Up": return "D-UP";
            case "D-Pad/Down": return "D-DOWN";
            case "D-Pad/Left": return "D-LEFT";
            case "D-Pad/Right": return "D-RIGHT";
            case "Button South": return "A";
            case "Button East": return "B";
            case "Button West": return "X";
            case "Button North": return "Y";
            case "Start": return "START";
        }

        return text.ToUpperInvariant();
    }
}
