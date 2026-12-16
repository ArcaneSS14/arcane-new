#nullable enable

using Content.Arcane.Client.NoticeBoard;
using NUnit.Framework;

namespace Content.Tests.Client._Arcane;

[TestFixture]
public sealed class NoticeBoardPreviewTest
{
    [TestCase("Move supplies [east", "Move supplies [east")]
    [TestCase("[bold]Ready[/bold] [east", "Ready [east")]
    [TestCase(null, "")]
    public void PreviewShowsLiteralTextAndOmitsFormatting(string? content, string expected)
    {
        Assert.That(NoticeBoardWindow.GetPreviewText(content), Is.EqualTo(expected));
    }
}
