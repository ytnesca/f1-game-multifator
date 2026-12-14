using System;
using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.Physics;

namespace F1SimCore.Physics.InputMobile;

public enum Pad : byte { None, Left, Right, Wheel, Ers, Drs, Clutch, Brake, Throttle, Lower, Higher }

public readonly record struct PadRect(float X, float Y, float Width, float Height)
{
    public bool Contains(float x, float y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
}

/// <summary>One owner per contact, independent of numeric touch ID. No object creation during polling.</summary>
public sealed class TrackTouchInput
{
    private struct Contact
    {
        public int Id;
        public Pad Target;
        public float Value;
    }

    private readonly PadRect[] _layout = new PadRect[(int)Pad.Higher + 1];
    private readonly Contact[] _contacts = new Contact[16];
    private readonly (int Owner, int Step)[] _shifts = new (int, int)[16];
    private int _pending;
    public bool Analog { get; private set; }
    public PadRect Region(Pad pad) => _layout[(int)pad];

    public void Layout(float width, float height, ControlInputTag mode, bool analog,
        float pedalScale = 1f, float inset = 28f)
    {
        Reset();
        Analog = analog;
        Array.Clear(_layout);
        float bottom = height - 28f;
        float right = width - inset;
        float size = 120f * System.Math.Clamp(pedalScale, 0.85f, 1.4f);
        float pedalLength = analog ? 300f : 184f;
        _layout[(int)Pad.Throttle] = new(right - size, bottom - pedalLength, size, pedalLength);
        _layout[(int)Pad.Brake] = new(right - 2 * size - 12, bottom - 118, size, 118);
        _layout[(int)Pad.Higher] = new(right - 2 * size - 12, bottom - 210, size, 80);
        _layout[(int)Pad.Lower] = new(right - 2 * size - 12, bottom - 300, size, 78);
        _layout[(int)Pad.Clutch] = new(right - 3 * size - 24, bottom - 300, size, 78);
        _layout[(int)Pad.Ers] = new(28, bottom - 235, 144, 90);
        _layout[(int)Pad.Drs] = new(184, bottom - 235, 144, 90);
        if (mode == ControlInputTag.MobileVirtualWheel)
            _layout[(int)Pad.Wheel] = new(28, bottom - 132, 300, 132);
        else if (mode != ControlInputTag.MobileGyroscope)
        {
            _layout[(int)Pad.Left] = new(28, bottom - 132, 144, 132);
            _layout[(int)Pad.Right] = new(184, bottom - 132, 144, 132);
        }
    }

    public void Reset()
    {
        Array.Clear(_contacts);
        _pending = 0;
    }

    private int Find(int index)
    {
        for (int i = 0; i < _contacts.Length; i++)
            if (_contacts[i].Target != Pad.None && _contacts[i].Id == index) return i;
        return -1;
    }

    public bool Press(int index, float x, float y)
    {
        if (Find(index) >= 0) return false;
        for (Pad target = Pad.Left; target <= Pad.Higher; target++)
        {
            if (!Region(target).Contains(x, y)) continue;
            foreach (ref Contact finger in _contacts.AsSpan())
            {
                if (finger.Target != Pad.None) continue;
                finger = new Contact { Id = index, Target = target };
                if (target is Pad.Higher or Pad.Lower && _pending < _shifts.Length)
                    _shifts[_pending++] = (index, target == Pad.Higher ? 1 : -1);
                return Drag(index, x, y);
            }
        }
        return false;
    }

    public bool Drag(int index, float x, float y)
    {
        int slot = Find(index);
        if (slot < 0) return false;
        ref Contact finger = ref _contacts[slot];
        if (finger.Target is Pad.Left or Pad.Right)
        {
            if (Region(Pad.Left).Contains(x, y)) finger.Target = Pad.Left;
            else if (Region(Pad.Right).Contains(x, y)) finger.Target = Pad.Right;
        }
        var rect = Region(finger.Target);
        // Leave padding at the ends so both extremes are accessible on the first touch.
        finger.Value = finger.Target switch
        {
            Pad.Throttle when Analog => System.Math.Clamp(1 - (y - rect.Y - 12) / (rect.Height - 24), 0, 1),
            Pad.Wheel => System.Math.Clamp(2 * (x - rect.X - 12) / (rect.Width - 24) - 1, -1, 1),
            _ => rect.Contains(x, y) ? 1 : 0
        };
        return true;
    }

    public bool Release(int index, bool canceled = false)
    {
        int slot = Find(index);
        if (slot < 0) return false;
        _contacts[slot] = default;
        for (int i = 0; i < _pending; i++)
        {
            if (_shifts[i].Owner != index) continue;
            if (canceled) RemoveShift(i--);
            else _shifts[i].Owner = int.MinValue; // A tap survives until the next tick even if its ID is reused.
        }
        return true;
    }

    private void RemoveShift(int at)
    {
        _pending--;
        Array.Copy(_shifts, at + 1, _shifts, at, _pending - at);
    }

    public float Pressure(Pad target)
    {
        float best = 0;
        foreach (var finger in _contacts)
            if (finger.Target == target && MathF.Abs(finger.Value) > MathF.Abs(best)) best = finger.Value;
        return best;
    }

    public DriverCommandStruct Sample()
    {
        int shift = 0;
        if (_pending > 0)
        {
            shift = _shifts[0].Step;
            RemoveShift(0);
        }
        return new DriverCommandStruct
        {
            Throttle01 = Pressure(Pad.Throttle),
            Brake01 = Pressure(Pad.Brake),
            SteerMinus1To1 = Pressure(Pad.Right) - Pressure(Pad.Left) + Pressure(Pad.Wheel),
            UpshiftEdge = shift > 0,
            DownshiftEdge = shift < 0,
            OvertakeOrKersHeld = Pressure(Pad.Ers) > 0,
            AeroLowDragRequested = Pressure(Pad.Drs) > 0,
            ManualClutchDisengage01 = Pressure(Pad.Clutch) * 0.5f
        };
    }
}
