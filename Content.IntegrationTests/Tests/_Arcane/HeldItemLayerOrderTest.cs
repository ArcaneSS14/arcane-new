using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class HeldItemLayerOrderTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    [Test]
    public async Task ShieldAndSwordFollowTheFacingHandOrder()
    {
        await Server.WaitAssertion(() =>
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetWorldRotationNoLerp(SPlayer, Direction.West.ToAngle());

            var hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var system = SEntMan.System<SharedHandsSystem>();
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var shield = SEntMan.SpawnAttachedTo("FleshShield", coords);
            var sword = SEntMan.SpawnAttachedTo("Katana", coords);
            var right = hands.Hands.Single(hand => hand.Value.Location == HandLocation.Right).Key;
            var left = hands.Hands.Single(hand => hand.Value.Location == HandLocation.Left).Key;
            Assert.That(system.TryPickup(SPlayer, shield, right, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(system.TryPickup(SPlayer, sword, left, checkActionBlocker: false, animate: false), Is.True);
        });
        await Pair.RunTicksSync(10);

        foreach (var direction in new[] { Direction.West, Direction.East, Direction.West })
        {
            await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetWorldRotationNoLerp(SPlayer, direction.ToAngle()));
            await Pair.RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                var sprites = CEntMan.System<SpriteSystem>();
                var right = sprites.LayerMapGet(CPlayer, "inhand-right");
                var left = sprites.LayerMapGet(CPlayer, "inhand-left");
                var near = direction == Direction.East ? right : left;
                var far = direction == Direction.East ? left : right;
                Assert.That(near, Is.GreaterThan(far), "The nearer hand must draw over the farther hand after turning.");
            });
        }
    }
}
