using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client._Arcane.MassMedia;
using Content.Client._Arcane.PDA;
using Content.Shared._Arcane.MassMedia;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Tests.Client.UserInterface.Controls;

public sealed partial class UiMotionTest
{
    [TestCase(false)]
    [TestCase(true)]
    public void NewsPostAcknowledgementOnlyCompletesItsOwnSubmission(bool editDraft)
    {
        var resources = IoCManager.Resolve<IResourceCache>();
        string[] icons = [NewsActionButtons.Lock, NewsActionButtons.Unlock, NewsActionButtons.Send];
        var originalIcons = resources.GetAllResources<TextureResource>()
            .Where(pair => icons.Contains(pair.Key.ToString()))
            .ToDictionary(pair => pair.Key.ToString(), pair => pair.Value);
        // This protocol test does not render icons.
        foreach (var icon in icons)
            resources.CacheResource(icon, new TextureResource());
        try
        {
            var panel = new NewsDiscussionPanel();
            var requests = new List<NewsDiscussionRequest>();
            panel.Request += requests.Add;
            var field = panel.FindControl<LineEdit>("CommentField");
            var post = panel.FindControl<Button>("PostButton");
            NewsDiscussionUpdateMessage State(NewsDiscussionPostResult result = NewsDiscussionPostResult.None,
                Guid submission = default) => new(7, 0, 0, false, new int[NewsDiscussionLimits.ReactionCount], 0, [], false,
                result, submissionId: submission);

            panel.Open(7, false);
            panel.Apply(State());
            field.SetText("First draft", invokeEvent: true);
            field.ForceSubmitText();
            var first = requests.Last();
            Assert.That(first.Action, Is.EqualTo(NewsDiscussionAction.Post));
            Assert.That(first.SubmissionId, Is.Not.EqualTo(Guid.Empty));

            panel.Close();
            panel.Open(7, false);
            panel.Apply(State());
            field.SetText("Second draft", invokeEvent: true);
            field.ForceSubmitText();
            var second = requests.Last();
            Assert.That(second.SubmissionId, Is.Not.EqualTo(first.SubmissionId));

            panel.Apply(State(NewsDiscussionPostResult.Posted, first.SubmissionId));
            Assert.That(field.Text, Is.EqualTo("Second draft"));
            Assert.That(post.Disabled, Is.True);
            panel.Apply(State(NewsDiscussionPostResult.RateLimited, second.SubmissionId));
            Assert.That(field.Text, Is.EqualTo("Second draft"));
            Assert.That(post.Disabled, Is.False);

            field.ForceSubmitText();
            var third = requests.Last();
            panel.Apply(State(NewsDiscussionPostResult.RateLimited, second.SubmissionId));
            Assert.That(post.Disabled, Is.True);
            if (editDraft)
                field.SetText("New unsent draft", invokeEvent: true);
            panel.Apply(State(NewsDiscussionPostResult.Posted, third.SubmissionId));
            Assert.That(field.Text, Is.EqualTo(editDraft ? "New unsent draft" : string.Empty));
            Assert.That(post.Disabled, Is.EqualTo(!editDraft));
        }
        finally
        {
            foreach (var icon in icons)
            {
                resources.TryRemoveResource<TextureResource>(icon);
                if (originalIcons.TryGetValue(icon, out var original))
                    resources.CacheResource(icon, original);
            }
        }
    }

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
    public void NewsInboxKeepsUnreadStripeDistinctFromPdaThemes()
    {
        var inbox = new NewsReaderArticleList();
        inbox.UpdateArticles([new(1, "Headline", "Author", TimeSpan.Zero)], [], true);
        var rows = inbox.FindControl<BoxContainer>("Articles");
        var stripe = rows.Children[0].Children.OfType<BoxContainer>().Single()
            .Children.OfType<PanelContainer>().Single();

        var width = stripe.SetWidth;
        var unreadColor = ((StyleBoxFlat) stripe.PanelOverride!).BackgroundColor;
        Assert.That(width, Is.Positive);
        Assert.That(unreadColor.A, Is.Positive);

        foreach (var color in new[] { Color.FromHex("#447987"), Color.FromHex("#E3F72C") })
        {
            inbox.ApplyPdaTheme(PdaInteriorTheme.FromSecondary(color));
            Assert.That(stripe.SetWidth, Is.EqualTo(width));
            Assert.That(((StyleBoxFlat) stripe.PanelOverride!).BackgroundColor, Is.EqualTo(unreadColor));
        }

        inbox.UpdateArticles([], [], true);
        Assert.That(rows.ChildCount, Is.Zero);
        Assert.That(inbox.FindControl<Label>("EmptyState").Visible, Is.True);
    }
}
