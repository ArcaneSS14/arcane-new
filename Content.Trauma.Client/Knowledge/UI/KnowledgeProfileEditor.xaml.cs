// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid.Prototypes;
using Content.Trauma.Client.Knowledge;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Prototypes;

namespace Content.Trauma.Client.Knowledge.UI;

[GenerateTypedNameReferences]
public sealed partial class KnowledgeProfileEditor : BoxContainer
{
    private readonly IPrototypeManager _proto;
    private readonly KnowledgeSystem _knowledge;

    public event Action<KnowledgeProfile>? OnSave;

    private KnowledgeProfilePrototype _parent = default!;
    private KnowledgeProfile _profile = new();
    private bool _modified;

    public KnowledgeProfileEditor(IPrototypeManager proto, KnowledgeSystem knowledge)
    {
        RobustXamlLoader.Load(this);

        _proto = proto;
        _knowledge = knowledge;

        SaveButton.OnPressed += _ =>
        {
            OnSave?.Invoke(_profile);
            _modified = false;
            SaveButton.Disabled = true;
        };

        ResetButton.OnPressed += _ =>
        {
            _profile = new();
            _modified = true;
            ResetButton.Disabled = true;
            ReloadSkills();
        };
    }

    public void SetProfile(ProtoId<SpeciesPrototype> species, KnowledgeProfile profile)
    {
        // Arcane-Edit-Start: The editor no longer applies inherited racial mastery.
        var parent = _proto.Index(species).Knowledge;
        _parent = _proto.Index(parent);
        _profile = profile;
        _knowledge.EnsureProfileValid(parent, ref _profile);
        // Arcane-Edit-End
        ReloadSkills();
        UpdateReset();
    }

    private void ReloadSkills()
    {
        Dictionary<ProtoId<KnowledgeCategoryPrototype>, BoxContainer> categories = [];
        UpdatePoints();

        EnabledSkills.RemoveAllChildren();
        foreach (var (id, comp) in _knowledge.AllKnowledges)
        {
            var proto = _proto.Index(id);
            var name = proto.Name;
            var desc = proto.Description;
            if (comp.Costs is not { } costs)
                continue;

            var control = new SkillControl(name, costs);
            control.ToolTip = desc;
            // Arcane-Edit-Start: Player selection and point costs use absolute levels.
            var level = _profile.Mastery.GetValueOrDefault(id);
            control.SetMastery(level.ToString(), level);

            control.OnChangeMastery += diff =>
            {
                var sum = control.Mastery + diff;
                if (sum >= costs.Length || sum < 0 ||
                    _knowledge.ProfileCost(_profile) - costs[control.Mastery] + costs[sum] > _parent.PointsLimit)
                    return;

                control.SetMastery(sum.ToString(), sum);
                if (sum == 0)
                    _profile.Mastery.Remove(id);
                else
                    _profile.Mastery[id] = sum;
                // Arcane-Edit-End

                _modified = true;
                UpdatePoints();
                UpdateReset();
            };

            // Put the skill in it's respective category (or create it if there isn't one yet)
            if (categories.TryGetValue(comp.Category, out var category))
            {
                category.AddChild(control);
            }
            else
            {
                var categoryProto = _proto.Index(comp.Category); // Arcane
                var newCategory = new SkillCategory(Loc.GetString(categoryProto.Name), categoryProto.Color); // Arcane-Edit: name > name and color
                EnabledSkills.AddChild(newCategory);
                newCategory.AddChild(control);
                categories.TryAdd(comp.Category, newCategory);
            }
        }
    }

    private void UpdatePoints()
    {
        var points = _parent.PointsLimit;
        var cost = _knowledge.ProfileCost(_profile);
        points -= cost;
        PointsLabel.Text = Loc.GetString("knowledge-editor-points", ("points", points));
        if (points >= 0)
        {
            PointsLabel.FontColorOverride = Color.White;
            SaveButton.Disabled = !_modified;
            return;
        }

        // can't save with a deficit
        PointsLabel.FontColorOverride = Color.Red;
        SaveButton.Disabled = true;
    }

    private void UpdateReset()
    {
        ResetButton.Disabled = true;
        // only enable if there are any non-zero skill changes
        foreach (var level in _profile.Mastery.Values)
        {
            if (level != 0)
            {
                ResetButton.Disabled = false;
                break;
            }
        }
    }
}
