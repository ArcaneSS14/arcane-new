namespace Content.Shared.Access.Components;

public sealed partial class IdCardComponent
{
    /// <summary>
    /// The literal override, if any, rather than the translated job title.
    /// </summary>
    public string? CustomJobTitle => _jobTitle;
}
