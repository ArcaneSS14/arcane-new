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
    public void NanoTaskStagePreservesLegacyDoneFlag()
    {
        var task = new NanoTaskItem("Check APC", "Eng", false, NanoTaskPriority.High, NanoTaskStage.InProgress);
        Assert.That(task.Clone().Stage, Is.EqualTo(NanoTaskStage.InProgress));
        Assert.That(task.IsTaskDone, Is.False);
    }
}
