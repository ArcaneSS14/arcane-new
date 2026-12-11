namespace Content.Arcane.Client.RoundIntro;

/// <summary>
///     Draws either the dark vignette backdrop (Layer 0) or the breathing horizontal role beam (Layer 1).
/// </summary>
public sealed partial class RoundIntroBackdropControl : Control
{
    private static readonly ProtoId<ShaderPrototype> ShaderId = "ArcaneRoundIntroBackdrop";

    [Dependency] private IPrototypeManager _prototypes = default!;

    private ShaderInstance? _shader;

    public float Layer { get; set; }
    public float BackdropAlpha { get; set; }
    public Color BeamColor { get; set; } = Color.White;
    public float BeamExpand { get; set; }
    public float BeamIntensity { get; set; }
    public float BeamCenterY { get; set; } = 0.48f;
    public float BeamHalfHeight { get; set; } = 0.155f;

    public RoundIntroBackdropControl()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Ignore;
    }

    public void DisposeShader()
    {
        _shader?.Dispose();
        _shader = null;
    }

    [Obsolete("Use DisposeResources")]
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            DisposeShader();

        base.Dispose(disposing);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (BackdropAlpha <= 0.001f)
            return;

        var isBeam = Layer >= 0.5f;
        if (isBeam && (BeamIntensity <= 0.001f || BeamExpand <= 0.001f))
            return;

        if (!_prototypes.HasIndex(ShaderId))
        {
            if (!isBeam)
                handle.DrawRect(PixelSizeBox, Color.FromHex("#07080D").WithAlpha(Math.Clamp(BackdropAlpha, 0f, 1f)));
            return;
        }

        _shader ??= _prototypes.Index(ShaderId).InstanceUnique();
        _shader.SetParameter("uLayer", Layer);
        _shader.SetParameter("uBackdropAlpha", Math.Clamp(BackdropAlpha, 0f, 1f));
        _shader.SetParameter("uBeamColor", new Vector3(BeamColor.R, BeamColor.G, BeamColor.B));
        _shader.SetParameter("uBeamExpand", Math.Clamp(BeamExpand, 0f, 1f));
        _shader.SetParameter("uBeamIntensity", Math.Max(0f, BeamIntensity));
        _shader.SetParameter("uBeamCenterY", Math.Clamp(BeamCenterY, 0.05f, 0.95f));
        _shader.SetParameter("uBeamHalfHeight", Math.Clamp(BeamHalfHeight, 0.04f, 0.45f));
        _shader.SetParameter("uResolutionY", Math.Max(1f, PixelHeight));

        handle.UseShader(_shader);
        handle.DrawTextureRect(Texture.White, PixelSizeBox);
        handle.UseShader(null);
    }
}
