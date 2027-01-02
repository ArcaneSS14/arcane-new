// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.AlertLevel;
using Content.Shared.Roles;

namespace Content.Arcane.Server.Greenshift;

[RegisterComponent]
public sealed partial class GreenshiftSecurityRuleComponent : Component
{
    [DataField(required: true)]
    public ProtoId<DepartmentPrototype> Department;

    [DataField(required: true)]
    public HashSet<ProtoId<AlertLevelPrototype>> ConsoleAlertLevels = [];

    [DataField(required: true)]
    public EntProtoId SafeParent;

    [DataField(required: true)]
    public EntProtoId EmptySafe;

    [DataField]
    public Dictionary<EntProtoId, EntProtoId> TrainingReplacements = new();

    [DataField]
    public HashSet<EntProtoId> PreservedParents = [];

    [DataField]
    public HashSet<EntProtoId> RestrictedParents = [];
}
