#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Client.Decals.Overlays;
using Content.Shared.Decals;
using NUnit.Framework;
using Robust.Shared.Map.Enumerators;
using Robust.Shared.Maths;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Tests.Client._Arcane;

[TestFixture]
public sealed class DecalRenderIndexTest
{
    [Test]
    public void MovingViewportPreservesUncachedCandidatesAndTheirOrder()
    {
        var random = new Random(429581);
        var source = new DecalGridChunkCollection(new());
        var visible = new List<Decal>();
        Dictionary<Vector2i, DecalRenderIndex>? indexes = null;

        for (var x = -3; x < 3; x++)
        for (var y = -3; y < 3; y++)
        {
            var chunk = new DecalChunk();
            source.ChunkCollection.Add(new Vector2i(x, y), chunk);
            for (var i = 0; i < 2100; i++)
            {
                // Start on negative tiles and include decals exactly on the chunk edges.
                var offset = i == 0 ? Vector2.Zero : new Vector2(random.NextSingle(), random.NextSingle());
                chunk.Add(NewDecal((new Vector2(x, y) + offset) * SharedDecalSystem.ChunkSize));
            }
        }

        for (var i = 0; i <= 350; i++)
        {
            var x = -64f + i * 0.375f;
            var bounds = new Box2(x, x / 2f, x + 24f, x / 2f + 16f);
            Collect(source, bounds, visible, ref indexes);
            Assert.That(visible, Is.EqualTo(Uncached(source, bounds)), $"Viewport {bounds}");
        }
    }

    [Test]
    public void SameViewportReflectsChangesToMembershipAndSource()
    {
        var source = new DecalGridChunkCollection(new());
        var visible = new List<Decal>();
        Dictionary<Vector2i, DecalRenderIndex>? indexes = null;
        var main = new DecalChunk();
        var original = NewDecal(new Vector2(0f, 6f));
        var replacement = NewDecal(new Vector2(4f, 8f));
        var bounds = new Box2(-4f, 0f, 8f, 16f);
        var left = new Vector2i(-1, 0);

        for (var i = 0; i < 2100; i++)
            main.Add(NewDecal(new Vector2(1f + i / 140f, 1f + i / 140f)));
        main.Add(original);
        // An outlier still participates whenever the containing chunk is selected.
        main.Add(NewDecal(new Vector2(-1f, 1f)));
        source.ChunkCollection.Add(Vector2i.Zero, main);

        // These bounds meet every cell without enclosing the chunk, and include the outlying decal.
        var far = SharedDecalSystem.ChunkSize - 1;
        var clipped = new Box2(-2f, 1f, far, far);
        Collect(source, clipped, visible, ref indexes);
        Assert.That(visible, Is.EqualTo(Uncached(source, clipped)));

        Compare();

        // Same count on the same chunk must still invalidate the snapshot.
        main.Remove(original);
        main.Add(replacement);
        Compare();

        var added = new DecalChunk();
        for (var i = 0; i < 2100; i++)
            added.Add(NewDecal(new Vector2(-4f, i / 140f)));
        source.ChunkCollection.Add(left, added);
        Compare();

        // A new chunk is not interchangeable with another chunk at the same revision.
        var newChunk = new DecalChunk();
        for (var i = 0; i < 2100; i++)
            newChunk.Add(NewDecal(new Vector2(-1f, i / 140f)));
        source.ChunkCollection[left] = newChunk;
        Compare();

        main.RemoveWhere(decal => ReferenceEquals(decal, replacement));
        Compare();

        source.ChunkCollection.Remove(left);
        Compare();
        Assert.That(indexes!.ContainsKey(left), Is.False);

        source = new DecalGridChunkCollection(new() { [Vector2i.Zero] = main });
        main.Add(original);
        Compare();

        // Dropping below the dense threshold must remove the cached index on return.
        Assert.That(indexes!.ContainsKey(Vector2i.Zero), Is.True);
        main.RemoveWhere(decal => !ReferenceEquals(decal, original));
        Compare();
        Assert.That(indexes!.ContainsKey(Vector2i.Zero), Is.False);
        Assert.That(visible, Is.EqualTo(new[] { original }));

        void Compare()
        {
            Collect(source, bounds, visible, ref indexes);
            Assert.That(visible, Is.EqualTo(Uncached(source, bounds)));
        }
    }

    private static Decal NewDecal(Vector2 position) => new(position, "line", null, Angle.Zero, 0, false);

    private static void Collect(
        DecalGridChunkCollection source,
        Box2 bounds,
        List<Decal> result,
        ref Dictionary<Vector2i, DecalRenderIndex>? indexes)
    {
        result.Clear();
        var chunks = new ChunkIndicesEnumerator(bounds, SharedDecalSystem.ChunkSize);
        while (chunks.MoveNext(out var index))
        {
            source.ChunkCollection.TryGetValue(index.Value, out var chunk);
            DecalRenderIndex.CollectChunk(ref indexes, index.Value, chunk, bounds, result);
        }
    }

    private static List<Decal> Uncached(DecalGridChunkCollection source, Box2 bounds)
    {
        var result = new List<Decal>();
        var chunks = new ChunkIndicesEnumerator(bounds, SharedDecalSystem.ChunkSize);
        while (chunks.MoveNext(out var index))
        {
            if (!source.ChunkCollection.TryGetValue(index.Value, out var chunk))
                continue;

            foreach (var decal in chunk)
            {
                if (bounds.Contains(decal.Coordinates))
                    result.Add(decal);
            }
        }

        return result;
    }
}
