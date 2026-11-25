using ErgApp.Concept2.Csafe;

namespace ErgApp.Concept2.Tests.Csafe;

public sealed class CsafeLinkTests
{
    [Fact]
    public void Split_AWorkoutProgram_SendsItInPiecesOfAtMostTwentyBytesInOrder()
    {
        byte[] frame = Pm5WorkoutProgram.FixedDistance(2000, 2000);

        IReadOnlyList<byte[]> pieces = CsafeFrame.Split(frame);

        Assert.True(frame.Length > 20);
        Assert.All(pieces, piece => Assert.InRange(piece.Length, 1, 20));
        Assert.Equal(frame, pieces.SelectMany(piece => piece).ToArray());
    }

    [Theory]
    [InlineData(0x81, CsafeFrameStatus.Ok, CsafeMachineState.Ready)]
    [InlineData(0x01, CsafeFrameStatus.Ok, CsafeMachineState.Ready)]
    [InlineData(0x95, CsafeFrameStatus.Reject, CsafeMachineState.InUse)]
    [InlineData(0x32, CsafeFrameStatus.NotReady, CsafeMachineState.Idle)]
    public void ResponseStatus_ReadsTheFrameStatusAndTheStateWhateverTheToggleBit(byte value, CsafeFrameStatus frameStatus, CsafeMachineState state)
    {
        CsafeResponseStatus status = new(value);

        Assert.Equal(frameStatus, status.PreviousFrame);
        Assert.Equal(state, status.State);
    }
}
