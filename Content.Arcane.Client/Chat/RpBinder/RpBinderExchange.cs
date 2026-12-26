using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Robust.Client.Input;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.Chat.RpBinder;

/// <summary>
/// A bounded, flat .rpb format. Imports never enter the YAML, markup, or command parsers.
/// </summary>
internal static class RpBinderExchange
{
    private const string Header = "SS14-RPB\t1";
    internal const int Limit = 4 * 1024 * 1024;

    internal enum ExportFailure : byte
    {
        InvalidSettings,
        InvalidScript,
        InvalidIcon,
    }

    internal readonly record struct ExportError(ExportFailure Reason, string? Profile = null, string? Item = null);

    /// <summary>
    /// Validates the settings before writing an export.
    /// </summary>
    public static byte[]? Serialize(RpBinderData data, out ExportError error)
    {
        error = new(ExportFailure.InvalidSettings);
        if (!data.IsValid(retainLegacyScripts: true))
            return null;

        foreach (var profile in data.Profiles)
        {
            foreach (var folder in profile.Folders)
            {
                if (IsExchangeIcon(folder.Icon))
                    continue;

                error = new(ExportFailure.InvalidIcon, profile.Name, folder.Name);
                return null;
            }

            foreach (var entry in profile.Entries)
            {
                if (entry.Emote == null && !RpScript.TryParse(entry.Script, entry.Delay, out _))
                {
                    error = new(ExportFailure.InvalidScript, profile.Name, entry.Name);
                    return null;
                }

                if (!IsExchangeIcon(entry.Icon))
                {
                    error = new(ExportFailure.InvalidIcon, profile.Name, entry.Name);
                    return null;
                }
            }
        }

        var buffer = new StringBuilder(Header).Append('\n');
        Row("S", I(data.Active), Flag(data.RememberDepartments),
            I(data.VisibleDepartments?.Count ?? -1), I(data.Profiles.Count));
        if (data.VisibleDepartments != null)
            foreach (var id in data.VisibleDepartments)
                Row("D", Pack(id));

        foreach (var profile in data.Profiles)
        {
            Row("P", Pack(profile.Name), I(profile.Folders.Count), I(profile.Entries.Count));
            foreach (var folder in profile.Folders)
                Row("F", Pack(folder.Name), I(folder.Parent), Pack(folder.Department),
                    Pack(folder.Icon?.Kind), Pack(folder.Icon?.Value), Pack(folder.Icon?.State));
            foreach (var entry in profile.Entries)
            {
                var chord = entry.Chord;
                var mods = (chord?.Ctrl == true ? 1 : 0) | (chord?.Alt == true ? 2 : 0) | (chord?.Shift == true ? 4 : 0);
                Row("E", Pack(entry.Name), Pack(entry.Script), entry.Delay.ToString("R", CultureInfo.InvariantCulture),
                    Pack(entry.Emote), I(entry.Folder), Pack(entry.Department), Pack(entry.Icon?.Kind),
                    Pack(entry.Icon?.Value), Pack(entry.Icon?.State), I((int)(chord?.Key ?? Keyboard.Key.Unknown)), I(mods));
            }
        }

        var bytes = Encoding.UTF8.GetBytes(buffer.ToString());
        return bytes.Length <= Limit ? bytes : null;

        void Row(params string[] fields) => buffer.Append(string.Join('\t', fields)).Append('\n');
    }

    /// <summary>
    /// Publishes a complete export in client data without replacing an existing file.
    /// </summary>
    public static async Task<bool> WriteNewFileAsync(IWritableDirProvider data, ResPath destination, byte[] bytes,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        data.CreateDir(destination.Directory);
        var temporary = destination.Directory / $".{Guid.NewGuid():N}.tmp";
        var createdTemporary = false;
        try
        {
            await using (var output = data.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                createdTemporary = true;
                await output.WriteAsync(bytes, cancellation);
                await output.FlushAsync(cancellation);
            }

            cancellation.ThrowIfCancellationRequested();
            try
            {
                // Both files live in the same folder; the provider's move refuses to replace the destination.
                data.Rename(temporary, destination);
                createdTemporary = false;
                return true;
            }
            catch (Exception e) when ((e is IOException or ArgumentException) && data.Exists(destination))
            {
                return false;
            }
        }
        finally
        {
            if (createdTemporary)
                data.Delete(temporary);
        }
    }

    public static async Task<RpBinderData?> ReadStream(Stream stream, CancellationToken cancellation)
    {
        if (stream.CanSeek && stream.Length > Limit)
            return null;

        var chunk = new byte[8192];
        using var buffer = new MemoryStream();
        while (true)
        {
            var count = await stream.ReadAsync(chunk, 0, chunk.Length, cancellation);
            if (count == 0)
                return Parse(buffer.ToArray());
            if (buffer.Length + count > Limit)
                return null;
            buffer.Write(chunk, 0, count);
        }
    }

    public static RpBinderData? Parse(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > Limit)
            return null;

        try
        {
            using var reader = new StringReader(Encoding.UTF8.GetString(bytes));
            if (reader.ReadLine() != Header)
                return null;

            var s = Next("S", 5);
            var active = Num(s[1], 0, RpBinderData.MaxProfiles - 1);
            var remember = Num(s[2], 0, 1) == 1;
            var count = Num(s[3], -1, RpBinderData.MaxDepartments);
            var profiles = Num(s[4], 1, RpBinderData.MaxProfiles);
            var data = new RpBinderData { Active = active, RememberDepartments = remember, Profiles = [] };
            if (count >= 0)
            {
                var visible = new List<string>(count);
                for (var i = 0; i < count; i++)
                    visible.Add(Unpack(Next("D", 2)[1], 96) ?? throw new InvalidDataException());
                data.VisibleDepartments = visible;
            }

            for (var p = 0; p < profiles; p++)
            {
                var profileLine = Next("P", 4);
                var profile = new RpProfile { Name = Unpack(profileLine[1], RpBinderData.MaxName) ?? throw new InvalidDataException() };
                var folders = Num(profileLine[2], 0, RpBinderData.MaxFolders);
                var entries = Num(profileLine[3], 0, RpBinderData.MaxEntries);
                data.Profiles.Add(profile);
                for (var i = 0; i < folders; i++)
                {
                    var f = Next("F", 7);
                    profile.Folders.Add(new RpFolder
                    {
                        Name = Unpack(f[1], RpBinderData.MaxName) ?? throw new InvalidDataException(),
                        Parent = Num(f[2], -1, folders - 1),
                        Department = Unpack(f[3], 96),
                        Icon = ReadIcon(f, 4),
                    });
                }

                for (var i = 0; i < entries; i++)
                {
                    var e = Next("E", 12);
                    if (!float.TryParse(e[3], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var pause))
                        return null;

                    var key = Num(e[10], 0, byte.MaxValue);
                    var mods = Num(e[11], 0, 7);
                    if (key == 0 && mods != 0)
                        return null;

                    profile.Entries.Add(new RpEntry
                    {
                        Name = Unpack(e[1], RpBinderData.MaxName) ?? throw new InvalidDataException(),
                        Script = Unpack(e[2], RpScript.MaxScript) ?? throw new InvalidDataException(),
                        Delay = pause,
                        Emote = Unpack(e[4], 128),
                        Folder = Num(e[5], -1, folders - 1),
                        Department = Unpack(e[6], 96),
                        Icon = ReadIcon(e, 7),
                        Chord = key == 0 ? null : new RpChord
                        {
                            Key = (Keyboard.Key) key,
                            Ctrl = (mods & 1) != 0,
                            Alt = (mods & 2) != 0,
                            Shift = (mods & 4) != 0,
                        },
                    });
                }
            }

            return reader.ReadLine() == null && data.IsValid() ? data : null;

            string[] Next(string type, int fields)
            {
                var line = reader.ReadLine() ?? throw new InvalidDataException();
                // Restrict splits before parsing any field or allocating decoded buffers.
                if (line.Length > 12000)
                    throw new InvalidDataException();
                var parts = line.Split('\t', fields + 1);
                if (parts.Length != fields || parts[0] != type)
                    throw new InvalidDataException();
                return parts;
            }
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static RpIcon? ReadIcon(string[] values, int start)
    {
        var kind = Unpack(values[start], 8);
        var value = Unpack(values[start + 1], 256);
        var state = Unpack(values[start + 2], 96);
        if (kind == null && value == null && state == null)
            return null;
        if (kind == null || value == null)
            throw new InvalidDataException();

        var icon = new RpIcon { Kind = kind, Value = value, State = state };
        if (!IsExchangeIcon(icon))
            throw new InvalidDataException();
        return icon;
    }

    private static bool IsExchangeIcon(RpIcon? icon)
    {
        if (!RpIcon.IsValid(icon))
            return false;
        if (icon == null)
            return true;

        var value = icon.Value;
        return icon.Kind == "entity"
            ? value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.')
            : value.StartsWith("/Textures/", StringComparison.Ordinal) && !value.Contains("..", StringComparison.Ordinal)
                && !value.Contains('\\') && !value.Contains(':') && !value.Contains("//", StringComparison.Ordinal)
                && value.EndsWith(icon.Kind == "rsi" ? ".rsi" : ".png", StringComparison.Ordinal);
    }

    private static string I(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Flag(bool value) => value ? "1" : "0";
    private static string Pack(string? value) => value == null ? "-" : Convert.ToBase64String(Encoding.UTF8.GetBytes(value));

    private static int Num(string text, int min, int max)
    {
        if (text.Length > 5 || !int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            || value < min || value > max)
            throw new InvalidDataException();
        return value;
    }

    private static string? Unpack(string value, int max)
    {
        if (value == "-")
            return null;
        if (value.Length > max * 4 + 4)
            throw new InvalidDataException();
        var bytes = new byte[value.Length / 4 * 3];
        if (!Convert.TryFromBase64String(value, bytes, out var length) ||
            Convert.ToBase64String(bytes, 0, length) != value)
            throw new InvalidDataException();
        var result = Encoding.UTF8.GetString(bytes, 0, length);
        if (result.Length > max || !Encoding.UTF8.GetBytes(result).SequenceEqual(bytes.Take(length)))
            throw new InvalidDataException();
        return result;
    }
}
