using Content.Shared.Body;

namespace Content.Trauma.Shared.Body.Chips;

public sealed partial class OrganChipSystem
{
    public static readonly ProtoId<OrganCategoryPrototype> Neurodock = "Neurodock";

    public bool SetStartingNeurodock(EntityUid body, EntProtoId prototype)
    {
        var old = _body.GetOrgan(body, Neurodock);
        if (old is not { } current)
            return false; // Neither create an extra cavity nor implant this into a non-humanoid.
        if (Prototype(current)?.ID == prototype.Id)
            return true;

        var replacement = PredictedSpawnNextToOrDrop(prototype, body);
        if (!_body.ReplaceOrgan(body, replacement))
        {
            _body.InsertOrgan(body, current);
            Del(replacement);
            return false;
        }

        // Normal surgery and role changes never discard chips already in a removed implant.
        if (!_containerQuery.TryComp(current, out var container) || container.Container.Count == 0)
            QueueDel(current);

        return true;
    }
}
