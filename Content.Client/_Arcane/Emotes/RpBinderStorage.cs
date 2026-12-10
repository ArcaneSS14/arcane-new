using System.IO;
using Robust.Shared.ContentPack;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.Client._Arcane.Emotes;

/// <summary>Private client storage. Failed writes leave the previous saved profile available.</summary>
internal sealed class RpBinderStorage(IWritableDirProvider dataDirectory, ISerializationManager serialization, ISawmill log)
{
    private static readonly ResPath Path = new("/arcane-rp-binder.yml");
    private static readonly ResPath Backup = new("/arcane-rp-binder.backup.yml");
    private static readonly ResPath Temp = new("/arcane-rp-binder.tmp");
    private const int MaxBytes = 4 * 1024 * 1024;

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
            if (input.Length > MaxBytes)
                return null;

            using var reader = new StreamReader(input);
            var document = new YamlStream();
            document.Load(reader);
            if (document.Documents.Count != 1)
                return null;

            var data = serialization.Read<RpBinderData>(document.Documents[0].RootNode.ToDataNode(), notNullableOverride: true);
            return data.IsValid() ? data : null;
        }
        catch (Exception e)
        {
            log.Warning($"Cannot read RP binder settings: {e.GetType().Name}");
            return null;
        }
    }

    public bool Save(RpBinderData data)
    {
        if (!data.IsValid())
            return false;

        var movedOriginal = false;
        try
        {
            var node = serialization.WriteValue(data, notNullableOverride: true);
            using (var writer = dataDirectory.OpenWriteText(Temp))
                new YamlStream(new YamlDocument(node.ToYamlNode())).Save(writer, assignAnchors: false);

            if (dataDirectory.Exists(Path))
            {
                if (dataDirectory.Exists(Backup))
                    dataDirectory.Delete(Backup);
                dataDirectory.Rename(Path, Backup);
                movedOriginal = true;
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
    }
}
