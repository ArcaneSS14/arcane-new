using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Content.Arcane.Client.Chemistry;
using Content.Arcane.Shared.Chemistry;
using NUnit.Framework;

namespace Content.Tests.Client._Arcane.Chemistry;

[TestFixture]
public sealed class NanoChemPresetFileTest
{
    [Test]
    public async Task AcceptsUtf8BomWithoutRelaxingTheSchema()
    {
        using var preset = new MemoryStream();
        preset.Write(new byte[] { 0xEF, 0xBB, 0xBF });
        await NanoChemPresetFile.WriteAsync(preset, NanoChemSettings.Standard, CancellationToken.None);
        preset.Position = 0;

        Assert.That(await NanoChemPresetFile.ReadAsync(preset, CancellationToken.None),
            Is.EqualTo(NanoChemSettings.Standard));
    }

    [Test]
    public void DoesNotWriteInvalidSettings()
    {
        using var preset = new MemoryStream();
        Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await NanoChemPresetFile.WriteAsync(preset, NanoChemSettings.Standard with { TransferCost = 0 },
                CancellationToken.None));
        Assert.That(preset.Length, Is.Zero);
    }
}
