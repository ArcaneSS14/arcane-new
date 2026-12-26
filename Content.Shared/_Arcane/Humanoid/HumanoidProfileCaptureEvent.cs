using Content.Shared.Preferences;

namespace Content.Shared.Humanoid;

[ByRefEvent]
public record struct HumanoidProfileCaptureEvent(HumanoidCharacterProfile Profile);
