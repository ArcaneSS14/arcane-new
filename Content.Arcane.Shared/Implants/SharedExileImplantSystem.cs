// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Content.Shared.Whitelist;

namespace Content.Arcane.Shared.Implants;

public sealed partial class SharedExileImplantSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    // Avoid a module dependency on the Lavaland shuttle implementation.
    private readonly EntityWhitelist _consoles = new()
    {
        Components = ["DockingConsole", "SalvageExpeditionConsole"]
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ExileImplantedComponent, UserOpenActivatableUIAttemptEvent>(OnUserOpenUIAttempt);
    }

    private void OnUserOpenUIAttempt(Entity<ExileImplantedComponent> ent, ref UserOpenActivatableUIAttemptEvent args)
    {
        if (!_whitelist.IsWhitelistPass(_consoles, args.Target))
            return;

        args.Cancel();

        if (!args.Silent)
            _popup.PopupClient(Loc.GetString("exile-implant-shuttle-console-locked"), args.Target, ent, PopupType.MediumCaution);
    }
}
