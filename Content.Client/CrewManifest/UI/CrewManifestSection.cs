using Content.Shared.CrewManifest;
using Content.Shared.StatusIcon;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using System.Numerics;
using Content.Shared.Roles;
// Arcane-Start
using Content.Client._Arcane.PDA;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
// Arcane-End

namespace Content.Client.CrewManifest.UI;

public sealed class CrewManifestSection : BoxContainer
{
    // Arcane-Start
    private const float ManifestIconSize = 14f;

    private readonly PdaCopyIcons _copyIcons;
    private readonly List<Action> _refreshCopyVisuals = new();
    // Arcane-End

    public CrewManifestSection(
        IPrototypeManager prototypeManager,
        SpriteSystem spriteSystem,
        IClipboardManager clipboardManager, // Arcane
        DepartmentPrototype section,
        List<CrewManifestEntry> entries)
    {
        // Arcane-Start
        _copyIcons = PdaCopyIcons.Load(IoCManager.Resolve<IResourceCache>());
        // Arcane-End

        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Margin = new Thickness(0, 6, 0, 2); // Arcane

        // Arcane-Edit-Start: card-style department header and entry rows
        var header = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            Margin = new Thickness(0, 0, 8, 4),
        };
        header.AddChild(new PanelContainer
        {
            SetWidth = 4,
            VerticalExpand = true,
            Margin = new Thickness(0, 2, 8, 2),
            PanelOverride = new StyleBoxFlat(section.Color),
        });
        header.AddChild(new Label
        {
            Text = Loc.GetString(section.Name),
            StyleClasses = { "LabelHeading" },
            VerticalAlignment = VAlignment.Center,
            HorizontalExpand = true,
        });
        header.AddChild(new Label
        {
            Text = Loc.GetString("crew-manifest-section-count", ("count", entries.Count)),
            StyleClasses = { "LabelSubText" },
            VerticalAlignment = VAlignment.Center,
        });
        AddChild(header);

        foreach (var entry in entries)
        {
            AddChild(CreateEntry(prototypeManager, spriteSystem, clipboardManager, section.Color, entry));
        }
        // Arcane-Edit-End
    }

    // Arcane-Start
    private Control CreateEntry(
        IPrototypeManager prototypeManager,
        SpriteSystem spriteSystem,
        IClipboardManager clipboardManager,
        Color departmentColor,
        CrewManifestEntry entry)
    {
        var card = new PanelContainer
        {
            StyleClasses = { "BackgroundDark" },
            HorizontalExpand = true,
            Margin = new Thickness(0, 0, 8, 4),
        };

        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            Margin = new Thickness(0, 4, 8, 4),
        };

        row.AddChild(new PanelContainer
        {
            SetWidth = 4,
            VerticalExpand = true,
            Margin = new Thickness(0, 0, 8, 0),
            PanelOverride = new StyleBoxFlat(departmentColor),
        });

        if (prototypeManager.TryIndex<JobIconPrototype>(entry.JobIcon, out var jobIcon))
        {
            row.AddChild(new TextureRect
            {
                TextureScale = new Vector2(2, 2),
                VerticalAlignment = VAlignment.Center,
                Texture = spriteSystem.Frame0(jobIcon.Icon),
                Margin = new Thickness(0, 0, 8, 0),
            });
        }

        var jobLabel = new Label
        {
            Text = entry.JobTitle,
            StyleClasses = { "LabelKeyText" },
            VerticalAlignment = VAlignment.Center,
        };
        var nameLabel = new Label
        {
            Text = entry.Name,
            StyleClasses = { "LabelSubText" },
            VerticalAlignment = VAlignment.Center,
            Align = Label.AlignMode.Right,
            ClipText = true,
            HorizontalExpand = true,
        };

        var titleButton = CreateCopyCell(jobLabel, entry.JobTitle, clipboardManager);
        titleButton.HorizontalExpand = false;
        var nameButton = CreateCopyCell(nameLabel, entry.Name, clipboardManager);
        nameButton.Margin = new Thickness(8, 0, 0, 0);

        row.AddChild(titleButton);
        row.AddChild(nameButton);
        card.AddChild(row);
        return card;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        RefreshCopyVisuals();
    }

    internal void RefreshCopyVisuals()
    {
        foreach (var refresh in _refreshCopyVisuals)
            refresh();
    }

    private Color GetIconTint()
    {
        return PdaInteriorTheme.TryGetAncestorPalette(this, out var palette) ? palette.Fg : Color.White;
    }

    /// <summary>
    ///     Wraps a manifest cell in a button that copies <paramref name="text"/> on click and
    ///     shows CRT-themed copy, hover, and confirmation feedback next to the cell content.
    /// </summary>
    private ContainerButton CreateCopyCell(Control content, string text, IClipboardManager clipboard)
    {
        var icon = new TextureRect
        {
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };

        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
        };
        row.AddChild(content);
        row.AddChild(icon);

        var button = new ContainerButton
        {
            HorizontalExpand = true,
        };
        button.AddChild(row);

        _refreshCopyVisuals.Add(PdaCopyFeedback.Attach(
            button,
            icon,
            () => text,
            clipboard,
            _copyIcons,
            GetIconTint,
            iconSize: ManifestIconSize,
            idleAlpha: 0.48f,
            showFailureOnEmpty: true));

        return button;
    }
    // Arcane-End
}
