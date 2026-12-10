using Content.Client._Arcane.Emotes;
using NUnit.Framework;
using Robust.Client.Input;
using Robust.Shared.ContentPack;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Reflection;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Utility;
using Robust.UnitTesting;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderStorageTest : RobustUnitTest
{
    public override UnitTestProject Project => UnitTestProject.Client;

    [Test]
    public void FreshReaderKeepsUnicodeProfilesFoldersIconsAndShortcuts()
    {
        IoCManager.Resolve<IReflectionManager>().LoadAssemblies(typeof(RpBinderData).Assembly);
        var serialization = IoCManager.Resolve<ISerializationManager>();
        serialization.Initialize();
        var directory = new VirtualWritableDirProvider();
        var logger = IoCManager.Resolve<ILogManager>().GetSawmill("rp-binder-test");
        var storage = new RpBinderStorage(directory, serialization, logger);
        var data = new RpBinderData();
        data.Profiles.Add(new RpProfile
        {
            Name = "Лазарет",
            Folders = [new RpFolder { Name = "Осмотр" }],
            Entries =
            [
                new RpEntry
                {
                    Name = "Спросить",
                    Script = "*кивает. | 4\nВы меня слышите?",
                    Delay = 2f,
                    Folder = 0,
                    Department = "Medical",
                    Chord = new RpChord { Key = Keyboard.Key.F9, Ctrl = true },
                    Icon = new RpIcon { Kind = "texture", Value = "/Textures/Interface/emotes.svg.192dpi.png" },
                },
            ],
        });
        data.Active = 1;

        Assert.That(storage.Save(data), Is.True);
        AssertSaved(new RpBinderStorage(directory, serialization, logger).Load());
        Assert.That(storage.Save(data), Is.True);
        using (var corrupt = directory.OpenWriteText(new ResPath("/arcane-rp-binder.yml")))
            corrupt.Write("[");
        AssertSaved(new RpBinderStorage(directory, serialization, logger).Load());

        static void AssertSaved(RpBinderData loaded)
        {
            Assert.That(loaded.Active, Is.EqualTo(1));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(loaded.Current.Name, Is.EqualTo("Лазарет"));
                Assert.That(loaded.Current.Folders[0].Name, Is.EqualTo("Осмотр"));
                var entry = loaded.Current.Entries[0];
                Assert.That(entry.Folder, Is.Zero);
                Assert.That(entry.Department, Is.EqualTo("Medical"));
                Assert.That(entry.Script, Is.EqualTo("*кивает. | 4\nВы меня слышите?"));
                Assert.That(entry.Delay, Is.EqualTo(2f));
                Assert.That(entry.Chord, Is.EqualTo(new RpChord { Key = Keyboard.Key.F9, Ctrl = true }));
                Assert.That(entry.Icon?.Value, Is.EqualTo("/Textures/Interface/emotes.svg.192dpi.png"));
            }
        }
    }
}
