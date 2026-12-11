using System.Globalization;
using System.Text;
using Content.Client._Arcane.Chat.UI;
using Content.Client.Localizations;
using Content.Goobstation.UIKit.UserInterface.Controls;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Administration.UI;

public sealed partial class AdminAnnounceWindow
{
    private readonly DynamicLocalizationManager _previewLocale = IoCManager.Resolve<DynamicLocalizationManager>();
    private CustomOutputPanel _liveAnnouncementPreview = default!;
    private bool _previewDirty = true;

    public bool CompactAnnouncement => AnnouncementFormat.SelectedId == 1;
    public Color CompactHeadingColor => CompactHeadingColorPicker.Color;
    public Color CompactBodyColor => CompactBodyColorPicker.Color;

    private void InitializeCompactOptions()
    {
        AnnouncementFormat.AddItem(_localization.GetString("admin-announce-format-card"), 0);
        AnnouncementFormat.AddItem(_localization.GetString("admin-announce-format-compact"), 1);
        AnnouncementFormat.SelectId(0);
        CompactHeadingColorPicker.Color = AnnouncementColorPicker.Color;
        CompactBodyColorPicker.Color = AnnouncementCardPresentation.BodyColor;
        CompactHeadingColorPicker.OnColorChanged += _ => _previewDirty = true;
        CompactBodyColorPicker.OnColorChanged += _ => _previewDirty = true;
        AnnouncementFormat.OnItemSelected += args =>
        {
            AnnouncementFormat.SelectId(args.Id);
            var compact = CompactAnnouncement;
            CardPresetOptions.Visible = CardIconOptions.Visible = CardColorOptions.Visible = !compact;
            AnnouncementColorPicker.Visible = !compact && UseCustomAnnouncementColor.Pressed;
            CompactColorOptions.Visible = compact;
            _previewDirty = true;
        };
    }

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
    /// Renders both formats locally using the same chat output as the recipient.
    /// </summary>
    private void RefreshPreview()
    {
        var heading = PreviewLine(Announcer.Text, ChatAnnouncement.MaxHeadingLength);
        var body = PreviewBody();
        _liveAnnouncementPreview.Clear();
        if (CompactAnnouncement)
        {
            var markup = CompactAnnouncementText.Format(heading, body, CompactHeadingColor, CompactBodyColor);
            _liveAnnouncementPreview.AddMessage(FormattedMessage.FromMarkupOrThrow(markup), tagsAllowed: null);
            return;
        }

        var preset = AnnouncementPresetPicker.Preset;
        var accent = AnnouncementColor?.WithAlpha(1f) ?? preset?.Accent ?? Color.White;
        var badge = PreviewLine(AnnouncementBadge.Text, 24) ??
            (preset == null ? string.Empty : _localization.GetString(preset.Badge).ToUpperInvariant());
        var text = new FormattedMessage();
        AnnouncementCardPresentation.AddHeading(text, heading ?? badge, accent);
        text.PushColor(AnnouncementCardPresentation.BodyColor);
        text.AddText(body);
        text.Pop();

        var thumbnail = LargeThumbnailPreview.Texture is { } large
            ? AnnouncementCardPresentation.CreateThumbnail(large, accent, FrameAnnouncementIcon)
            : null;

        _liveAnnouncementPreview.AddCard(text, accent, heading == null ? null : badge, thumbnail,
            SmallThumbnailPreview.Texture, emphasizePortrait: true, frameIcon: FrameAnnouncementIcon, allowBoth: true);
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
