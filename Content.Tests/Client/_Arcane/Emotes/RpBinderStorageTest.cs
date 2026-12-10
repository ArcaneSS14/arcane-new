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

    [OneTimeSetUp]
    public void InitializeBinderSerialization()
    {
        IoCManager.Resolve<IReflectionManager>().LoadAssemblies(typeof(RpBinderData).Assembly);
        IoCManager.Resolve<ISerializationManager>().Initialize();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void GuardedYamlUsesBackupForAliasedOrDeepDocuments(bool deep)
    {
        var serialization = IoCManager.Resolve<ISerializationManager>();
        var directory = new VirtualWritableDirProvider();
        var logger = IoCManager.Resolve<ILogManager>().GetSawmill("rp-binder-test");
        var storage = new RpBinderStorage(directory, serialization, logger);
        var data = new RpBinderData();
        data.Current.Name = "Saved profile";

        Assert.That(storage.Save(data), Is.True);
        Assert.That(storage.Save(data), Is.True);
        using (var file = directory.OpenWriteText(new ResPath("/arcane-rp-binder.yml")))
        {
            file.WriteLine("profiles: [{name: New profile}]");
            file.WriteLine(deep ? "extra: " + new string('[', 20) + "0" + new string(']', 20)
                : "extra: [&item 0, *item]");
        }

        Assert.That(storage.Load().Current.Name, Is.EqualTo("Saved profile"));
    }

    [Test]
    public void LegacyScriptRemainsEditableButCannotPlayOrPassImportValidation()
    {
        var serialization = IoCManager.Resolve<ISerializationManager>();
        var directory = new VirtualWritableDirProvider();
        var logger = IoCManager.Resolve<ILogManager>().GetSawmill("rp-binder-test");
        var storage = new RpBinderStorage(directory, serialization, logger);
        var data = new RpBinderData();
        data.Current.Entries.Add(new RpEntry { Name = "Legacy", Script = "*;old text" });
        data.Current.Entries.Add(new RpEntry { Name = "Local", Script = "...stay here" });

        Assert.That(storage.Save(data), Is.True);
        var saved = storage.Load();
        Assert.That(saved.Current.Entries, Has.Count.EqualTo(2));
        Assert.That(saved.IsValid(), Is.False);
        Assert.That(RpScript.TryParse(saved.Current.Entries[0].Script, 1.5f, out _), Is.False);
        Assert.That(RpScript.TryParse(saved.Current.Entries[1].Script, 1.5f, out _), Is.True);
    }

    [Test]
    public void FreshReaderKeepsUnicodeProfilesFoldersIconsAndShortcuts()
    {
        var serialization = IoCManager.Resolve<ISerializationManager>();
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
