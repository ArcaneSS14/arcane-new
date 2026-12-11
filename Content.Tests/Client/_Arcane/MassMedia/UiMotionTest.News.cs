using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client._Arcane.MassMedia;
using Content.Client._Arcane.PDA;
using Content.Shared._Arcane.MassMedia;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Tests.Client.UserInterface.Controls;

public sealed partial class UiMotionTest
{
    [Test]
    public void NewsInboxSortsUnreadFirstAndKeepsRowsOnStateRefresh()
    {
        var inbox = new NewsReaderArticleList();
        _window = new TestWindow();
        _window.AddChild(inbox);
        _window.Open();
        NewsReaderArticleSummary[] articles =
        [
            new(1, "Old unread", "Author", TimeSpan.FromMinutes(1)),
            new(2, "New unread", "Author", TimeSpan.FromMinutes(2)),
            new(3, "Newest read", "Author", TimeSpan.FromMinutes(3))
        ];
        var read = new HashSet<int> { 3 };
        inbox.UpdateArticles(articles, read, true);
        _controller.FrameUpdate(new FrameEventArgs(2));

        var rows = inbox.FindControl<BoxContainer>("Articles");
        Assert.That(rows.Children.Cast<Button>().Select(row => row.ToolTip),
            Is.EqualTo(new[] { "New unread", "Old unread", "Newest read" }));
        var firstRow = rows.Children[0];

        inbox.UpdateArticles(articles.ToArray(), read, false);
        _controller.FrameUpdate(new FrameEventArgs(0.01f));
        Assert.That(rows.Children[0], Is.SameAs(firstRow));
        Assert.That(firstRow.Modulate, Is.EqualTo(Color.White));

        read.Add(2);
        inbox.UpdateArticles(articles, read, false);
        Assert.That(rows.Children.Cast<Button>().Select(row => row.ToolTip),
            Is.EqualTo(new[] { "Old unread", "Newest read", "New unread" }));

        inbox.UpdateArticles(articles[1..], read, false);
        Assert.That(rows.ChildCount, Is.EqualTo(2));
        Assert.That(rows.Children.Cast<Button>().All(row => row.ToolTip != "Old unread"), Is.True);
    }

    [Test]
    public void NewsInboxKeepsUnreadStripeBlueAcrossPdaThemes()
    {
        var inbox = new NewsReaderArticleList();
        inbox.UpdateArticles([new(1, "Headline", "Author", TimeSpan.Zero)], [], true);
        var rows = inbox.FindControl<BoxContainer>("Articles");
        var stripe = rows.Children[0].Children.OfType<BoxContainer>().Single()
            .Children.OfType<PanelContainer>().Single();

        foreach (var color in new[] { Color.FromHex("#447987"), Color.FromHex("#E3F72C") })
        {
            inbox.ApplyPdaTheme(PdaInteriorTheme.FromSecondary(color));
            Assert.That(stripe.SetWidth, Is.EqualTo(5));
            Assert.That(((StyleBoxFlat) stripe.PanelOverride!).BackgroundColor, Is.EqualTo(Color.FromHex("#4B9DFF")));
        }

        inbox.UpdateArticles([], [], true);
        Assert.That(rows.ChildCount, Is.Zero);
        Assert.That(inbox.FindControl<Label>("EmptyState").Visible, Is.True);
    }
}
