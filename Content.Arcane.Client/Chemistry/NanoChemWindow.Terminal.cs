using System.Linq;
using Content.Arcane.Shared.Chemistry;
using Content.Client.Chemistry.EntitySystems;
using Content.Client.Message;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Metabolism;
using Robust.Shared.Graphics.RSI;

namespace Content.Arcane.Client.Chemistry;

public sealed partial class NanoChemWindow
{
    private const int CatalogPageSize = 48;
    private readonly HashSet<string> _favorites = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _preferredRecipes = new(StringComparer.Ordinal);
    private readonly Stack<(string? Reagent, Vector2 Scroll)> _catalogBack = new();
    private readonly List<TerminalCard> _tabs = new();
    private readonly List<Label> _tabLabels = new();
    private static readonly (string Key, string Icon)[] TabPresentation =
    [
        ("catalog", "menu_book"),
        ("calculator", "calculate"),
        ("synthesis", "account_tree"),
        ("favorites", "star"),
        ("settings", "settings"),
    ];
    private readonly List<TerminalCard> _categoryCards = new();
    private readonly Dictionary<string, (NanoChemPlanSolver.Step Step, int Number)> _stages = new();
    private readonly Dictionary<string, ReactionPrototype[]> _production = new();
    private readonly Dictionary<string, ReactionPrototype[]> _uses = new();
    private readonly Dictionary<string, Texture> _methodIcons = new();
    private ReagentPrototype[] _entries = [];
    private NanoChemTab _activeTab;
    private string? _selectedGroup;
    private string? _catalogReagent;
    private string? _synthesisReagent;
    private int _catalogOffset;
    private float _catalogSearchDelay;
    private int _favoritesOffset;
    private int _graphRevision;
    private NanoChemSynthesisGraph _graph = default!;
    private Texture _beakerGlass = default!;
    private Color ReagentColor(string id) =>
        _prototypes.TryIndex<ReagentPrototype>(id, out var reagent) ? reagent.SubstanceColor : Color.White;

    private void InitializeTerminal()
    {
        TerminalHeader.PanelOverride = PanelStyle("#28221E", "#725037");
        var sprites = _entities.System<SpriteSystem>();
        _beakerGlass = sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath("/Textures/Objects/Specific/Chemistry/beaker.rsi"), "beaker"));

        foreach (var (key, icon) in TabPresentation)
        {
            var tab = (NanoChemTab) _tabs.Count;
            var content = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
            content.AddChild(NanoChemIcons.Glyph(icon, 22));
            var caption = new Label { Text = L(key), Align = Label.AlignMode.Center };
            content.AddChild(caption);
            _tabLabels.Add(caption);
            var card = Clickable(content, () => SwitchTab(tab));
            card.HorizontalExpand = true;
            card.MinHeight = 50;
            Navigation.AddChild(card);
            _tabs.Add(card);
        }

        CatalogQuery.OnTextChanged += _ =>
        {
            ClearQuery.Visible = CatalogQuery.Text.Length != 0;
            _catalogOffset = 0;
            _catalogReagent = null;
            _catalogBack.Clear();
            if (!_applyingWorkspace)
            {
                _catalogSearchDelay = 0.1f;
                QueueWorkspaceSave();
            }
        };
        ClearQuery.OnPressed += _ =>
        {
            CatalogQuery.Text = string.Empty;
            ClearQuery.Visible = false;
            _catalogOffset = 0;
            _catalogReagent = null;
            _catalogBack.Clear();
            RenderCatalog();
            CatalogQuery.GrabKeyboardFocus();
        };

        _graph = new NanoChemSynthesisGraph(L("reset-view"))
        {
            HorizontalExpand = true, VerticalExpand = true,
            ZoomInText = L("zoom-in"), ZoomOutText = L("zoom-out"),
            FoldText = L("fold"), UnfoldText = L("unfold"),
        };
        _graph.NodeSelected += node =>
        {
            OpenStage(node);
            SaveWorkspaceNow();
        };
        InitializeEquipment();
        GraphHost.AddChild(_graph);
        SwitchTab(NanoChemTab.Catalog);
    }

    private void SwitchTab(NanoChemTab tab)
    {
        _activeTab = tab;
        EquipmentBar.Visible = tab is NanoChemTab.Calculator or NanoChemTab.Synthesis;
        CatalogPage.Visible = tab == NanoChemTab.Catalog;
        CalculatorPage.Visible = tab == NanoChemTab.Calculator;
        SynthesisPage.Visible = tab == NanoChemTab.Synthesis;
        FavoritesPage.Visible = tab == NanoChemTab.Favorites;
        SettingsPage.Visible = tab == NanoChemTab.Settings;
        for (var i = 0; i < _tabs.Count; i++)
            _tabs[i].SetActive(i == (int) tab);
        UpdateFooter();
        if (tab == NanoChemTab.Synthesis)
            RenderSynthesis();
        SaveWorkspaceNow();
    }

    private void RefreshTerminalCatalog(bool render = true)
    {
        _entries = _allowedReagents.Select(id => _prototypes.TryIndex<ReagentPrototype>(id, out var reagent) ? reagent : null)
            .OfType<ReagentPrototype>().OrderBy(reagent => reagent.LocalizedName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        _production.Clear();
        foreach (var group in _recipes.SelectMany(recipe => recipe.Products.Where(product => product.Value > 0)
                         .Select(product => (product.Key.Id, Recipe: recipe)))
                     .GroupBy(entry => entry.Id, StringComparer.Ordinal))
            _production.Add(group.Key, group.Select(entry => entry.Recipe)
                .OrderBy(recipe => !string.Equals(recipe.ID, group.Key, StringComparison.Ordinal))
                .ThenBy(recipe => recipe.Source)
                .ThenByDescending(recipe => recipe.Priority)
                .ThenBy(recipe => recipe.Products.Count(product => product.Value > 0) > 1)
                .ThenBy(recipe => recipe.MixingCategories is { Count: > 0 })
                .ThenBy(recipe => recipe.ID, StringComparer.Ordinal).ToArray());

        _uses.Clear();
        foreach (var group in _recipes.SelectMany(recipe => recipe.Reactants.Where(input => input.Value.Amount > 0)
                         .Select(input => (input.Key.Id, Recipe: recipe)))
                     .GroupBy(entry => entry.Id, StringComparer.Ordinal))
            _uses.Add(group.Key, group.Select(entry => entry.Recipe).ToArray());

        var groups = _entries.Select(reagent => reagent.Group.Id).Distinct().OrderBy(GroupName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        if (_catalogReagent != null && !_allowedReagents.Contains(_catalogReagent)) _catalogReagent = null;
        if (_selectedGroup != null && !groups.Contains(_selectedGroup)) _selectedGroup = null;
        if (_synthesisReagent != null && !_allowedReagents.Contains(_synthesisReagent)) _synthesisReagent = null;
        foreach (var (id, recipe) in _preferredRecipes.ToArray())
        {
            if (!_production.TryGetValue(id, out var reactions) || !reactions.Any(candidate => candidate.ID == recipe))
                _preferredRecipes.Remove(id);
        }

        if (render)
        {
            RenderCategories(groups);
            RenderCatalog();
            RenderFavorites();
        }
    }

    private void RenderCategories(IEnumerable<string>? groups = null)
    {
        groups ??= _entries.Select(reagent => reagent.Group.Id).Distinct().OrderBy(GroupName, StringComparer.CurrentCultureIgnoreCase);
        Categories.Children.Clear();
        _categoryCards.Clear();
        AddCategory(null);
        foreach (var group in groups)
            AddCategory(group);
    }

    private void AddCategory(string? group)
    {
        var index = _categoryCards.Count;
        var card = Clickable(new Label
        {
            Text = group == null ? L("all") : GroupName(group),
            HorizontalAlignment = HAlignment.Left,
        }, () =>
        {
            _selectedGroup = group;
            _catalogReagent = null;
            _catalogOffset = 0;
            _catalogBack.Clear();
            for (var i = 0; i < _categoryCards.Count; i++)
                _categoryCards[i].SetActive(i == index);
            RenderCatalog();
        });
        card.SetActive(group == _selectedGroup);
        _categoryCards.Add(card);
        Categories.AddChild(card);
    }

    private static string GroupName(string id) =>
        Loc.TryGetString("nanochem-group-" + id.ToLowerInvariant(), out var name) ? name : L("group-unknown");
    private static string L(string key) => Loc.GetString("nanochem-" + key);

    private void UpdateCatalogSearch(float deltaSeconds)
    {
        if (_catalogSearchDelay <= 0)
            return;

        _catalogSearchDelay -= deltaSeconds;
        if (_catalogSearchDelay <= 0)
            RenderCatalog();
    }

    private void RenderCatalog(Vector2? restore = null)
    {
        _catalogSearchDelay = 0;
        CatalogContent.Children.Clear();
        if (_catalogReagent is { } id && _allowedReagents.Contains(id) && _prototypes.TryIndex<ReagentPrototype>(id, out var entry))
        {
            RenderReagent(entry);
        }
        else
        {
            var query = CatalogQuery.Text.Trim();
            var matches = _entries.Where(reagent => (_selectedGroup == null || reagent.Group.Id == _selectedGroup)
                      && reagent.LocalizedName.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            CatalogContent.AddChild(Section(_selectedGroup == null ? L("all") : GroupName(_selectedGroup)));
            _catalogOffset = Math.Clamp(_catalogOffset, 0, Math.Max(0, (matches.Length - 1) / CatalogPageSize * CatalogPageSize));
            if (matches.Length == 0)
                CatalogContent.AddChild(Wrap(L("no-results")));
            else
                CatalogContent.AddChild(CardGrid(matches.Skip(_catalogOffset).Take(CatalogPageSize)));
            if (matches.Length > CatalogPageSize)
                CatalogContent.AddChild(PageControls(matches.Length, _catalogOffset, offset =>
                {
                    _catalogOffset = offset;
                    RenderCatalog();
                }));
        }
        CatalogScroll.SetScrollValue(restore ?? Vector2.Zero);
        QueueWorkspaceSave();
    }

    private void RenderFavorites()
    {
        FavoritesContent.Children.Clear();
        FavoritesContent.AddChild(Section(L("favorites")));
        var pinned = _entries.Where(reagent => _favorites.Contains(reagent.ID)).ToArray();
        _favoritesOffset = Math.Clamp(_favoritesOffset, 0, Math.Max(0, (pinned.Length - 1) / CatalogPageSize * CatalogPageSize));
        FavoritesContent.AddChild(pinned.Length == 0
            ? Wrap(L("favorites-empty"))
            : CardGrid(pinned.Skip(_favoritesOffset).Take(CatalogPageSize)));
        if (pinned.Length > CatalogPageSize)
            FavoritesContent.AddChild(PageControls(pinned.Length, _favoritesOffset, offset =>
            {
                _favoritesOffset = offset;
                RenderFavorites();
            }));
    }

    private static BoxContainer PageControls(int count, int offset, Action<int> select)
    {
        var bar = new BoxContainer { SeparationOverride = 4, HorizontalAlignment = HAlignment.Center };
        AddArrow("chevron_left", -CatalogPageSize, offset == 0);
        bar.AddChild(new Label
        {
            Text = Loc.GetString("nanochem-page", ("current", offset / CatalogPageSize + 1),
                ("total", (count + CatalogPageSize - 1) / CatalogPageSize)),
            VerticalAlignment = VAlignment.Center,
        });
        AddArrow("chevron_right", CatalogPageSize, offset + CatalogPageSize >= count);
        return bar;

        void AddArrow(string icon, int delta, bool disabled)
        {
            var button = new NanoChemIcons.IconButton(icon, L(delta < 0 ? "previous" : "next"))
            {
                Disabled = disabled, MinWidth = 28,
            };
            button.OnPressed += _ => select(offset + delta);
            bar.AddChild(button);
        }
    }

    private GridContainer CardGrid(IEnumerable<ReagentPrototype> entries)
    {
        var grid = new GridContainer { Columns = 2, HSeparationOverride = 5, VSeparationOverride = 5 };
        foreach (var entry in entries)
        {
            var content = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 1,
            };
            var beaker = Beaker(entry.ID, 43);
            beaker.HorizontalAlignment = HAlignment.Center;
            content.AddChild(beaker);
            content.AddChild(new Label
            {
                Text = entry.LocalizedName, ClipText = true, Align = Label.AlignMode.Center,
                FontColorOverride = Color.FromHex("#F7EBDA"),
            });
            content.AddChild(new Label { Text = GroupName(entry.Group.Id), FontColorOverride = Muted, Align = Label.AlignMode.Center });
            var card = Clickable(content, () => OpenReagent(entry.ID));
            card.HorizontalExpand = true;
            card.MinHeight = 87;
            card.ToolTip = entry.LocalizedName;
            grid.AddChild(card);
        }
        return grid;
    }

    private void OpenReagent(string id)
    {
        if (!_allowedReagents.Contains(id))
            return;
        if (_catalogReagent != id)
            _catalogBack.Push((_catalogReagent, CatalogScroll.GetScrollValue()));
        _catalogReagent = id;
        SwitchTab(NanoChemTab.Catalog);
        RenderCatalog();
    }

    private void RenderReagent(ReagentPrototype entry)
    {
        var id = entry.ID;
        var bar = new BoxContainer { SeparationOverride = 5 };
        var back = new NanoChemIcons.IconButton("arrow_back", label: L("back"));
        back.OnPressed += _ =>
        {
            if (_catalogBack.TryPop(out var previous))
            {
                _catalogReagent = previous.Reagent;
                RenderCatalog(previous.Scroll);
            }
            else
            {
                _catalogReagent = null;
                RenderCatalog();
            }
        };
        bar.AddChild(back);
        var favorite = Clickable(NanoChemIcons.Glyph(_favorites.Contains(id) ? "star" : "star_border"), () =>
        {
            if (!_favorites.Remove(id) && _favorites.Count < NanoChemWorkspace.MaximumFavorites)
                _favorites.Add(id);
            RenderCatalog(CatalogScroll.GetScrollValue());
            RenderFavorites();
            SaveWorkspaceNow();
        });
        favorite.ToolTip = L(_favorites.Contains(id) ? "unpin" : "pin");
        bar.AddChild(favorite);
        if (_catalog.Any(candidate => candidate.Id == id))
        {
            var calc = new Button { Text = L("to-calculator") };
            calc.OnPressed += _ => { SwitchTab(NanoChemTab.Calculator); ShowPicker(true, id); };
            bar.AddChild(calc);
        }
        CatalogContent.AddChild(bar);
        var identity = new BoxContainer { SeparationOverride = 12, Margin = new Thickness(9, 6) };
        identity.AddChild(Beaker(id, 66));
        var summary = Stack();
        summary.HorizontalExpand = true;
        summary.AddChild(new Label { Text = entry.LocalizedName, StyleClasses = { "LabelHeading" }, FontColorOverride = Amber });
        summary.AddChild(new Label { Text = GroupName(entry.Group.Id), FontColorOverride = Muted });
        summary.AddChild(Wrap(entry.LocalizedDescription));
        if (!string.IsNullOrWhiteSpace(entry.LocalizedPhysicalDescription))
            summary.AddChild(Wrap(Loc.GetString("nanochem-appearance", ("value", entry.LocalizedPhysicalDescription)), Muted));
        identity.AddChild(summary);
        CatalogContent.AddChild(Backed(identity, DarkCard));

        CatalogContent.AddChild(Section(L("production")));
        if (_production.TryGetValue(id, out var reactions))
        {
            for (var i = 0; i < reactions.Length; i++)
                CatalogContent.AddChild(RouteCard(reactions[i], id, i + 1));
        }

        var guide = _entities.System<ChemistryGuideDataSystem>();
        var resource = guide.GetReagentSources(id);
        var sourceCount = 0;
        foreach (var source in resource)
        {
            if (source is ReagentEntitySourceData entity &&
                entity.Solution.Contents.All(product => _usableReagents.Contains(product.Reagent.Prototype)))
            {
                var panel = Stack(7);
                var texture = _entities.System<SpriteSystem>().GetPrototypeIcon(entity.SourceEntProto).GetFrame(RsiDirection.South, 0);
                panel.AddChild(Method(entity.SourceEntProto.Name, texture, accent: Amber));
                foreach (var mixer in entity.MixingType)
                    AddMethod(panel, mixer.Id);
                foreach (var (product, amount) in entity.Solution.Contents)
                    panel.AddChild(ReagentLink(product.Prototype, (decimal) amount.Double()));
                CatalogContent.AddChild(Backed(panel, DarkCard));
                sourceCount++;
            }
            else if (source is ReagentGasSourceData gas)
            {
                var panel = Stack(7);
                panel.AddChild(Wrap(gas.IdentifierString));
                foreach (var mixer in gas.MixingType)
                    AddMethod(panel, mixer.Id);
                CatalogContent.AddChild(Backed(panel, DarkCard));
                sourceCount++;
            }
        }
        if (reactions == null && sourceCount == 0)
            CatalogContent.AddChild(Wrap(L("no-production"), Muted));

        var guideEntry = new ReagentGuideEntry(entry, _prototypes, _entities.EntitySysManager);
        if (guideEntry.GuideEntries != null || guideEntry.PlantMetabolisms != null)
        {
            var effects = Stack(7);
            if (guideEntry.GuideEntries != null)
            {
                foreach (var (stage, effect) in guideEntry.GuideEntries)
                {
                    if (effect.EffectDescriptions.Length == 0 && effect.Metabolites?.Count is not > 0)
                        continue;
                    if (_prototypes.TryIndex<MetabolismStagePrototype>(stage, out var metabolism))
                        effects.AddChild(new Label { Text = Loc.GetString("nanochem-metabolism",
                            ("stage", metabolism.LocalizedName), ("rate", effect.MetabolismRate.Double())), FontColorOverride = Amber });
                    foreach (var description in effect.GroupConditions)
                        AddEffect(effects, description);
                    foreach (var description in effect.EffectDescriptions)
                        AddEffect(effects, description);
                    if (effect.Metabolites != null)
                        foreach (var (product, ratio) in effect.Metabolites)
                            if (_usableReagents.Contains(product.Id))
                                effects.AddChild(ReagentLink(product.Id, (decimal) ratio.Double(), L("metabolite") + " · "));
                }
            }
            if (guideEntry.PlantMetabolisms?.Count > 0)
            {
                effects.AddChild(new Label { Text = L("botanical-effects"), FontColorOverride = Amber });
                foreach (var description in guideEntry.PlantMetabolisms)
                    AddEffect(effects, description);
            }
            if (effects.ChildCount > 0)
            {
                CatalogContent.AddChild(Section(L("effects")));
                CatalogContent.AddChild(Backed(effects, DarkCard));
            }
        }

        if (_uses.TryGetValue(id, out var routes))
        {
            var products = routes.SelectMany(route => route.Products.Where(product => product.Value > 0)
                    .Select(product => product.Key))
                .Where(product => product.Id != id && _allowedReagents.Contains(product.Id))
                .Distinct().OrderBy(product => ReagentName(product.Id), StringComparer.CurrentCultureIgnoreCase).ToArray();
            if (products.Length > 0)
            {
                CatalogContent.AddChild(Section(L("uses")));
                var links = Stack(7);
                foreach (var product in products)
                    links.AddChild(ReagentLink(product.Id));
                CatalogContent.AddChild(Backed(links, DarkCard));
            }
        }
    }

    private static void AddEffect(BoxContainer parent, string description)
    {
        var label = new RichTextLabel();
        label.SetMarkupPermissive(description);
        parent.AddChild(label);
    }

    private Control RouteCard(ReactionPrototype reaction, string output, int number)
    {
        var panel = Stack(7);
        var header = new BoxContainer { SeparationOverride = 4 };
        header.AddChild(new Label
        {
            Text = Loc.GetString("nanochem-route", ("number", number)),
            FontColorOverride = Amber, HorizontalExpand = true, VerticalAlignment = VAlignment.Center,
        });
        var open = new Button { Text = L("to-synthesis") };
        open.OnPressed += _ => OpenSynthesis(output, reaction.ID);
        header.AddChild(open);
        panel.AddChild(header);
        if (reaction.MixingCategories is { Count: > 0 })
            foreach (var mixer in reaction.MixingCategories) AddMethod(panel, mixer.Id);
        else AddMethod(panel, "DummyMix");
        AddTemperatures(panel, reaction.MinimumTemperature, reaction.MaximumTemperature);
        foreach (var (input, value) in reaction.Reactants)
            if (value.Amount > 0)
                panel.AddChild(ReagentLink(input.Id, (decimal) value.Amount.Double(),
                    value.Catalyst ? Loc.GetString("nanochem-catalyst-prefix") : ""));
        panel.AddChild(new Label { Text = L("yield"), FontColorOverride = Amber });
        foreach (var (product, value) in reaction.Products)
            if (value > 0)
                panel.AddChild(ReagentLink(product.Id, (decimal) value.Double(),
                    product.Id != output ? Loc.GetString("nanochem-byproduct-prefix") : ""));
        return Backed(panel, DarkCard);
    }

    private Control ReagentLink(string id, decimal? amount = null, string prefix = "")
    {
        var text = prefix + ReagentName(id);
        var box = new BoxContainer { SeparationOverride = 4, Children =
        {
            Beaker(id, 21),
            new Label { Text = text, ClipText = true, ToolTip = text, HorizontalExpand = true, VerticalAlignment = VAlignment.Center },
        } };
        if (amount.HasValue)
            box.AddChild(new Label { Text = Quantity(amount.Value), FontColorOverride = Amber, VerticalAlignment = VAlignment.Center });
        if (!_allowedReagents.Contains(id))
        {
            box.Margin = new Thickness(6, 2);
            return box;
        }
        return Clickable(box, () => OpenReagent(id), 2);
    }

    private Control Beaker(string id, float size) => new NanoChemBeakerPreview(_beakerGlass, ReagentColor(id))
    {
        SetSize = new Vector2(size, size),
    };

    private void AddMethod(BoxContainer panel, string method)
    {
        if (!_prototypes.TryIndex<MixingCategoryPrototype>(method, out var mixer))
            return;
        if (!_methodIcons.TryGetValue(method, out var icon))
        {
            icon = _entities.System<SpriteSystem>().Frame0(mixer.Icon);
            _methodIcons.Add(method, icon);
        }
        panel.AddChild(Method(Loc.GetString(mixer.VerbText), icon, accent: Amber));
    }

    private static void AddTemperatures(BoxContainer panel, float min, float max)
    {
        if (float.IsFinite(min) && min > 0)
            panel.AddChild(Method(Loc.GetString("nanochem-min-temp", ("temp", min)),
                glyph: "local_fire_department", accent: Amber));
        if (float.IsFinite(max))
            panel.AddChild(Method(Loc.GetString("nanochem-max-temp", ("temp", max)),
                glyph: "ac_unit", accent: Muted));
    }

    private static PanelContainer Section(string text) => Backed(new Label
    {
        Text = text, StyleClasses = { "LabelHeading" }, FontColorOverride = Amber, Margin = new Thickness(8, 5),
    }, HeadingCard);

    private static RichTextLabel Wrap(string text, Color? color = null)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        var message = new FormattedMessage();
        if (color.HasValue) message.PushColor(color.Value);
        message.AddText(text);
        if (color.HasValue) message.Pop();
        label.SetMessage(message);
        return label;
    }

    private static BoxContainer Stack(float margin = 0) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 4,
        Margin = new Thickness(margin),
    };

    private static TerminalCard Clickable(Control child, Action pressed, float margin = 5)
    {
        // A single native button owns hover/pressed state and click handling for the full card.
        var button = new TerminalCard();
        var body = new Control { Margin = new Thickness(margin), MouseFilter = MouseFilterMode.Ignore };
        body.AddChild(child);
        button.AddChild(body);
        button.OnPressed += _ => pressed();
        return button;
    }

    private static StyleBoxFlat PanelStyle(string background, string border) => new()
    {
        BackgroundColor = Color.FromHex(background), BorderColor = Color.FromHex(border), BorderThickness = new Thickness(1),
    };

    private sealed class TerminalCard : ContainerButton
    {
        private static readonly StyleBoxFlat Rest = PanelStyle("#24252C", "#504032");
        private static readonly StyleBoxFlat Hovered = PanelStyle("#36302D", "#C7834E");
        private static readonly StyleBoxFlat Active = PanelStyle("#4A3423", "#DF9B58");
        private static readonly StyleBoxFlat Off = PanelStyle("#202128", "#3B3634");
        private bool _active;

        public void SetActive(bool active)
        {
            _active = active;
            DrawModeChanged();
        }

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            StyleBoxOverride = DrawMode switch
            {
                DrawModeEnum.Disabled => Off,
                DrawModeEnum.Pressed => Active,
                DrawModeEnum.Hover => Hovered,
                _ => _active ? Active : Rest,
            };
        }
    }
}
