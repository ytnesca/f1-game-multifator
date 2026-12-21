using System.Collections.Generic;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class ProceduralCarNode3D
{
    // Static trim is batched per parent and finish so a detached wing takes its supports with it.
    private void AddFormulaDetails(VehiclePaint paint, float front, float rear, float floor)
    {
        var groups = new Dictionary<(Node3D Parent, Material Finish), List<Transform3D>>();
        void Part(Node3D parent, Material material, Vector3 size, Vector3 location, float pitch = 0, float yaw = 0, float roll = 0)
        {
            if (!groups.TryGetValue((parent, material), out var transforms))
                groups.Add((parent, material), transforms = new());
            var basis = Basis.FromEuler(new Vector3(pitch, yaw, roll)) * Basis.FromScale(size);
            transforms.Add(new Transform3D(basis, location + Vector3.Up * floor));
        }

        var era = _eraDto;
        int year = era.YearStart;
        var body = _chassisRoot;
        var dark = paint.Carbon;
        for (int side = -1; side <= 1; side += 2)
        {
            for (int axle = 0; axle < 2; axle++)
            {
                float z = axle == 0 ? front : rear;
                float x = (axle == 0 ? era.FrontTrackM : era.RearTrackM) * 0.5f;
                float y = axle == 0 ? era.WheelRadiusFrontM : era.WheelRadiusRearM;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Part(body, dark, new(x * 0.9f, 0.027f, 0.054f),
                        new(side * x * 0.52f, y - 0.066f, z + sign * 0.143f), 0, side * sign * 0.46f, side * 0.16f);
                    Part(body, dark, new(x * 0.86f, 0.022f, 0.036f),
                        new(side * x * 0.52f, y + 0.032f, z + sign * 0.074f), 0, side * sign * 0.23f, -side * 0.07f);
                }
            }
            if (year < 1968) continue;
            float w = era.FrontTrackM * (year >= 2026 ? 0.46f : 0.49f);
            Part(_frontWing!, dark, new(w * 0.74f, 0.024f, 0.13f), new(side * w * 0.59f, 0.139f, front - 0.355f), 0.32f);
            Part(_frontWing!, paint.Secondary, new(w * 0.84f, 0.023f, 0.032f), new(side * w * 0.52f, 0.081f, front - 0.69f));
            Part(_frontWing!, dark, new(0.035f, 0.21f, 0.088f), new(side * 0.084f, 0.17f, front - 0.48f));
            float high = year <= 1970 ? 0.96f : 0.72f;
            float span = year >= 2017 ? 0.96f : 0.84f;
            Part(_rearWing!, dark, new(0.036f, high - 0.2f, 0.102f), new(side * 0.084f, high * 0.57f, rear + 0.32f), 0.09f);
            if (side < 0) Part(_rearWing!, paint.Secondary, new(span, 0.022f, 0.17f), new(0, high - 0.107f, rear + 0.25f), -0.32f);
            Part(_rearWing!, paint.Accent, new(0.029f, 0.035f, 0.349f), new(side * span * 0.5f, high - 0.024f, rear + 0.34f));
            if (year < 1970) continue;
            Part(body, dark, new(0.32f, 0.11f, 0.046f), new(side * 0.45f, 0.213f, -era.WheelbaseM * 0.28f - 0.094f));
            Part(body, dark, new(0.095f, 0.115f, 0.023f), new(side * 0.317f, 0.388f, -0.48f), 0, 0, -side * 0.47f);
            Part(body, paint.Secondary, new(0.164f, 0.071f, 0.099f), new(side * 0.383f, 0.445f, -0.48f));
            for (int fin = 0; fin < 7; fin++)
                Part(body, dark, new(0.20f, 0.027f, 0.037f), new(side * 0.45f, year <= 1982 ? 0.352f : 0.298f, 0.08f + fin * 0.072f), 0.33f);
            if (year < 1989) continue;
            Part(body, paint.Secondary, new(0.036f, 0.205f, 0.89f), new(side * 0.158f, 0.66f, 0.68f), 0.265f);
            paint.AddNumber(body, new Vector3(side * 0.181f, floor + 0.68f, 0.61f),
                new Vector3(0, side * Mathf.Pi / 2f, side * 0.26f));
        }
        if (year >= 1970)
        {
            Part(body, paint.Primary, new(0.32f, 0.34f, 1.35f), new(0, 0.526f, 0.93f), 0.26f);
            Part(body, dark, new(0.194f, 0.137f, 0.056f), new(0, 0.724f, 0.236f), 0.18f);
            Part(body, paint.Accent, new(0.29f, 0.03f, 0.22f), new(0, 0.851f, 0.371f), 0.22f);
            Part(body, dark, new(0.103f, 0.069f, 0.079f), new(0, 0.895f, 0.358f));
        }
        if (year < 1968)
        {
            Part(body, dark, new(0.28f, 0.17f, 0.045f), new(0, 0.23f, front - 0.55f));
            for (int i = -3; i <= 3; i++)
                Part(body, paint.Accent, new(0.006f, 0.145f, 0.009f), new(i * 0.036f, 0.23f, front - 0.577f));
        }
        var box = new BoxMesh();
        foreach (var (key, transforms) in groups)
        {
            var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = box,
                InstanceCount = transforms.Count };
            for (int i = 0; i < transforms.Count; i++) batch.SetInstanceTransform(i, transforms[i]);
            key.Parent.AddChild(new MultiMeshInstance3D { Multimesh = batch, MaterialOverride = key.Finish });
        }
    }
}
