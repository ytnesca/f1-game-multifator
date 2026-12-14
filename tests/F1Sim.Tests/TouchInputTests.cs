using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.InputMobile;
using Xunit;

namespace F1Sim.Tests;

public sealed class TouchInputTests
{
    private static TrackTouchInput Create(bool analog = false)
    {
        var input = new TrackTouchInput();
        input.Layout(1600, 900, ControlInputTag.MobileCasual2Buttons, analog);
        return input;
    }

    private static void Press(TrackTouchInput input, int index, Pad target)
    {
        var rect = input.Region(target);
        Assert.True(input.Press(index, rect.X + rect.Width / 2, rect.Y + rect.Height / 2));
    }

    [Fact]
    public void FirstContactAndSixIndependentFingers()
    {
        var input = Create();
        Press(input, 0, Pad.Throttle);
        Assert.Equal(1f, input.Sample().Throttle01);
        Press(input, 1, Pad.Left);
        Press(input, 2, Pad.Higher);
        Press(input, 3, Pad.Brake);
        Press(input, 4, Pad.Drs);
        Press(input, 5, Pad.Ers);
        var cmd = input.Sample();
        Assert.Equal(1f, cmd.Throttle01);
        Assert.Equal(-1f, cmd.SteerMinus1To1);
        Assert.True(cmd.UpshiftEdge);
        Assert.Equal(1f, cmd.Brake01);
        Assert.True(cmd.AeroLowDragRequested && cmd.OvertakeOrKersHeld);
        Assert.True(input.Release(3));
        Assert.True(input.Release(4, canceled: true));
        cmd = input.Sample();
        Assert.False(cmd.UpshiftEdge || cmd.AeroLowDragRequested);
        Assert.Equal(0f, cmd.Brake01);
        Assert.True(cmd.OvertakeOrKersHeld);
        Assert.Equal(1f, cmd.Throttle01);
        Assert.Equal(-1f, cmd.SteerMinus1To1);
    }

    [Fact]
    public void AnalogBarClampsAndRetainsSteering()
    {
        var input = Create(analog: true);
        var pedal = input.Region(Pad.Throttle);
        Press(input, 0, Pad.Throttle);
        Press(input, 1, Pad.Right);
        Press(input, 2, Pad.Lower);
        var cmd = input.Sample();
        Assert.True(cmd.DownshiftEdge);
        Assert.Equal(0.5f, cmd.Throttle01);
        Assert.Equal(1f, cmd.SteerMinus1To1);
        Assert.True(input.Drag(0, 0, pedal.Y - 500));
        Assert.Equal(1f, input.Sample().Throttle01);
        Press(input, 267, Pad.Throttle);
        Assert.True(input.Release(0));
        Assert.Equal(0.5f, input.Sample().Throttle01);
        Assert.True(input.Drag(267, 0, pedal.Y + 500));
        cmd = input.Sample();
        Assert.Equal(0f, cmd.Throttle01);
        Assert.Equal(1f, cmd.SteerMinus1To1);
        input.Reset();
        Assert.False(input.Drag(1, 0, 0));
        Assert.Equal(0f, input.Sample().SteerMinus1To1);
    }

    [Fact]
    public void AShortTapSurvivesIdReuseAndCancelDropsOnlyPendingTap()
    {
        var input = Create();
        Press(input, 2, Pad.Higher);
        input.Release(2);
        Press(input, 2, Pad.Lower);
        input.Release(2, canceled: true);
        Press(input, 2, Pad.Higher);
        Assert.True(input.Sample().UpshiftEdge);
        Assert.True(input.Sample().UpshiftEdge);
        Assert.False(input.Sample().UpshiftEdge);
        Assert.False(input.Sample().DownshiftEdge);
    }

    [Fact]
    public void RepeatedSteeringAndShiftingHaveNoPerTickAllocation()
    {
        var input = Create(analog: true);
        Press(input, 0, Pad.Throttle);
        Press(input, 1, Pad.Right);
        var gear = input.Region(Pad.Higher);
        int shifts = 0;
        for (int batch = 0; batch < 2; batch++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                input.Drag(0, 1500, 600 + i % 220);
                input.Press(2, gear.X + 5, gear.Y + 5);
                input.Release(2);
                if (input.Sample().UpshiftEdge) shifts++;
            }
            if (batch > 0) Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(2000, shifts);
    }

    [Fact]
    public void DragCannotStealContactAndLayoutChangeClearsWheel()
    {
        var input = Create();
        Assert.False(input.Press(0, 700, 450));
        Assert.False(input.Drag(0, 1500, 850));
        Press(input, 5, Pad.Left);
        Assert.True(input.Drag(5, 200, 850));
        Assert.Equal(1f, input.Sample().SteerMinus1To1);
        Assert.True(input.Drag(5, 1500, 850));
        Assert.Equal(0f, input.Sample().Throttle01);
        input.Layout(2150, 900, ControlInputTag.MobileVirtualWheel, true, 1.4f);
        Press(input, 6, Pad.Wheel);
        Assert.True(input.Drag(6, 0, 800));
        Assert.Equal(-1f, input.Sample().SteerMinus1To1);
        input.Layout(1600, 900, ControlInputTag.MobileGyroscope, true);
        Assert.Equal(0f, input.Sample().SteerMinus1To1);
        Assert.False(input.Drag(6, 0, 800));
    }
}
