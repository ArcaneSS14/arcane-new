using System.Numerics;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Voting.UI;

/// <summary>
/// Shares the default HUD's left column between the vote list and the action bar.
/// </summary>
public sealed class HudVoteStack : BoxContainer
{
    private float _combinedMaxHeight = float.PositiveInfinity;
    private (ActionButtonContainer Grid, float Limit)? _actionGridLayout;
    internal ActionsBar? Actions { get; set; }

    internal float CombinedMaxHeight
    {
        set
        {
            if (_combinedMaxHeight == value)
                return;

            _combinedMaxHeight = value;
            InvalidateMeasure();
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var height = Math.Min(availableSize.Y, _combinedMaxHeight);
        if (!float.IsFinite(height) || Actions is not { } actions)
            return base.MeasureOverride(availableSize);

        var hudSize = availableSize with { Y = height };
        var voteMinimum = 0f;
        var activeVotes = 0;
        foreach (var child in Children)
        {
            if (child is not VotePopup { Visible: true } vote)
                continue;

            voteMinimum += vote.MeasureVotingMinimum(hudSize.X);
            activeVotes++;
        }

        if (activeVotes == 0 && !float.IsFinite(_combinedMaxHeight))
            return base.MeasureOverride(availableSize);

        var grid = actions.ActionsContainer;
        var gridLimit = Math.Max(1f, _combinedMaxHeight);
        if (activeVotes > 0)
        {
            var separation = SeparationOverride ?? StylePropertyDefault(StylePropertySeparation, 0);
            voteMinimum += separation * (activeVotes - 1);
            actions.Measure(hudSize);
            var actionRow = 0f;
            foreach (var child in grid.Children)
            {
                if (child.Visible)
                    actionRow = Math.Max(actionRow, child.DesiredSize.Y);
            }

            var fixedActionsHeight = Math.Max(0f, actions.DesiredSize.Y - grid.DesiredSize.Y);
            var gridBudget = Math.Max(actionRow, height - voteMinimum - fixedActionsHeight);
            gridLimit = Math.Max(1f, Math.Min(gridBudget, height));
        }

        if (_actionGridLayout != (grid, gridLimit))
        {
            _actionGridLayout = (grid, gridLimit);
            grid.MaxGridHeight = gridLimit;
            if (activeVotes > 0)
            {
                // Use the new grid size in this pass instead of the queued layout update.
                grid.Parent?.InvalidateMeasure();
                actions.InvalidateMeasure();
                actions.Measure(hudSize);
            }
        }

        if (activeVotes == 0)
            return base.MeasureOverride(availableSize);

        // The bar may be floating; its live size still defines the flow anchor in the left column.
        hudSize.Y = Math.Max(0f, height - actions.DesiredSize.Y);
        var size = base.MeasureOverride(hudSize);
        return new Vector2(size.X, Math.Min(size.Y, hudSize.Y));
    }
}
