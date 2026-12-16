using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Generic;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Shared.Decals;

// Trauma - completely rewrote decals to be entity based
[RegisterComponent]
[Access(typeof(SharedDecalSystem))]
[NetworkedComponent]
public sealed partial class DecalGridComponent : Component
{
    [Access(Other = AccessPermissions.ReadExecute)]
    [DataField]
    public DecalGridChunkCollection ChunkCollection = new(new());

    public sealed class DecalChunk
    {
        // Arcane-Edit-Start: Invalidate client spatial indices on membership changes
        private readonly HashSet<Decal> _decals = new();

        public int Count => _decals.Count;
        public HashSet<Decal>.Enumerator GetEnumerator() => _decals.GetEnumerator();
        public uint Revision { get; private set; }
        public event Action<DecalChunk>? DecalsRemoved;

        public void Add(Decal decal)
        {
            if (_decals.Add(decal))
                Revision++;
        }

        public void Remove(Decal decal)
        {
            if (!_decals.Remove(decal))
                return;

            Revision++;
            DecalsRemoved?.Invoke(this);
        }

        public void RemoveWhere(Predicate<Decal> predicate)
        {
            if (_decals.RemoveWhere(predicate) == 0)
                return;

            Revision++;
            DecalsRemoved?.Invoke(this);
        }
        // Arcane-Edit-End
    }

    [DataRecord]
    public partial record DecalGridChunkCollection(Dictionary<Vector2i, DecalChunk> ChunkCollection);
}
