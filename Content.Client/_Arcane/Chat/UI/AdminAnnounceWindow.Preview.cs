using System.Globalization;
using System.Text;
using Content.Client._Arcane.Chat.UI;
using Content.Client.Localizations;
using Content.Goobstation.UIKit.UserInterface.Controls;
using Content.Shared.Administration;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Administration.UI;

public sealed partial class AdminAnnounceWindow
{
    private readonly DynamicLocalizationManager _previewLocale = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly IResourceCache _previewResources = IoCManager.Resolve<IResourceCache>();
    private CustomOutputPanel _liveAnnouncementPreview = default!;
    private bool _previewDirty = true;

    private void InitializePreview()
    {
        _liveAnnouncementPreview = new CustomOutputPanel
        {
            HorizontalExpand = true,
            MinHeight = 110,
            MaxHeight = 110,
            CanKeyboardFocus = false,
            ScrollFollowing = false,
            StyleBoxOverride = new StyleBoxFlat(Color.Transparent),
        };
        AnnouncementPreviewHost.AddChild(_liveAnnouncementPreview);

        Announcer.OnTextChanged += _ => _previewDirty = true;
        AnnouncementBadge.OnTextChanged += _ => _previewDirty = true;
        Announcement.OnTextChanged += _ => _previewDirty = true;
        AnnouncementPresetPicker.OnItemSelected += _ => _previewDirty = true;
        ShowAnnouncementIconFrame.OnToggled += _ => _previewDirty = true;
        UseCustomAnnouncementColor.OnToggled += _ => _previewDirty = true;
        AnnouncementColorPicker.OnColorChanged += _ => _previewDirty = true;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _previewLocale.CultureChanged += OnPreviewCultureChanged;
        _previewDirty = true;
    }

    protected override void ExitedTree()
    {
        _previewLocale.CultureChanged -= OnPreviewCultureChanged;
        base.ExitedTree();
    }

    private void OnPreviewCultureChanged(CultureInfo previous, CultureInfo current) => _previewDirty = true;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_previewDirty || !VisibleInTree)
            return;

        _previewDirty = false;
        RefreshPreview();
    }

    /// <summary>
    /// Renders the draft with the chat card control, without sending any network message.
    /// </summary>
    private void RefreshPreview()
    {
        var fallback = AnnounceMethod.SelectedMetadata is AdminAnnounceType.Server
            ? AnnouncementKind.Server
            : AnnouncementKind.Custom;
        var preset = AnnouncementPresetPicker.Preset;
        var accent = AnnouncementColor?.WithAlpha(1f) ?? preset?.Accent ?? Color.White;
        var badge = PreviewLine(AnnouncementBadge.Text, 24) ??
            (preset == null ? string.Empty : _localization.GetString(preset.Badge).ToUpperInvariant());
        var heading = PreviewLine(Announcer.Text, 80);

        var text = new FormattedMessage();
        AnnouncementCardPresentation.AddHeading(text, heading ?? badge, accent);
        text.PushColor(AnnouncementCardPresentation.BodyColor);
        text.AddText(PreviewBody());
        text.Pop();

        var stock = SelectedIconMode != AnnouncementIconMode.None
            ? AnnouncementCardPresentation.GetIcon(_previewResources, preset?.ID ?? AnnouncementPresetPrototype.DefaultFor(fallback).Id)
            : null;
        var (thumbnail, icon, large) = AnnouncementCardPresentation.ResolveMedia(SelectedIconMode, ThumbnailPreview.Texture, stock, accent, FrameAnnouncementIcon);

        _liveAnnouncementPreview.Clear();
        _liveAnnouncementPreview.AddCard(text, accent, heading == null ? null : badge, thumbnail, icon, large, frameIcon: FrameAnnouncementIcon);
    }

    private string PreviewBody()
    {
        // Bound work while someone is typing, without cutting a UTF-16 surrogate pair.
        const int limit = 320;
        var rope = Announcement.TextRope;
        var length = Rope.CalcTotalLength(rope);
        var count = length > limit && char.IsLowSurrogate(Rope.Index(rope, limit)) ? limit - 1 : limit;
        var body = length > limit ? Rope.Collapse(Rope.Split(rope, count).left) + "…" : Rope.Collapse(rope);
        return string.IsNullOrWhiteSpace(body)
            ? _localization.GetString("admin-announce-announcement-placeholder")
            : body;
    }

    private static string? PreviewLine(string value, int limit)
    {
        var line = new StringBuilder(limit);
        foreach (var rune in value.Trim().EnumerateRunes())
        {
            if (line.Length + rune.Utf16SequenceLength > limit)
                break;

            line.Append(Rune.IsControl(rune) ? " " : rune.ToString());
        }

        return line.ToString().Trim() is { Length: > 0 } text ? text : null;
    }
}
