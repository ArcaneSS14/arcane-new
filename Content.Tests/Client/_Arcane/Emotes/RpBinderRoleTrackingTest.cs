using System;
using Content.Client._Arcane.Emotes;
using Content.Shared.Roles;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderRoleTrackingTest
{
    private static readonly EntityUid FirstBody = new(1);
    private static readonly EntityUid SecondBody = new(2);
    private static readonly ProtoId<JobPrototype> Doctor = "MedicalDoctor";
    private static readonly ProtoId<JobPrototype> Officer = "SecurityOfficer";

    [Test]
    public void RetriesMissingJobAndRefreshesKnownJobOnSameBody()
    {
        var role = new RpBinderController.RoleFallback();
        role.Follow(FirstBody);
        Assert.That(role.TryScheduleRequest(TimeSpan.Zero), Is.True);
        Assert.That(role.Accept(FirstBody, FirstBody, null, TimeSpan.Zero), Is.True);

        for (var i = 1; i < 50; i++)
            Assert.That(role.TryScheduleRequest(TimeSpan.FromMilliseconds(i * 100)), Is.False);

        var assignedAt = TimeSpan.FromSeconds(5);
        Assert.That(role.TryScheduleRequest(assignedAt), Is.True);
        Assert.That(role.Accept(FirstBody, FirstBody, Doctor, assignedAt), Is.True);
        Assert.That(role.ReportedJob, Is.EqualTo(Doctor));
        Assert.That(role.TryScheduleRequest(TimeSpan.FromSeconds(19)), Is.False);

        var transferredAt = TimeSpan.FromSeconds(20);
        Assert.That(role.TryScheduleRequest(transferredAt), Is.True);
        Assert.That(role.Accept(FirstBody, FirstBody, Officer, transferredAt), Is.True);
        Assert.That(role.ReportedJob, Is.EqualTo(Officer));
    }

    [Test]
    public void AcceptsEarlyLocalReplyAndRejectsLateReplyForPreviousBody()
    {
        var role = new RpBinderController.RoleFallback();
        Assert.That(role.Accept(FirstBody, FirstBody, Doctor, TimeSpan.Zero), Is.True);
        role.Follow(FirstBody);
        Assert.That(role.ReportedJob, Is.EqualTo(Doctor));
        Assert.That(role.TryScheduleRequest(TimeSpan.Zero), Is.False, "An early native reply makes a duplicate request unnecessary.");

        Assert.That(role.Accept(FirstBody, SecondBody, Doctor, TimeSpan.FromSeconds(1)), Is.False);
        role.Follow(SecondBody);
        Assert.That(role.ReportedJob, Is.Null);
        Assert.That(role.TryScheduleRequest(TimeSpan.FromSeconds(1)), Is.True);
    }

    [Test]
    public void BodySwapsCannotBypassTheMinimumRequestInterval()
    {
        var role = new RpBinderController.RoleFallback();
        role.Follow(FirstBody);
        Assert.That(role.TryScheduleRequest(TimeSpan.Zero), Is.True);

        role.Follow(SecondBody);
        Assert.That(role.TryScheduleRequest(TimeSpan.FromMilliseconds(999)), Is.False);
        Assert.That(role.TryScheduleRequest(TimeSpan.FromSeconds(1)), Is.True);

        role.Follow(null);
        Assert.That(role.TryScheduleRequest(TimeSpan.FromMinutes(1)), Is.False);
    }
}
