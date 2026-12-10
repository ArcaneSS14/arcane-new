using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Content.Arcane.Client.Chat.RpBinder;
using NUnit.Framework;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderTransferTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task ExportPublishesOnlyWhenTheDestinationIsFree(bool existing)
    {
        var data = new VirtualWritableDirProvider();
        ResPath folder = new("/exports");
        var destination = folder / "binder.rpb";
        byte[] replacement = [1, 2];
        byte[] original = [42, 43, 44];
        if (existing)
        {
            data.CreateDir(folder);
            using var previous = data.Open(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            previous.Write(original);
        }

        Assert.That(await RpBinderExchange.WriteNewFileAsync(data, destination, replacement, CancellationToken.None),
            Is.EqualTo(!existing));
        using var output = data.OpenRead(destination);
        using var buffer = new MemoryStream();
        await output.CopyToAsync(buffer);
        Assert.That(buffer.ToArray(), Is.EqualTo(existing ? original : replacement));
        Assert.That(data.DirectoryEntries(folder), Is.EquivalentTo(new[] { "binder.rpb" }));
    }
}
