using System.IO;
using Robust.Shared.ContentPack;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.Arcane.Client.Chat.RpBinder;

/// <summary>
/// Validated client-local profiles with a readable backup for recovery.
/// </summary>
internal sealed class RpBinderStorage(IWritableDirProvider dataDirectory, ISerializationManager serialization, ISawmill log)
{
    private static readonly ResPath Path = new("/arcane-rp-binder.yml");
    private static readonly ResPath Backup = new("/arcane-rp-binder.backup.yml");
    private static readonly ResPath Temp = new("/arcane-rp-binder.tmp");
    private const int MaxBytes = 4 * 1024 * 1024;
    private const int MaxYamlNodes = 16_384;
    private const int MaxYamlDepth = 16;

    public RpBinderData Load()
    {
        return Read(Path) ?? Read(Backup) ?? new();
    }

    private RpBinderData? Read(ResPath path)
    {
        try
        {
            if (!dataDirectory.Exists(path))
                return null;

            using var input = dataDirectory.OpenRead(path);
            if (input.CanSeek && input.Length > MaxBytes)
                return null;

            using var bytes = new MemoryStream();
            var chunk = new byte[8192];
            int count;
            while ((count = input.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (bytes.Length + count > MaxBytes)
                    return null;
                bytes.Write(chunk, 0, count);
            }
            bytes.Position = 0;

            using var reader = new StreamReader(bytes);
            var document = new YamlStream();
            document.Load(reader);
            if (document.Documents.Count != 1 ||
                document.Documents[0].RootNode is not YamlMappingNode root || !IsBoundedTree(root))
                return null;

            var data = serialization.Read<RpBinderData>(root.ToDataNode(), notNullableOverride: true);
            return data.IsValid(retainLegacyScripts: true) ? data : null;
        }
        catch (Exception e)
        {
            log.Warning($"Cannot read RP binder settings: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>
    /// Rejects aliases, cycles and deep or wide trees before recursive content deserialization.
    /// </summary>
    private static bool IsBoundedTree(YamlMappingNode root)
    {
        // YamlStream resolves aliases by reference. A binder created by Save never shares nodes.
        var visited = new HashSet<YamlNode>(ReferenceEqualityComparer.Instance);
        return Visit(root, 1);

        bool Visit(YamlNode node, int depth)
        {
            if (depth > MaxYamlDepth || visited.Count >= MaxYamlNodes || !visited.Add(node))
                return false;

            switch (node)
            {
                case YamlMappingNode mapping:
                    foreach (var (key, value) in mapping)
                    {
                        if (key is not YamlScalarNode || !Visit(key, depth + 1) || !Visit(value, depth + 1))
                            return false;
                    }
                    return true;
                case YamlSequenceNode sequence:
                    foreach (var item in sequence.Children)
                    {
                        if (!Visit(item, depth + 1))
                            return false;
                    }
                    return true;
                default:
                    return node is YamlScalarNode;
            }
        }
    }

    public bool Save(RpBinderData data)
    {
        if (!data.IsValid(retainLegacyScripts: true))
            return false;

        var movedOriginal = false;
        try
        {
            var node = serialization.WriteValue(data, notNullableOverride: true);
            using (var writer = dataDirectory.OpenWriteText(Temp))
                new YamlStream(new YamlDocument(node.ToYamlNode())).Save(writer, assignAnchors: false);

            // Validate the bytes actually written with the same limits used on startup.
            if (Read(Temp) == null)
                return false;

            if (dataDirectory.Exists(Path))
            {
                if (Read(Path) != null)
                {
                    if (dataDirectory.Exists(Backup))
                        dataDirectory.Delete(Backup);
                    dataDirectory.Rename(Path, Backup);
                    movedOriginal = true;
                }
                else
                {
                    // A corrupt primary must never overwrite the profile recovered from the backup.
                    dataDirectory.Delete(Path);
                }
            }

            dataDirectory.Rename(Temp, Path);
            return true;
        }
        catch (Exception e)
        {
            log.Warning($"Cannot save RP binder settings: {e.GetType().Name}");
            if (movedOriginal)
            {
                try
                {
                    if (!dataDirectory.Exists(Path))
                        dataDirectory.Rename(Backup, Path);
                }
                catch (Exception recoveryError)
                {
                    log.Warning($"Cannot restore RP binder settings: {recoveryError.GetType().Name}");
                }
            }

            return false;
        }
        finally
        {
            try
            {
                if (dataDirectory.Exists(Temp))
                    dataDirectory.Delete(Temp);
            }
            catch (Exception e)
            {
                log.Warning($"Cannot remove temporary RP binder settings: {e.GetType().Name}");
            }
        }
    }
}
