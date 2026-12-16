#nullable enable
using System;
using System.Linq;
using Content.Arcane.Common.PDA;
using Content.Arcane.Server.Rings;
using Content.Arcane.Shared.Rings;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Access.Systems;
using Content.Shared.CartridgeLoader;
using Content.Shared.PDA;
using Content.Shared.PDA.Ringer;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class RingsTest : InteractionTest
{
    [Test]
    public async Task PhysicalPairingIsIdempotentAndDoesNotRing()
    {
        await SpawnTarget("DeskBell");
        var pda = ToServer(await PlaceInHands("ClearPDA"));
        await Server.WaitAssertion(() =>
        {
            if (SEntMan.GetComponent<PdaComponent>(pda).ContainedId is { } id)
                SEntMan.DeleteEntity(id);
        });
        await RunTicks(2);
        await Interact();
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedIdCardSystem>().TryFindIdCard(SPlayer, out _), Is.False);
            var bell = SEntMan.GetComponent<RingsBellComponent>(STarget!.Value);
            var receiver = SEntMan.GetComponent<RingsReceiverComponent>(pda);
            Assert.That(receiver.Links, Has.Count.EqualTo(1));
            Assert.That(bell.Receivers, Has.Count.EqualTo(1));
            Assert.That(bell.Number, Is.Positive);
            Assert.That(receiver.Links[bell.Receivers[pda]].Entry.Number, Is.EqualTo(bell.Number));
            Assert.That(receiver.NextNotification, Is.EqualTo(TimeSpan.Zero));
            Assert.That(bell.NextBroadcast, Is.EqualTo(TimeSpan.Zero));
        });

        await RunSeconds(1.1f);
        await Activate();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SUiSys.IsUiOpen(pda, PdaUiKey.Key), Is.False);
            Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(pda).NextNotification, Is.GreaterThan(STiming.CurTime));
            Assert.That(SEntMan.GetComponent<RingerComponent>(pda).Active, Is.False, "Ding must not also play the ringtone.");
        });
    }

    [Test]
    public async Task OneToManyAndManyToOneRespectBothDelaysAndCleanup()
    {
        var first = await SpawnTarget("DeskBell");
        var a = ToServer(await PlaceInHands("PassengerPDA"));
        await Interact();
        await Drop();
        var b = ToServer(await PlaceInHands("SecurityPDA"));
        await Interact();
        var second = await SpawnTarget("DeskBell");
        await Interact();
        var unrelated = ToServer(await Spawn("PassengerPDA"));
        await RunSeconds(1.1f);

        await Activate(first);
        var receiver = SEntMan.GetComponent<RingsReceiverComponent>(b);
        var firstBell = SEntMan.GetComponent<RingsBellComponent>(ToServer(first));
        var secondBell = SEntMan.GetComponent<RingsBellComponent>(ToServer(second));
        var deadline = receiver.NextNotification;
        var broadcast = firstBell.NextBroadcast;
        Assert.That(firstBell.Receivers, Has.Count.EqualTo(2));
        Assert.That(receiver.Links, Has.Count.EqualTo(2));
        Assert.That(firstBell.Number, Is.Not.EqualTo(secondBell.Number));
        Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(a).NextNotification, Is.GreaterThan(STiming.CurTime));
        Assert.That(deadline, Is.GreaterThan(STiming.CurTime));
        Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(unrelated).NextNotification, Is.EqualTo(TimeSpan.Zero));

        await Activate(second);
        Assert.That(secondBell.NextBroadcast, Is.GreaterThan(STiming.CurTime));
        Assert.That(receiver.NextNotification, Is.EqualTo(deadline));
        await RunSeconds(1.1f);
        await Activate(first);
        Assert.That(firstBell.NextBroadcast, Is.EqualTo(broadcast));
        Assert.That(receiver.NextNotification, Is.EqualTo(deadline));

        await Server.WaitPost(() => SEntMan.DeleteEntity(a));
        Assert.That(firstBell.Receivers.Keys, Is.EquivalentTo(new[] { b }));
        var id = firstBell.Receivers[b];
        await Server.WaitPost(() => SEntMan.DeleteEntity(ToServer(first)));
        Assert.That(receiver.Links[id].Bell, Is.Null);
        Assert.That(receiver.Links[id].Entry.Available, Is.False);
        Assert.That(receiver.Links[secondBell.Receivers[b]].Entry.Available, Is.True);
    }

    [Test]
    public async Task EditingUnlinkAndMasterSwitchViaRealPda()
    {
        var bell = await SpawnTarget("DeskBell");
        var handset = await PlaceInHands("PassengerPDA");
        var pda = ToServer(handset);
        await Interact();
        var receiver = SEntMan.GetComponent<RingsReceiverComponent>(pda);
        var original = receiver.Links.Single().Value.Entry;
        var loader = SEntMan.System<CartridgeLoaderSystem>();
        var program = loader.TryGetProgram<RingsCartridgeComponent>(pda)!.Value.Owner;

        await Server.WaitPost(() => SUiSys.OpenUi(pda, PdaUiKey.Key, SPlayer));
        await RunTicks(15);
        await SendBui(PdaUiKey.Key,
            new CartridgeLoaderUiMessage(SEntMan.GetNetEntity(program), CartridgeUiMessageAction.Activate),
            handset);

        async Task Edit(string note, bool enabled)
        {
            await SendBui(PdaUiKey.Key, new CartridgeUiMessage(
                new RingsEditMessage(original.Id, note, RingsColor.Blue, RingsTone.Pda, enabled)), handset);
        }

        await Edit(new string('x', RingsEntry.MaxNoteLength + 1), false);
        await Edit("line\nbreak", false);
        Assert.That(receiver.Links[original.Id].Entry, Is.EqualTo(original));
        await Edit("  Cargo  ", false);
        var row = receiver.Links[original.Id].Entry;
        Assert.That(row.Note, Is.EqualTo("Cargo"));
        Assert.That(row.Enabled, Is.False);
        Assert.That(row.Color, Is.EqualTo(RingsColor.Blue));
        Assert.That(row.Tone, Is.EqualTo(RingsTone.Pda));
        await Activate(bell);
        Assert.That(receiver.NextNotification, Is.EqualTo(TimeSpan.Zero));

        await Edit("Cargo", true);
        await SendBui(PdaUiKey.Key, new RingsSettingsMessage(false), handset);
        Assert.That(receiver.Enabled, Is.False);
        await RunSeconds(3.1f);
        await Activate(bell);
        Assert.That(receiver.NextNotification, Is.EqualTo(TimeSpan.Zero));

        await SendBui(PdaUiKey.Key, new RingsSettingsMessage(true), handset);
        await RunSeconds(3.1f);
        await Activate(bell);
        Assert.That(SEntMan.GetComponent<RingerComponent>(pda).Active, Is.True);

        await SendBui(PdaUiKey.Key, new CartridgeUiMessage(new RingsUnlinkMessage(original.Id)), handset);
        Assert.That(receiver.Links, Is.Empty);
        Assert.That(SEntMan.GetComponent<RingsBellComponent>(ToServer(bell)).Receivers, Is.Empty);
        await CloseBui(PdaUiKey.Key, handset);
        await Interact();
        var restored = receiver.Links.Single().Value.Entry;
        Assert.That(restored.Id, Is.Not.EqualTo(original.Id));
        Assert.That(restored, Is.EqualTo(original with { Id = restored.Id }));
    }

    [Test]
    public async Task SilentLoaderSuppressesEvenTheBellOverride()
    {
        await SpawnTarget("DeskBell");
        var pda = ToServer(await PlaceInHands("NavyCaptainPDA"));
        await Interact();
        Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(pda).Links, Has.Count.EqualTo(1));
        Assert.That(SEntMan.GetComponent<CartridgeLoaderComponent>(pda).NotificationsEnabled, Is.False);
        await RunSeconds(1.1f);
        await Activate();
        Assert.That(SEntMan.GetComponent<RingsBellComponent>(STarget!.Value).NextBroadcast, Is.GreaterThan(STiming.CurTime));
        Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(pda).NextNotification, Is.EqualTo(TimeSpan.Zero));
        Assert.That(SEntMan.GetComponent<RingerComponent>(pda).Active, Is.False);
    }

    [TestCase("EmptyDeskBell")]
    [TestCase("DeskHorn")]
    [TestCase("DeskBuzzer")]
    public async Task ExcludesUnfinishedAndNonBellDevices(string prototype)
    {
        await SpawnTarget(prototype);
        Assert.That(SEntMan.HasComponent<RingsBellComponent>(STarget!.Value), Is.False);
    }
}
