using System;
using Content.Arcane.Server.NanoGallery;
using Content.Arcane.Shared.NanoGallery;
using Content.Arcane.Shared.Paint;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.CartridgeLoader;
using Content.Shared.PDA;
using Content.Trauma.Common.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class NanoGalleryTest : InteractionTest
{
    [Test]
    public async Task PdaCapturesCanvasInBackgroundAndHonorsConfiguredCooldown()
    {
        await SpawnTarget("PaintCanvasSmall");
        var pda = ToServer(await PlaceInHands("PassengerPDA"));
        DateTime firstDate = default;
        await Server.WaitAssertion(() =>
        {
            var surface = SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value);
            surface.Image = new PaintImage(surface.Size.X, surface.Size.Y, Color.Red);
            SEntMan.GetComponent<PdaComponent>(pda).CurrentDate = default;
            var loader = SEntMan.GetComponent<CartridgeLoaderComponent>(pda);
            Assert.That(loader.ActiveProgram, Is.Null, "Gallery must capture even when it is not the foreground app.");
        });

        // Send both native interactions on the same server tick so the cooldown cannot expire between them.
        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            var coords = SEntMan.GetCoordinates(TargetCoords);
            InteractSys.InteractUsing(SPlayer, pda, target, coords);
            InteractSys.InteractUsing(SPlayer, pda, target, coords);
        });

        await Server.WaitAssertion(() =>
        {
            var entries = SEntMan.System<NanoGallerySystem>().GetEntries(pda);
            Assert.That(entries, Has.Count.EqualTo(1));
            Assert.That(entries[0].SourceKind, Is.EqualTo(PdaMediaSourceKind.Canvas));
            Assert.That(entries[0].Title, Is.Empty, "An untitled capture must not store the server's localized text.");
            Assert.That(entries[0].SavedOn, Is.Not.Null, "A fresh PDA should stamp the station date without opening the UI.");
            firstDate = entries[0].SavedOn!.Value;
            var offset = Server.ResolveDependency<IConfigurationManager>().GetCVar(TraumaCVars.YearOffset);
            var stationDate = DateTime.Today.AddYears(offset);
            Assert.That(firstDate, Is.InRange(stationDate.AddDays(-1), stationDate));
            SEntMan.GetComponent<PdaComponent>(pda).CurrentDate = firstDate.AddDays(1);
        });

        var beforeDeadlineTicks = 0;
        await Server.WaitAssertion(() =>
        {
            var cart = SEntMan.System<CartridgeLoaderSystem>().TryGetProgram<NanoGalleryCartridgeComponent>(pda)!.Value.Comp;
            beforeDeadlineTicks = (int) Math.Ceiling((cart.NextSave - Server.Timing.CurTime) / Server.Timing.TickPeriod) - 1;
        });
        if (beforeDeadlineTicks > 0)
        {
            await Server.WaitRunTicks(beforeDeadlineTicks);
            await Server.WaitAssertion(() =>
            {
                var cart = SEntMan.System<CartridgeLoaderSystem>().TryGetProgram<NanoGalleryCartridgeComponent>(pda)!.Value.Comp;
                Assert.That(Server.Timing.CurTime, Is.LessThan(cart.NextSave));
                InteractSys.InteractUsing(SPlayer, pda, STarget!.Value, SEntMan.GetCoordinates(TargetCoords));
                Assert.That(SEntMan.System<NanoGallerySystem>().GetEntries(pda), Has.Count.EqualTo(1));
            });
        }

        await WaitForCaptureCooldown(pda);
        await Pair.RunUntilSynced();
        await Interact();
        await Server.WaitAssertion(() =>
        {
            var entries = SEntMan.System<NanoGallerySystem>().GetEntries(pda);
            Assert.That(entries, Has.Count.EqualTo(2));
            Assert.That(entries[0].SavedOn, Is.EqualTo(firstDate));
            Assert.That(entries[1].SavedOn, Is.EqualTo(firstDate.AddDays(1)));
            Assert.That(entries[1].SavedAt, Is.GreaterThan(entries[0].SavedAt));
        });
    }

    [Test]
    public async Task GalleryCapacityAndNativeEditMessages()
    {
        await SpawnTarget("PaintCanvasSmall");
        var netPda = await PlaceInHands("PassengerPDA");
        var pda = ToServer(netPda);
        await Server.WaitAssertion(() =>
        {
            var surface = SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value);
            // Invalid indices are unsupported and must not consume a slot or the cooldown.
            surface.Image = new PaintImage(surface.Size.X, surface.Size.Y, Color.Red);
            surface.Image.Pixels[0] = 1;
        });
        await Interact();
        await AssertCount(pda, 0);

        await Server.WaitAssertion(() =>
        {
            SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value).Image!.Pixels[0] = 0;
        });
        await Interact();
        await AssertCount(pda, 1);

        for (var n = 1; n < NanoGallerySystem.MaxEntries; n++)
        {
            await WaitForCaptureCooldown(pda);
            await Server.WaitAssertion(() =>
            {
                // Capacity is shared by captures and authorized images saved from chats.
                // Supply a tiny valid image through the public save path.
                var media = SEntMan.System<PdaMediaStoreSystem>();
                var entry = media.Store(string.Empty, PdaMediaSourceKind.Photo, new PdaMediaImage(1, 1, null, new byte[3]));
                Assert.That(entry, Is.Not.Null);
                Assert.That(SEntMan.System<NanoGallerySystem>().SaveFromChat(pda, SPlayer, entry!.ImageId), Is.True);
            });
        }
        await WaitForCaptureCooldown(pda);
        await Interact();

        Guid first = default;
        await Server.WaitAssertion(() =>
        {
            var gallery = SEntMan.System<NanoGallerySystem>();
            var entries = gallery.GetEntries(pda);
            Assert.That(entries, Has.Count.EqualTo(NanoGallerySystem.MaxEntries), "A capture beyond capacity must be refused.");
            first = entries[0].ImageId;
            var programs = SEntMan.System<CartridgeLoaderSystem>();
            var cartridge = programs.TryGetProgram<NanoGalleryCartridgeComponent>(pda)!.Value.Owner;
            var loader = SEntMan.GetComponent<CartridgeLoaderComponent>(pda);
            SEntMan.System<SharedUserInterfaceSystem>().OpenUi(pda, PdaUiKey.Key, SPlayer);
            programs.ActivateProgram((pda, loader), cartridge);
        });
        await Pair.RunUntilSynced();
        await SendBui(PdaUiKey.Key, new CartridgeUiMessage(new NanoGalleryEditMessage(first, " New title ")), netPda);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<NanoGallerySystem>().GetEntries(pda)[0].Title, Is.EqualTo("New title"));
        });

        await SendBui(PdaUiKey.Key, new CartridgeUiMessage(new NanoGalleryEditMessage(first, null)), netPda);
        await AssertCount(pda, NanoGallerySystem.MaxEntries - 1);
    }

    private async Task WaitForCaptureCooldown(EntityUid pda)
    {
        var ticks = 1;
        await Server.WaitAssertion(() =>
        {
            var gallery = SEntMan.System<CartridgeLoaderSystem>().TryGetProgram<NanoGalleryCartridgeComponent>(pda)!.Value.Comp;
            var remaining = gallery.NextSave - Server.Timing.CurTime;
            ticks = Math.Max(1, (int) Math.Ceiling(remaining / Server.Timing.TickPeriod));
        });
        await RunTicks(ticks);
    }

    private async Task AssertCount(EntityUid pda, int count)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<NanoGallerySystem>().GetEntries(pda), Has.Count.EqualTo(count));
        });
    }
}
