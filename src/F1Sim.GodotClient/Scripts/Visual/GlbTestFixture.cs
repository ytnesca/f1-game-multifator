using System.IO;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Self-contained test asset for the runtime GLB loader, generated only by --visual-test.</summary>
internal static class GlbTestFixture
{
    internal static void Write(string absolutePath, bool missingWheel = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
        var chassis = new Node3D { Name = "chassis_root" };
        try
        {
            Node3D Pivot(string name, Vector3 position)
            {
                var pivot = new Node3D { Name = name, Position = position };
                chassis.AddChild(pivot);
                pivot.Owner = chassis;
                return pivot;
            }

            void Panel(string name, Vector3 size, Vector3 position, string material)
            {
                var panel = new MeshInstance3D
                {
                    Name = name, Position = position,
                    Mesh = new BoxMesh { Size = size, Material = new StandardMaterial3D { ResourceName = material } }
                };
                chassis.AddChild(panel);
                panel.Owner = chassis;
            }

            Panel("body", new(0.54f, 0.36f, 3.8f), new(0, -0.04f, 0), "livery_primary");
            Panel("wing_front", new(1.7f, 0.07f, 0.32f), new(0, -0.2f, -2.1f), "livery_secondary");
            Panel("wing_rear", new(1.0f, 0.1f, 0.28f), new(0, 0.46f, 1.96f), "livery_accent");
            Pivot("steering_wheel", new(0, 0.22f, -0.42f));
            Pivot("driver_seat", new(0, 0.12f, -0.14f));
            Pivot("halo", new(0, 0.36f, -0.26f));

            string[] wheels = ["wheel_fl", "wheel_fr", "wheel_rl", "wheel_rr"];
            for (int i = 0; i < (missingWheel ? 3 : 4); i++)
            {
                var pivot = Pivot(wheels[i], new(i % 2 == 0 ? -0.8f : 0.8f, 0.04f, i < 2 ? -1.72f : 1.60f));
                var rubber = new MeshInstance3D
                {
                    Name = "tire_" + i,
                    Rotation = new Vector3(0, 0, Mathf.Pi / 2),
                    Mesh = new CylinderMesh
                    {
                        Height = i < 2 ? 0.31f : 0.39f, TopRadius = 0.33f, BottomRadius = 0.33f,
                        RadialSegments = 16, Rings = 1
                    }
                };
                pivot.AddChild(rubber);
                rubber.Owner = chassis;
            }

            using var doc = new GltfDocument { RootNodeMode = GltfDocument.RootNodeModeEnum.KeepRoot };
            using var state = new GltfState();
            var result = doc.AppendFromScene(chassis, state);
            if (result == Error.Ok) result = doc.WriteToFilesystem(state, absolutePath);
            if (result != Error.Ok) throw new IOException($"Falha ao gerar GLB de teste ({result})");
        }
        finally { chassis.Free(); }
    }
}
