using F1SimCore.Physics.Track;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Project the selected circuit's own spline into the preview, including the timing line.</summary>
public partial class CircuitPreview : Control
{
    private Vector2[] _path = [];
    private Rect2 _bounds;

    public void SetTrack(TrackDefinitionDto track)
    {
        var spline = TrackSplineCompiler.Compile1To1(track, track.OfficialLengthMeters / 512f);
        _path = new Vector2[spline.Samples.Length + 1];
        for (int i = 0; i < spline.Samples.Length; i++)
        {
            var p = spline.Samples[i].CenterPos;
            _path[i] = new Vector2(p.X, -p.Z);
            _bounds = i == 0 ? new Rect2(_path[i], Vector2.Zero) : _bounds.Expand(_path[i]);
        }
        _path[^1] = _path[0];
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_path.Length == 0 || Size.X <= 50f || Size.Y <= 50f) return;
        DrawRect(new Rect2(Vector2.Zero, Size), Broadcast.Ink);
        for (float x = Size.X / 2f % 32f; x < Size.X; x += 32)
            for (float y = Size.Y / 2f % 32f; y < Size.Y; y += 32)
                DrawCircle(new Vector2(x, y), 1.3f, Broadcast.Line);

        var ratio = (Size - Vector2.One * 44f) / _bounds.Size;
        var points = new Vector2[_path.Length];
        for (int i = 0; i < points.Length; i++)
            points[i] = Size / 2f + (_path[i] - _bounds.GetCenter()) * Mathf.Min(ratio.X, ratio.Y);
        DrawPolyline(points, Broadcast.Line, 12f, true);
        DrawPolyline(points, Broadcast.White, 5.5f, true);
        DrawCircle(points[0], 11f, Broadcast.Ink, true, -1f, true);
        DrawCircle(points[0], 7.5f, Broadcast.Red, true, -1f, true);
    }
}
