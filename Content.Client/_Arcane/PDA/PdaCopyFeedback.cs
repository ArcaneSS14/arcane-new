using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.PDA;

/// <summary>
/// Cached UI textures reused by copy-to-clipboard controls inside PDA views.
/// </summary>
internal readonly record struct PdaCopyIcons(Texture Copy, Texture Copied, Texture Failed)
{
    private static readonly ResPath ManifestRsiPath = new("/Textures/_Arcane/Interface/crew_manifest.rsi");
    private static readonly ResPath FailedIconPath = new("/Textures/Interface/Nano/cross.svg.png");

    /// <summary>
    /// Loads the copy, confirmation check, and error icon textures from <paramref name="cache"/>.
    /// </summary>
    public static PdaCopyIcons Load(IResourceCache cache)
    {
        var manifestRsi = cache.GetResource<RSIResource>(ManifestRsiPath).RSI;
        var failed = cache.GetResource<TextureResource>(FailedIconPath).Texture;

        return new PdaCopyIcons(
            manifestRsi["copy"].Frame0,
            manifestRsi["copied"].Frame0,
            failed);
    }
}

/// <summary>
/// Attaches CRT-aware hover, cursor, and click confirmation feedback to copyable PDA rows.
/// </summary>
internal static class PdaCopyFeedback
{
    private static readonly Color CopiedBackground = Color.LimeGreen.WithAlpha(0.35f);
    private static readonly TimeSpan CopiedFeedbackDuration = TimeSpan.FromSeconds(0.75);

    /// <summary>
    /// Wires clipboard copy behavior and visual feedback onto <paramref name="button"/> and <paramref name="icon"/>, returning a theme refresh callback.
    /// </summary>
    public static Action Attach(
        ContainerButton button,
        TextureRect icon,
        Func<string?> textProvider,
        IClipboardManager clipboard,
        PdaCopyIcons icons,
        Func<Color> tintProvider,
        float iconSize = 14f,
        float idleAlpha = 0.48f,
        float rightPadding = 0f,
        bool showFailureOnEmpty = true)
    {
        var background = new StyleBoxFlat(Color.Transparent);
        if (rightPadding > 0f)
            background.ContentMarginRightOverride = rightPadding;

        button.StyleBoxOverride = background;
        icon.VerticalAlignment = Control.VAlignment.Center;

        var hovered = false;
        var flashing = false;
        var pressNumber = 0UL;

        void SetIcon(Texture texture)
        {
            icon.Texture = texture;
            icon.TextureScale = new Vector2(iconSize / texture.Width, iconSize / texture.Height);
        }

        void ResetVisuals()
        {
            var hasText = !string.IsNullOrWhiteSpace(textProvider());
            button.DefaultCursorShape = hasText || showFailureOnEmpty
                ? Control.CursorShape.Hand
                : Control.CursorShape.Arrow;

            var tint = tintProvider();
            var hoverAlpha = PdaInteriorTheme.IsDark(tint) ? 0.14f : 0.08f;
            background.BackgroundColor = hovered && (hasText || showFailureOnEmpty)
                ? tint.WithAlpha(hoverAlpha)
                : Color.Transparent;
            icon.Modulate = hovered ? tint : tint.WithAlpha(idleAlpha);
        }

        SetIcon(icons.Copy);
        ResetVisuals();

        button.OnMouseEntered += _ =>
        {
            hovered = true;
            if (!flashing)
                ResetVisuals();
        };

        button.OnMouseExited += _ =>
        {
            hovered = false;
            if (!flashing)
                ResetVisuals();
        };

        button.OnPressed += _ =>
        {
            var text = textProvider();
            var copied = !string.IsNullOrWhiteSpace(text);
            if (!copied && !showFailureOnEmpty)
                return;

            if (copied)
                clipboard.SetText(text!);

            var currentPress = ++pressNumber;
            flashing = true;
            background.BackgroundColor = copied ? CopiedBackground : Color.Transparent;
            SetIcon(copied ? icons.Copied : icons.Failed);
            icon.Modulate = copied ? tintProvider() : Color.White;

            Timer.Spawn(CopiedFeedbackDuration, () =>
            {
                if (currentPress != pressNumber || button.Disposed || icon.Disposed)
                    return;

                flashing = false;
                SetIcon(icons.Copy);
                ResetVisuals();
            });
        };

        return () =>
        {
            if (!flashing)
                ResetVisuals();
        };
    }
}
