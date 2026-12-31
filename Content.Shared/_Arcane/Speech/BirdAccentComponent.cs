using Content.Shared.Speech.Components;
using Robust.Shared.GameStates;

namespace Content.Shared._Arcane.Speech;

[RegisterComponent, NetworkedComponent]
[Access(typeof(BirdAccentSystem))]
public sealed partial class BirdAccentComponent : BaseAccentComponent;