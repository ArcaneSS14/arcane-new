using Content.Shared.Emag.Systems;

namespace Content.Shared._Arcane.Chemistry;

/// <summary>
/// Handles predicted NanoChem reactions to an interaction sequence. Authority is implemented on the server.
/// </summary>
public sealed partial class NanoChemEmagSystem : EntitySystem
{
    [Dependency] private EmagSystem _emag = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NanoChemComponent, GotEmaggedEvent>(OnEmagged);
    }

    private void OnEmagged(Entity<NanoChemComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction)
            || _emag.CheckFlag(ent.Owner, EmagType.Interaction))
            return;

        args.Handled = true;
        var unlocked = new NanoChemUnlockedEvent();
        RaiseLocalEvent(ent.Owner, ref unlocked);
    }
}

/// <summary>
/// Reports a successful interaction sequence before the emag system records its flag.
/// </summary>
[ByRefEvent]
public readonly record struct NanoChemUnlockedEvent;
