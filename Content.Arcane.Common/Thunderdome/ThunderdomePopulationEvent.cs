namespace Content.Arcane.Common.Thunderdome;

[Serializable, NetSerializable]
public sealed class ThunderdomePopulationEvent(int count) : EntityEventArgs
{
    public int Count { get; } = count;
}
