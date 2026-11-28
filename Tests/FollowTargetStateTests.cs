using FirstPersonCameraContinued.DataModels;
using Xunit;

namespace FirstPersonCameraContinued.Tests;

public class FollowTargetStateTests
{
    [Fact]
    public void CitizenRemainsSelectedThroughWalkingTransfersAndDisembarking()
    {
        var state = new FollowTargetState<int>(0);
        state.SelectSubject(42);

        foreach (int attachment in new[] { 9001, 42, 9002, 42 })
        {
            int previousRevision = state.AttachmentRevision;
            state.ResolveAttachmentTarget(attachment);

            Assert.Equal(42, state.SelectedSubject);
            Assert.Equal(attachment, state.AttachmentTarget);
            Assert.True(state.AttachmentRevision > previousRevision);
        }
    }

    [Fact]
    public void TemporaryMissingAttachmentDoesNotLoseSelectedCitizen()
    {
        var state = new FollowTargetState<int>(0);
        state.SelectSubject(42);
        state.ResolveAttachmentTarget(0);
        Assert.Equal(42, state.SelectedSubject);

        state.ResolveAttachmentTarget(42);
        Assert.Equal(42, state.SelectedSubject);
        Assert.Equal(42, state.AttachmentTarget);
    }

    [Fact]
    public void ResolvingAttachmentTargetDoesNotChangeSelectedSubject()
    {
        var state = new FollowTargetState<int>(0);

        state.SelectSubject(42);
        state.ResolveAttachmentTarget(9001);

        Assert.Equal(42, state.SelectedSubject);
        Assert.Equal(9001, state.AttachmentTarget);
    }

    [Fact]
    public void ClearingSubjectAlsoClearsAttachmentTarget()
    {
        var state = new FollowTargetState<int>(0);

        state.SelectSubject(42);
        state.ResolveAttachmentTarget(9001);
        state.SelectSubject(0);

        Assert.Equal(0, state.SelectedSubject);
        Assert.Equal(0, state.AttachmentTarget);
    }

    [Fact]
    public void ChangingAttachmentTargetAdvancesAttachmentRevision()
    {
        var state = new FollowTargetState<int>(0);

        state.SelectSubject(42);
        int selectedRevision = state.AttachmentRevision;

        state.ResolveAttachmentTarget(9001);
        int vehicleRevision = state.AttachmentRevision;
        state.ResolveAttachmentTarget(9001);

        Assert.Equal(42, state.SelectedSubject);
        Assert.True(vehicleRevision > selectedRevision);
        Assert.Equal(vehicleRevision, state.AttachmentRevision);
    }
}
