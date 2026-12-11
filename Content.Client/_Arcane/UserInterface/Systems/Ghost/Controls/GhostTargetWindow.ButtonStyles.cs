using Content.Shared.Roles;

namespace Content.Client.UserInterface.Systems.Ghost.Controls;

public sealed partial class GhostTargetWindow
{
    // Match the old Arcane ghost-warp palette, not department text colors.
    private static readonly Color LocationWarpColor = Color.FromHex("#9BA3A8");
    private static readonly Color AntagonistWarpColor = Color.FromHex("#B85A63");

    private static readonly Dictionary<string, Color> DepartmentWarpColors = new()
    {
        ["CentralCommand"] = Color.FromHex("#57B85E"),
        ["Command"] = Color.FromHex("#4F8FD6"),
        ["Security"] = Color.FromHex("#D65353"),
        ["Medical"] = Color.FromHex("#60B7E4"),
        ["Engineering"] = Color.FromHex("#D6B93F"),
        ["Cargo"] = Color.FromHex("#D99038"),
        ["Science"] = Color.FromHex("#B15AB5"),
        ["Silicon"] = Color.FromHex("#39B9AD"),
        ["Civilian"] = Color.FromHex("#79B58F"),
        ["Service"] = Color.FromHex("#79B58F"),
        ["Legal"] = Color.FromHex("#EB6B8D"),
        ["Justice"] = Color.FromHex("#D85A7B"),
        ["Specific"] = LocationWarpColor,
        ["GhostRoles"] = LocationWarpColor,
    };

    private static Color GetDepartmentWarpColor(DepartmentPrototype department) =>
        DepartmentWarpColors.GetValueOrDefault(department.ID, department.Color);
}
