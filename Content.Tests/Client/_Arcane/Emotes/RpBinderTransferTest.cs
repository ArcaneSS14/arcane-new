using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Content.Arcane.Client.Chat.RpBinder;
using NUnit.Framework;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderTransferTest
{
    [Test]
    public async Task ExportNeverOverwritesExistingBytes()
    {
        byte[] original = [42, 43, 44];
        using var output = new MemoryStream();
        output.Write(original);
        var result = await RpBinderOptionsTab.WriteNewExportAsync(output, false, [1, 2], CancellationToken.None);

        Assert.That(result, Is.EqualTo(RpBinderOptionsTab.ExportResult.ExistingFile));
        Assert.That(output.ToArray(), Is.EqualTo(original));
    }
}
