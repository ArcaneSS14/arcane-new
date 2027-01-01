using Content.Server.Administration.Systems;
using Content.Server.Antag;
using Content.Server.GameTicking.Rules;
using Content.Server.GameTicking.Rules.Components;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.Database;
using Content.Shared.Veil.Cult.Components;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.Veil.Cult;

public sealed partial class VeilCultAdminVerbSystem : EntitySystem
{
    [Dependency] private ServerAntagSelectionSystem _antag = default!;
    [Dependency] private VeilCultRuleSystem _cult = default!;

    private static readonly EntProtoId VeilCultRule = "VeilCult";
    private static readonly ProtoId<AntagSpecifierPrototype> VeilCultistAntag = "VeilCultist";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GetAntagVerbsEvent>(OnGetAntagVerbs);
    }

    private void OnGetAntagVerbs(ref GetAntagVerbsEvent args)
    {
        var target = args.Target;
        var session = args.Session;
        var name = Loc.GetString("admin-verb-text-make-veil-cultist");

        args.Verbs.Verbs.Add(new Verb
        {
            Text = name,
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/Interface/Misc/job_icons.rsi"), "Syndicate"),
            Act = () =>
            {
                if (!Exists(target) || HasComp<VeilCultistComponent>(target))
                    return;

                if (_cult.GetActiveRule() is { } cult &&
                    TryComp<AntagSelectionComponent>(cult.Owner, out var selection) &&
                    _antag.IsPlayerAnyAntag((cult.Owner, selection), session))
                    return;

                _antag.ForceMakeAntag<VeilCultRuleComponent>(session, VeilCultRule, VeilCultistAntag);
            },
            Impact = LogImpact.High,
            Message = Loc.GetString("admin-verb-make-veil-cultist"),
        });
    }
}
