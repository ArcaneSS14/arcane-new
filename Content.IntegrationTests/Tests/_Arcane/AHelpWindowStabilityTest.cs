using System.Linq;
using System.Numerics;
using Content.Client.Administration.UI.CustomControls;
using Content.Client.UserInterface.Motion;
using Content.Client.UserInterface.Systems.Bwoink;
using Content.Shared.Administration;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class AHelpWindowStabilityTest : GameTest
{
    [Test]
    public async Task MessageDoesNotReopenAnAlreadyOpenWindow()
    {
        await Client.WaitAssertion(() =>
        {
            var owner = new NetUserId(Guid.NewGuid());
            using var handler = new UserAHelpUIHandler(owner);
            var opened = 0;
            handler.OnOpen += () => opened++;
            handler.ToggleWindow();
            Assert.That(opened, Is.EqualTo(1));

            handler.Receive(new SharedBwoinkSystem.BwoinkTextMessage(owner, SharedBwoinkSystem.SystemUserId,
                "Incoming AHelp message", playSound: false));
            Assert.That(opened, Is.EqualTo(1), "An incoming line must not reopen the same window.");

            handler.Open(owner, false);
            Assert.That(opened, Is.EqualTo(1), "Opening an already open window must not reopen it.");

            handler.Close();
            handler.Receive(new SharedBwoinkSystem.BwoinkTextMessage(owner, SharedBwoinkSystem.SystemUserId,
                "Next AHelp message", playSound: false));
            Assert.That(handler.IsOpen, Is.True);
            Assert.That(opened, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task AdminAHelpRefreshDoesNotReopenOrFadePlayerList()
    {
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var ahelp = ui.GetUIController<AHelpUIController>();
            var motion = ui.GetUIController<UiMotionUIController>();
            var owner = Client.User!.Value;
            var target = Client.User!.Value;
            var previousHelper = ahelp.UIHelper;
            using var handler = new AdminAHelpUIHandler(owner);
            ahelp.UIHelper = handler;
            try
            {
                var opened = 0;
                handler.OnOpen += () => opened++;

                handler.Open(target, false);
                Assert.That(handler.IsOpen, Is.True);
                Assert.That(opened, Is.EqualTo(1));

                handler.Open(target, false);
                Assert.That(opened, Is.EqualTo(1), "Opening an already open admin AHelp window must not reopen it.");

                var selector = handler.Control!.ChannelSelector;
                var players = new List<PlayerInfo>
                {
                    new("PlayerOne", "Test One", "Test One", "Passenger", false, null, null, 0, null, target, true, true, false, TimeSpan.FromHours(1)),
                };
                selector.PopulateList(players);
                selector.PlayerListContainer.Measure(new Vector2(300, 300));
                selector.PlayerListContainer.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(300, 300)));
                motion.FrameUpdate(new FrameEventArgs(2));

                selector.PopulateList(players);
                selector.PlayerListContainer.Measure(new Vector2(300, 300));
                selector.PlayerListContainer.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(300, 300)));
                motion.FrameUpdate(new FrameEventArgs(0.02f));

                var entries = selector.PlayerListContainer.Children
                    .SelectMany(child => child.Children)
                    .OfType<PlayerListEntry>()
                    .ToList();
                Assert.That(entries, Is.Not.Empty);
                foreach (var child in selector.PlayerListContainer.Children)
                    Assert.That(child.Modulate.A, Is.EqualTo(1f));
                foreach (var entry in entries)
                    Assert.That(entry.Modulate.A, Is.EqualTo(1f));

                Assert.That(handler.Control.SelectChannel(target), Is.True);
                var panel = handler.EnsurePanel(target);
                panel.Modulate = Color.White;
                Assert.That(handler.Control.SelectChannel(target), Is.True);
                Assert.That(panel.Modulate.A, Is.EqualTo(1f), "Reselecting the visible channel must not restart its fade.");
            }
            finally
            {
                ahelp.UIHelper = previousHelper;
            }
        });
    }
}
