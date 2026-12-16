using System;
using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Shared.PdaMessenger;
using Content.Shared.CartridgeLoader.Cartridges;
using NUnit.Framework;

namespace Content.Tests.Shared._Arcane.Pda;

[TestFixture]
[Parallelizable(ParallelScope.All)]
public sealed class PdaMessengerAndTaskTest
{
    [Test]
    public void MessengerBackfillKeepsUniqueMessagesInOrder()
    {
        var conversation = new PdaMessengerConversation { Id = "A:B" };
        var first = new PdaMessengerMessage(1, "A", "first", TimeSpan.Zero);
        var latest = new PdaMessengerMessage(2, "B", "latest", TimeSpan.Zero);
        conversation.AddMessage(latest, cap: 2);
        conversation.MergeMessages(new List<PdaMessengerMessage> { first, latest }, cap: 2);
        Assert.That(conversation.Messages.Select(message => message.Id), Is.EqualTo(new[] { 1, 2 }));
    }

    [Test]
    public void MessengerGroupChangesAreBoundToMemberThreadAndAuthor()
    {
        var thread = new PdaMessengerConversation
        {
            Id = "group:42",
            IsGroup = true,
            Participants = new() { new("A", "Alice", null), new("B", "Bob", null) },
        };
        thread.AddMessage(new PdaMessengerMessage(5, "A", "first", TimeSpan.Zero), 2);
        var edit = new PdaMessengerCommand(PdaMessengerAction.Edit, thread.Id, 5, "new");
        var delete = edit with { Action = PdaMessengerAction.Delete };
        var pin = edit with { Action = PdaMessengerAction.Pin };
        var react = edit with { Action = PdaMessengerAction.React };

        Assert.That(thread.TryChange("C", pin, 100), Is.False);
        Assert.That(thread.TryChange("B", edit, 100), Is.False);
        Assert.That(thread.TryChange("B", delete, 100), Is.False);
        Assert.That(thread.TryChange("A", edit with { ConversationId = "group:2" }, 100), Is.False);
        Assert.That(thread.TryChange("A", edit, 2), Is.False);
        Assert.That(thread.TryChange("A", react with { Reaction = byte.MaxValue }, 100), Is.False);
        Assert.That(thread.Revision, Is.Zero);

        Assert.That(thread.TryChange("B", pin, 100), Is.True);
        Assert.That(thread.TryChange("A", edit, 100), Is.True);
        Assert.That(thread.Messages.Single().Text, Is.EqualTo("new"));
        Assert.That(thread.MarkRead("A"), Is.False);
        Assert.That(thread.MarkRead("B"), Is.True);
        Assert.That(thread.TryChange("B", react, 100), Is.True);
        var snapshot = thread.Snapshot();
        Assert.That(thread.TryChange("B", react, 100), Is.True);
        Assert.That(thread.Messages.Single().Reactions, Is.Null);
        Assert.That(snapshot.Messages.Single().Reactions!.Keys, Does.Contain("B"));
        Assert.That(thread.TryChange("A", delete, 100), Is.True);
        Assert.That(thread.PinnedMessageId, Is.Null);
        Assert.That(thread.Messages, Is.Empty);
        Assert.That(snapshot.Messages, Has.Count.EqualTo(1));
    }

    [Test]
    public void MessengerGroupTitleAndHistoryAreBounded()
    {
        Assert.That(PdaMessengerConversation.TryTitle("   ", out _), Is.False);
        Assert.That(PdaMessengerConversation.TryTitle("two\nlines", out _), Is.False);
        Assert.That(PdaMessengerConversation.TryTitle(new string('x', PdaMessengerConversation.MaxTitleLength + 1), out _), Is.False);
        Assert.That(PdaMessengerConversation.TryTitle("  Cargo  ", out var title), Is.True);
        Assert.That(title, Is.EqualTo("Cargo"));
        var thread = new PdaMessengerConversation { PinnedMessageId = 1 };
        thread.AddMessage(new PdaMessengerMessage(1, "A", "one", TimeSpan.Zero), 1);
        thread.AddMessage(new PdaMessengerMessage(2, "B", "two", TimeSpan.Zero), 1);
        Assert.That(thread.PinnedMessageId, Is.Null);
    }

    [Test]
    public void NanoTaskStagePreservesLegacyDoneFlag()
    {
        var task = new NanoTaskItem("Check APC", "Eng", false, NanoTaskPriority.High, NanoTaskStage.InProgress);
        Assert.That(task.Clone().Stage, Is.EqualTo(NanoTaskStage.InProgress));
        Assert.That(task.IsTaskDone, Is.False);
    }
}
