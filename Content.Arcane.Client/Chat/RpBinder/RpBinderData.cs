using System.Globalization;
using System.Linq;
using System.Text;
using Content.Shared.Chat;
using Robust.Client.Input;

namespace Content.Arcane.Client.Chat.RpBinder;

/// <summary>
/// Versioned client profile library persisted in the user data directory.
/// </summary>
[DataDefinition]
internal sealed partial class RpBinderData
{
    public const int MaxProfiles = 8;
    public const int MaxFolders = 32;
    public const int MaxDepth = 5;
    public const int MaxDepartments = 64;
    public const int MaxEntries = 48;
    public const int MaxName = 48;

    /// <summary>
    /// Schema version of the local profile file. Only version 1 is supported.
    /// </summary>
    [DataField]
    public int Version = 1;

    /// <summary>
    /// Zero-based index of the selected profile in <see cref="Profiles"/>.
    /// </summary>
    [DataField]
    public int Active;

    /// <summary>
    /// Uses the saved tab selection in later rounds instead of the current role defaults.
    /// </summary>
    [DataField]
    public bool RememberDepartments;

    /// <summary>
    /// Explicit visible department IDs. Null restores the defaults for the current game state.
    /// </summary>
    [DataField]
    public List<string>? VisibleDepartments;

    /// <summary>
    /// Ordered collection of named libraries; at least one profile is required.
    /// </summary>
    [DataField]
    public List<RpProfile> Profiles = new() { new() };

    public RpProfile Current => Profiles[Active];

    /// <summary>
    /// Validates library structure; local storage may retain old script text for repair in the editor.
    /// </summary>
    public bool IsValid(bool retainLegacyScripts = false)
    {
        if (Version != 1 || Profiles is not { Count: > 0 and <= MaxProfiles } || Active < 0 || Active >= Profiles.Count)
            return false;

        if (VisibleDepartments is { } visible &&
            (visible.Count > MaxDepartments || visible.Distinct(StringComparer.Ordinal).Count() != visible.Count ||
                visible.Any(id => id == null || !ValidText(id, 96))))
            return false;

        foreach (var profile in Profiles)
        {
            if (profile == null || profile.Name == null || !ValidText(profile.Name, MaxName)
                || profile.Folders is not { Count: <= MaxFolders } || profile.Entries is not { Count: <= MaxEntries })
                return false;

            if (profile.Folders.Any(f => f == null || string.IsNullOrWhiteSpace(f.Name) || !ValidText(f.Name, MaxName)
                    || !RpIcon.IsValid(f.Icon) || (f.Department is { } dept &&
                        (string.IsNullOrWhiteSpace(dept) || !ValidText(dept, 96)))))
                return false;

            for (var i = 0; i < profile.Folders.Count; i++)
                if (profile.FolderDepth(i) < 0)
                    return false;

            var chords = new Dictionary<RpChord, HashSet<string?>>();
            foreach (var entry in profile.Entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Name) || !ValidText(entry.Name, MaxName)
                    || entry.Folder < -1 || entry.Folder >= profile.Folders.Count || !RpIcon.IsValid(entry.Icon)
                    || (entry.Emote != null && (string.IsNullOrWhiteSpace(entry.Emote) || !ValidText(entry.Emote, 128)))
                    || (entry.Chord is { IsValid: false })
                    || (entry.Department is { } dept && (string.IsNullOrWhiteSpace(dept) || !ValidText(dept, 96)))
                    || !RpScript.ValidDelay(entry.Delay) || entry.Script is not { Length: <= RpScript.MaxScript }
                    || (entry.Emote == null ? !RpScript.TryParse(entry.Script, entry.Delay, out _, retainLegacyText: retainLegacyScripts) : entry.Script.Length != 0))
                    return false;

                if (entry.Chord is not { } chord)
                    continue;

                if (!chords.TryGetValue(chord, out var scopes))
                    chords.Add(chord, scopes = []);

                if (scopes.Any(scope => RpEntry.ScopesOverlap(scope, entry.Department)))
                    return false;

                scopes.Add(entry.Department);
            }
        }

        return true;
    }

    public static bool ValidText(string text, int limit) => text.Length <= limit && !text.Any(char.IsControl);
}

/// <summary>
/// Named collection of RP folders and entries.
/// </summary>
[DataDefinition]
internal sealed partial class RpProfile
{
    /// <summary>
    /// Player-facing label. An empty name displays the localized default profile name.
    /// </summary>
    [DataField]
    public string Name = string.Empty;

    /// <summary>
    /// Indexed folder tree. Both folders and entries refer to positions in this list.
    /// </summary>
    [DataField]
    public List<RpFolder> Folders = [];

    /// <summary>
    /// Saved actions that can be shown on the wheel or assigned to shortcuts.
    /// </summary>
    [DataField]
    public List<RpEntry> Entries = [];

    /// <summary>
    /// Returns -1 for a bad reference, a cycle, or nesting beyond the display budget.
    /// </summary>
    public int FolderDepth(int index)
    {
        var depth = 0;
        while (index != -1)
        {
            if (index < 0 || index >= Folders.Count || ++depth > RpBinderData.MaxDepth)
                return -1;

            index = Folders[index].Parent;
        }

        return depth;
    }

    public bool ContainsFolder(int child, int ancestor)
    {
        for (var i = 0; i < RpBinderData.MaxDepth && child >= 0 && child < Folders.Count; i++)
        {
            if (child == ancestor)
                return true;
            child = Folders[child].Parent;
        }

        return false;
    }

    public bool FolderVisible(int index, string? department) =>
        Folders[index].Department == department ||
        Entries.Any(entry => entry.Department == department && ContainsFolder(entry.Folder, index)) ||
        Folders.Where((folder, i) => i != index && folder.Department == department)
            .Any(folder => ContainsFolder(folder.Parent, index));
}

/// <summary>
/// A container in the wheel and editor hierarchy.
/// </summary>
[DataDefinition]
internal sealed partial class RpFolder
{
    /// <summary>
    /// Zero-based parent folder index, or -1 at the root.
    /// </summary>
    [DataField]
    public int Parent = -1;

    /// <summary>
    /// Department ID for the folder itself, or null for General. Descendants can also make it visible.
    /// </summary>
    [DataField]
    public string? Department;

    /// <summary>
    /// Player-facing folder label shown in the editor and wheel.
    /// </summary>
    [DataField]
    public string Name = string.Empty;

    /// <summary>
    /// Optional wheel icon. A missing value uses the standard folder icon.
    /// </summary>
    [DataField]
    public RpIcon? Icon;
}

/// <summary>
/// A native emote or a timed local-chat sequence available from the wheel.
/// </summary>
[DataDefinition]
internal sealed partial class RpEntry
{
    /// <summary>
    /// Player-facing action label used in the tree and wheel.
    /// </summary>
    [DataField]
    public string Name = string.Empty;

    /// <summary>
    /// Multiline local-chat input. Must be empty when a native emote is selected.
    /// </summary>
    [DataField]
    public string Script = string.Empty;

    /// <summary>
    /// Default delay in seconds between script lines unless a line specifies its own pause.
    /// </summary>
    [DataField]
    public float Delay = 1.5f;

    /// <summary>
    /// Native emote prototype ID, or null when the entry uses a script.
    /// </summary>
    [DataField]
    public string? Emote;

    /// <summary>
    /// Zero-based folder index, or -1 for a root-level entry.
    /// </summary>
    [DataField]
    public int Folder = -1;

    /// <summary>
    /// Optional override for the entry icon; native emotes can use their prototype icon.
    /// </summary>
    [DataField]
    public RpIcon? Icon;

    /// <summary>
    /// Optional client-only keyboard shortcut.
    /// </summary>
    [DataField]
    public RpChord? Chord;

    /// <summary>
    /// Department ID that permits playback. Null is General, including older entries.
    /// </summary>
    [DataField]
    public string? Department;

    public bool IsAvailableIn(string? current) => Department == null || Department == current;

    public static bool ScopesOverlap(string? left, string? right) => left == null || right == null || left == right;
}

/// <summary>
/// Portable icon reference stored without a loaded texture or entity.
/// </summary>
[DataDefinition]
internal sealed partial record RpIcon
{
    /// <summary>
    /// Source type: entity, texture or rsi.
    /// </summary>
    [DataField]
    public string Kind = string.Empty;

    /// <summary>
    /// Entity prototype ID or resource path, according to the icon source.
    /// </summary>
    [DataField]
    public string Value = string.Empty;

    /// <summary>
    /// RSI state name. Required for an RSI and absent for other sources.
    /// </summary>
    [DataField]
    public string? State;

    public static bool IsValid(RpIcon? icon) => icon == null ||
        icon.Kind is "entity" or "texture" or "rsi" &&
        !string.IsNullOrWhiteSpace(icon.Value) && RpBinderData.ValidText(icon.Value, 256) &&
        (icon.Kind == "rsi" ? icon.State is { Length: > 0 } && RpBinderData.ValidText(icon.State, 96) : icon.State == null);
}

/// <summary>
/// Physical key and modifier combination used by the local Binder.
/// </summary>
[DataDefinition]
internal sealed partial record RpChord
{
    /// <summary>
    /// Primary key that triggers this shortcut.
    /// </summary>
    [DataField]
    public Keyboard.Key Key;

    /// <summary>
    /// Whether either Control key is required.
    /// </summary>
    [DataField]
    public bool Ctrl;

    /// <summary>
    /// Whether either Alt key is required.
    /// </summary>
    [DataField]
    public bool Alt;

    /// <summary>
    /// Whether either Shift key is required.
    /// </summary>
    [DataField]
    public bool Shift;

    public bool IsValid => Key is >= Keyboard.Key.A and <= Keyboard.Key.NumpadNum9
        or >= Keyboard.Key.F1 and <= Keyboard.Key.F24
        or >= Keyboard.Key.NumpadAdd and <= Keyboard.Key.NumpadDecimal;

    public (Keyboard.Key, Keyboard.Key, Keyboard.Key) Modifiers()
    {
        var mods = (Keyboard.Key.Unknown, Keyboard.Key.Unknown, Keyboard.Key.Unknown);
        var count = 0;
        if (Ctrl)
        {
            mods.Item1 = Keyboard.Key.Control;
            count++;
        }
        if (Alt)
        {
            if (count++ == 0)
                mods.Item1 = Keyboard.Key.Alt;
            else
                mods.Item2 = Keyboard.Key.Alt;
        }
        if (Shift)
        {
            if (count == 0)
                mods.Item1 = Keyboard.Key.Shift;
            else if (count == 1)
                mods.Item2 = Keyboard.Key.Shift;
            else
                mods.Item3 = Keyboard.Key.Shift;
        }

        return mods;
    }

    public bool Overlaps(RpChord other)
    {
        var (a, b, c) = other.Modifiers();
        return Overlaps(other.Key, a, b, c);
    }

    /// <summary>
    /// The input dispatcher can suppress a shorter chord when all of its keys are in a longer chord.
    /// </summary>
    public bool Overlaps(Keyboard.Key key, Keyboard.Key mod1, Keyboard.Key mod2, Keyboard.Key mod3)
    {
        var (a, b, c) = Modifiers();
        var own = (Key, a, b, c);
        var other = (key, mod1, mod2, mod3);
        return IsSubPattern(own, other) || IsSubPattern(other, own);

        static bool IsSubPattern(
            (Keyboard.Key Key, Keyboard.Key A, Keyboard.Key B, Keyboard.Key C) sub,
            (Keyboard.Key Key, Keyboard.Key A, Keyboard.Key B, Keyboard.Key C) full)
        {
            return Contains(full, sub.Key) && Contains(full, sub.A) &&
                   Contains(full, sub.B) && Contains(full, sub.C);
        }

        static bool Contains(
            (Keyboard.Key Key, Keyboard.Key A, Keyboard.Key B, Keyboard.Key C) chord, Keyboard.Key key)
            => key == Keyboard.Key.Unknown || key == chord.Key || key == chord.A || key == chord.B || key == chord.C;
    }

    public string Display(IInputManager input)
    {
        var (a, b, c) = Modifiers();
        return string.Join(" + ", new[] { a, b, c, Key }.Where(k => k != Keyboard.Key.Unknown).Select(input.GetKeyName));
    }
}

internal readonly record struct RpLine(bool Emote, string Text, float Pause);

internal static class RpScript
{
    public const int MaxScript = 2048;
    private const int MaxLines = 12;
    private const int MaxLineLength = 256;
    private const float MinDelay = 1.5f;
    private const float MaxDelay = 30f;

    public static bool ValidDelay(float value) => float.IsFinite(value) && value is >= MinDelay and <= MaxDelay;

    /// <summary>
    /// Parses bounded chat-only lines, treating pipes inside braces as alternatives, not timing.
    /// </summary>
    public static bool TryParse(string script, float delay, out List<RpLine> lines, Random? random = null,
        bool retainLegacyText = false)
    {
        lines = [];
        if (script.Length > MaxScript || !ValidDelay(delay))
            return false;

        foreach (var raw in script.Split('\n'))
        {
            var text = raw.Trim();
            if (text.Length == 0)
                continue;
            if (lines.Count >= MaxLines || text.Any(char.IsControl))
                return false;

            var isEmote = text[0] == '*';
            if (isEmote)
                text = text[1..].TrimStart();

            var output = new StringBuilder(text.Length);
            // Merge all possible beginnings as we go. This inspects each option once, without
            // expanding every combination, and behaves identically during editing and playback.
            var prefixes = Prefix.Leading;
            var lengths = default(LineLengths);
            var minimumContent = 0;
            var pause = delay;
            for (var i = 0; i < text.Length; i++)
            {
                switch (text[i])
                {
                    case '|':
                        if (!TryDelay(text[(i + 1)..].Trim(), out pause))
                            return false;
                        i = text.Length;
                        break;
                    case '{':
                        var end = text.IndexOf('}', i + 1);
                        if (end < 0)
                            return false;
                        var alternatives = text[(i + 1)..end].Split('|', StringSplitOptions.TrimEntries);
                        if (alternatives.Length is < 2 or > 12 ||
                            alternatives.Any(option => option.Length == 0 || option.Contains('{')))
                            return false;
                        var nextPrefixes = Prefix.None;
                        var nextLengths = default(LineLengths);
                        var minimumAlternative = 2;
                        foreach (var alternative in alternatives)
                        {
                            var branch = prefixes;
                            var alternativeLengths = lengths;
                            foreach (var character in alternative)
                            {
                                if ((branch & (Prefix.Leading | Prefix.AwaitingRadioKey)) != 0)
                                    branch = ExtendPrefix(branch, character);
                                alternativeLengths = alternativeLengths.Append(character, isEmote);
                            }
                            nextLengths = LineLengths.Max(nextLengths, alternativeLengths);
                            nextPrefixes |= branch;
                            if (alternative == "*")
                                minimumAlternative = 1;
                        }
                        prefixes = nextPrefixes;
                        lengths = nextLengths;
                        minimumContent = Math.Min(2, minimumContent + minimumAlternative);
                        // A deterministic sample for previews; every possible length is checked separately.
                        output.Append(random == null ? alternatives.MaxBy(option => option.Length) :
                            alternatives[random.Next(alternatives.Length)]);
                        i = end;
                        break;
                    case '}':
                        return false;
                    default:
                        var literal = text[i];
                        prefixes = ExtendPrefix(prefixes, literal);
                        lengths = lengths.Append(literal, isEmote);
                        if (!char.IsWhiteSpace(literal))
                            minimumContent = literal == '*' ? Math.Min(2, minimumContent + 1) : 2;
                        output.Append(literal);
                        break;
                }
            }

            if (!retainLegacyText && ((prefixes & Prefix.NonLocal) != 0 || minimumContent == 0 || isEmote && minimumContent == 1))
                return false;

            var message = output.ToString().Trim();
            // The common *action* spelling is accepted as well as *action.
            if (isEmote && message.EndsWith('*'))
                message = message[..^1].TrimEnd();
            // Keep previously saved text editable, while refusing unsafe alternatives at playback and export.
            var validatedLength = retainLegacyText ? message.Length : lengths.Message;
            if (message.Length == 0 || validatedLength > MaxLineLength)
                return false;
            lines.Add(new RpLine(isEmote, message, pause));
        }

        return lines.Count > 0;
    }

    // Track independent maxima so an option that only looks longest before trimming cannot mask
    // an oversized message. Strip a closing star only at the end of the expanded emote.
    private readonly record struct LineLengths(int Raw, int Trimmed, int Message)
    {
        public LineLengths Append(char value, bool emote) => char.IsWhiteSpace(value)
            ? this with { Raw = Raw + 1 }
            : new(Raw + 1, Raw + 1, emote && value == '*' ? Trimmed : Raw + 1);

        public static LineLengths Max(LineLengths a, LineLengths b) =>
            new(Math.Max(a.Raw, b.Raw), Math.Max(a.Trimmed, b.Trimmed), Math.Max(a.Message, b.Message));
    }

    [Flags]
    private enum Prefix : byte
    {
        None = 0,
        Leading = 1,
        AwaitingRadioKey = 2,
        Local = 4,
        NonLocal = 8,
    }

    private static Prefix ExtendPrefix(Prefix possibilities, char character)
    {
        var next = possibilities & (Prefix.Local | Prefix.NonLocal);
        if ((possibilities & Prefix.Leading) != 0)
        {
            next |= character switch
            {
                SharedChatSystem.RadioCommonPrefix or '+' => Prefix.NonLocal,
                SharedChatSystem.RadioChannelPrefix or SharedChatSystem.RadioChannelAltPrefix => Prefix.AwaitingRadioKey,
                _ => char.IsWhiteSpace(character) ? Prefix.Leading : Prefix.Local,
            };
        }

        // A dot followed by punctuation (notably an ellipsis) isn't a radio key.
        if ((possibilities & Prefix.AwaitingRadioKey) != 0)
            next |= char.IsLetterOrDigit(character) || character == SharedChatSystem.RadioCommonPrefix
                ? Prefix.NonLocal : Prefix.Local;
        return next;
    }

    public static bool TryDelay(string text, out float value)
        => float.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
            && ValidDelay(value);
}
