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
    public void ConversationGetIdIsSymmetric()
    {
        Assert.That(
            PdaMessengerConversation.GetId("AAAA-1111", "BBBB-2222"),
            Is.EqualTo(PdaMessengerConversation.GetId("BBBB-2222", "AAAA-1111")));
    }

    [Test]
    public void ConversationAddMessageDeduplicatesOrdersAndTrims()
    {
        var conv = new PdaMessengerConversation { Id = "A:B" };

        Assert.That(conv.AddMessage(new PdaMessengerMessage(3, "A", "third", TimeSpan.FromSeconds(3)), cap: 3), Is.True);
        Assert.That(conv.AddMessage(new PdaMessengerMessage(1, "B", "first", TimeSpan.FromSeconds(1)), cap: 3), Is.True);
        Assert.That(conv.AddMessage(new PdaMessengerMessage(2, "A", "second", TimeSpan.FromSeconds(2)), cap: 3), Is.True);
        Assert.That(conv.AddMessage(new PdaMessengerMessage(2, "A", "duplicate", TimeSpan.FromSeconds(2)), cap: 3), Is.False);
        Assert.That(conv.AddMessage(new PdaMessengerMessage(4, "B", "fourth", TimeSpan.FromSeconds(4)), cap: 3), Is.True);

        Assert.That(conv.Messages.Count, Is.EqualTo(3));
        Assert.That(conv.Messages[0].Id, Is.EqualTo(2));
        Assert.That(conv.Messages[1].Id, Is.EqualTo(3));
        Assert.That(conv.Messages[2].Id, Is.EqualTo(4));
    }

    [Test]
    public void ConversationMergeMessagesHandlesFastAndOutOfOrderBatches()
    {
        var conv = new PdaMessengerConversation { Id = "A:B" };
        conv.MergeMessages(new List<PdaMessengerMessage>
        {
            new(1, "A", "one", TimeSpan.FromSeconds(1)),
            new(2, "B", "two", TimeSpan.FromSeconds(2)),
        }, cap: 4);

        conv.MergeMessages(new List<PdaMessengerMessage>
        {
            new(2, "B", "dup-two", TimeSpan.FromSeconds(2)),
            new(5, "A", "five", TimeSpan.FromSeconds(5)),
            new(3, "A", "three", TimeSpan.FromSeconds(3)),
            new(4, "B", "four", TimeSpan.FromSeconds(4)),
        }, cap: 4);

        Assert.That(conv.Messages.Count, Is.EqualTo(4));
        Assert.That(conv.Messages.Select(m => m.Id).ToArray(), Is.EqualTo(new[] { 2, 3, 4, 5 }));
    }

    [Test]
    public void NanoTaskItemKeepsStageAndDoneSynchronizedAndValidates()
    {
        var legacyPending = new NanoTaskItem("Check APC", "Eng", false, NanoTaskPriority.High);
        Assert.That(legacyPending.Stage, Is.EqualTo(NanoTaskStage.ToDo));
        Assert.That(legacyPending.IsTaskDone, Is.False);

        var legacyDone = new NanoTaskItem("Ship crate", "Cargo", true, NanoTaskPriority.Low);
        Assert.That(legacyDone.Stage, Is.EqualTo(NanoTaskStage.Done));
        Assert.That(legacyDone.IsTaskDone, Is.True);

        var inProgress = new NanoTaskItem("Weld breach", "Atmos", false, NanoTaskPriority.Medium, NanoTaskStage.InProgress);
        var cloned = inProgress.Clone();
        Assert.That(cloned.Stage, Is.EqualTo(NanoTaskStage.InProgress));
        Assert.That(cloned.IsTaskDone, Is.False);
        Assert.That(cloned.Validate(), Is.True);

        var overLength = new NanoTaskItem(new string('x', NanoTaskItem.MaximumStringLength + 1), "Sec", false, NanoTaskPriority.High);
        var badEnum = new NanoTaskItem("Bad", "Sec", false, (NanoTaskPriority) 99, NanoTaskStage.ToDo);
        var badStage = new NanoTaskItem("Bad", "Sec", false, NanoTaskPriority.Low, (NanoTaskStage) 99);
        Assert.That(overLength.Validate(), Is.False);
        Assert.That(badEnum.Validate(), Is.False);
        Assert.That(badStage.Validate(), Is.False);
    }
}
