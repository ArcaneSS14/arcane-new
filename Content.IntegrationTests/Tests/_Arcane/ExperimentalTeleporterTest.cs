using System.Linq;
using Content.Goobstation.Common.BlockTeleport;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Charges.Systems;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Random.Helpers;
using Content.Shared.Wall;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ExperimentalTeleporterTest : GameTest
{
    [TestCase(3, true, false, false, false, false)]
    [TestCase(3, false, false, true, false, false)]
    [TestCase(3, false, true, false, false, false)]
    [TestCase(0, false, false, false, false, false)]
    [TestCase(4, true, false, false, false, false)] // The second emergency landing is safe with one charge left.
    [TestCase(4, true, false, false, true, false)]
    [TestCase(4, true, false, false, false, true)]
    public async Task EmergencyAttemptsRespectChargeBankAndVeto(int startingCharges, bool safeLast, bool blocked, bool expectGib, bool repeatedSide, bool safeFirst)
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            var transforms = Server.System<SharedTransformSystem>();
            var maps = Server.System<SharedMapSystem>();
            var charges = Server.System<SharedChargesSystem>();
            user = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(new Vector2(0.5f)));
            var xform = SComp<TransformComponent>(user);
            var origin = transforms.WithEntityId(xform.Coordinates, map.Grid.Owner).SnapToGrid(SEntMan);

            var rotations = new List<Angle> { Angle.FromDegrees(90), Angle.FromDegrees(-90) };
            var device = EntityUid.Invalid;
            var range = 0;
            Angle firstRotation = default, lastRotation = default;
            // Match OnUse's tick and device seed. Draw distinct sides unless this case needs
            // two equal draws followed by the other side.
            for (var i = 0; i < 64; i++)
            {
                var candidate = SSpawnAtPosition("ExperimentalSyndicateTeleporter", origin);
                var random = SharedRandomExtensions.PredictedRandom(SGameTiming, SEntMan.GetNetEntity(candidate));
                range = random.Next(3, 8);
                firstRotation = random.Pick(rotations);
                var secondRotation = random.Pick(rotations);
                lastRotation = repeatedSide ? random.Pick(rotations) : secondRotation;
                if (repeatedSide
                        ? firstRotation.Equals(secondRotation) && !firstRotation.Equals(lastRotation)
                        : !firstRotation.Equals(secondRotation))
                {
                    device = candidate;
                    break;
                }
                SEntMan.DeleteEntity(candidate);
            }
            Assert.That(device, Is.Not.EqualTo(EntityUid.Invalid), "Need the expected emergency direction sequence in the same activation.");

            var offset = xform.LocalRotation.ToWorldVec().Normalized() + xform.LocalRotation.GetDir().ToVec() * range;
            var side = offset.Normalized() * 4;
            var initial = origin.Offset(offset).SnapToGrid(SEntMan);
            var first = initial.Offset(offset + firstRotation.RotateVec(side)).SnapToGrid(SEntMan);
            var last = initial.Offset(offset + lastRotation.RotateVec(side)).SnapToGrid(SEntMan);
            var vetoFirst = origin.Offset(offset + firstRotation.RotateVec(side)).SnapToGrid(SEntMan);
            var vetoSecond = origin.Offset(offset + lastRotation.RotateVec(side)).SnapToGrid(SEntMan);

            var positions = new[] { origin, initial, first, last, vetoFirst, vetoSecond };
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = (int)MathF.Floor(positions.Min(p => p.Position.X)); x <= (int)MathF.Floor(positions.Max(p => p.Position.X)); x++)
            for (var y = (int)MathF.Floor(positions.Min(p => p.Position.Y)); y <= (int)MathF.Floor(positions.Max(p => p.Position.Y)); y++)
                tiles.Add((new Vector2i(x, y), map.Tile.Tile));
            maps.SetTiles(map.Grid.Owner, map.Grid.Comp, tiles);

            if (!safeFirst)
            {
                SpawnWall(initial);
                SpawnWall(first);
                if (!safeLast)
                    SpawnWall(last);
            }
            if (blocked)
            {
                // The old void Teleport wrapper checked these hypothetical landings despite a veto.
                SpawnWall(vetoFirst);
                SpawnWall(vetoSecond);
                SEntMan.EnsureComponent<BlockTeleportComponent>(user);
            }

            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(user, device, checkActionBlocker: false), Is.True);
            charges.SetCharges(device, startingCharges);
            Assert.That(charges.GetCurrentCharges(device), Is.EqualTo(startingCharges));
            Server.System<SharedInteractionSystem>().UseInHandInteraction(user, device);

            var stay = blocked || startingCharges == 0;
            var jumps = safeFirst ? 1 : repeatedSide ? 4 : 3;
            Assert.That(charges.GetCurrentCharges(device), Is.EqualTo(stay ? startingCharges : startingCharges - jumps));
            Assert.That(SEntMan.EntityExists(user), Is.True, "Gib must remain deferred until after interaction.");
            var landed = transforms.WithEntityId(xform.Coordinates, map.Grid.Owner).SnapToGrid(SEntMan);
            Assert.That(landed, Is.EqualTo(stay ? origin : safeFirst ? initial : last));

            void SpawnWall(EntityCoordinates coords)
            {
                var wall = SSpawnAtPosition("WallSolid", coords);
                Assert.That(SEntMan.HasComponent<WallComponent>(wall), Is.True);
                Assert.That(SComp<TransformComponent>(wall).Anchored, Is.True);
            }
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(user), Is.EqualTo(!expectGib)));
    }
}
