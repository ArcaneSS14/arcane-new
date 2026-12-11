using Content.Medical.Common.Surgery.Tools;
using Robust.Shared.Localization;

namespace Content.Medical.Shared.Surgery.Tools;

[RegisterComponent, NetworkedComponent]
public sealed partial class SurgicalImplantToolComponent : BaseSurgeryToolComponent
{
    public override string ToolName => Loc.GetString("arcane-surgery-tool-surgical-implant");
}
