using Content.Medical.Common.Surgery.Tools;
using Robust.Shared.GameStates;

namespace Content.Arcane.Shared.Surgery.Tools;

[RegisterComponent, NetworkedComponent]
public sealed partial class SurgeryDefibrillatorComponent : BaseSurgeryToolComponent
{
    public override string ToolName => Loc.GetString("surgery-tool-defibrillator");
}
