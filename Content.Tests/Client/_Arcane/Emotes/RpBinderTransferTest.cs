using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Content.Client._Arcane.Emotes;
using NUnit.Framework;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderTransferTest
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task ExportNeverOverwritesExistingBytes(bool reportedExisting)
    {
        byte[] original = [42, 43, 44];
        using var output = new MemoryStream();
        output.Write(original);
        var result = await RpBinderOptionsTab.WriteNewExportAsync(output, reportedExisting, [1, 2], CancellationToken.None);

        Assert.That(result, Is.EqualTo(RpBinderOptionsTab.ExportResult.ExistingFile));
        Assert.That(output.ToArray(), Is.EqualTo(original));
    }

    [Test]
    public async Task ExportRejectsNonSeekableStreamBeforeInspectingLength()
    {
        using var output = new NonSeekableStream();
        var result = await RpBinderOptionsTab.WriteNewExportAsync(output, false, [1, 2], CancellationToken.None);

        Assert.That(result, Is.EqualTo(RpBinderOptionsTab.ExportResult.UnsupportedStream));
        Assert.That(output.ToArray(), Is.Empty);
    }

    [Test]
    public async Task ExportWritesAnEmptyNewStream()
    {
        using var output = new MemoryStream();
        byte[] bytes = [1, 2, 3];
        var result = await RpBinderOptionsTab.WriteNewExportAsync(output, false, bytes, CancellationToken.None);

        Assert.That(result, Is.EqualTo(RpBinderOptionsTab.ExportResult.Written));
        Assert.That(output.ToArray(), Is.EqualTo(bytes));
    }

    private sealed class NonSeekableStream : MemoryStream
    {
        public override bool CanSeek => false;
        public override long Length => throw new System.NotSupportedException();
    }
}
