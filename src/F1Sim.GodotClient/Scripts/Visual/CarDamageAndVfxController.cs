using System;
using F1Sim.NetworkReady;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Presentation only. The three world-space batches and all slots are allocated at grid creation.</summary>
internal sealed class CarDamageAndVfxController
{
    private const MechanicalFailureFlags EngineFaults =
        MechanicalFailureFlags.IceOverheatingDerate | MechanicalFailureFlags.IceCylinderMisfire |
        MechanicalFailureFlags.IceBlownTerminal | MechanicalFailureFlags.TurboLagOrWasteGateFault |
        MechanicalFailureFlags.RadiatorLeak | MechanicalFailureFlags.HydraulicSteeringHeavy;

    private readonly Node3D _car;
    private readonly Node3D? _front, _rear;
    private readonly Node3D[] _wheels;
    private readonly Batch _carbon, _sparks, _smoke;
    private readonly MeshInstance3D _warning;
    private readonly StandardMaterial3D _lamp;
    private readonly Vector3 _engine;
    private readonly float _floorY, _axleFront, _axleRear, _halfTrack;
    private readonly bool _highDetail;
    private bool _initialized, _remote;
    private float _flash, _retiredSeconds, _engineTimer, _brakeTimer;
    private uint _seed = 0x3cd931abu;

    internal byte BrokenPartsFlags { get; private set; }
    internal MechanicalFailureFlags ActiveFailureFlags { get; private set; }
    internal bool IsRetiredDnf { get; private set; }
    internal PitStopPhase PitPhase { get; private set; }
    internal int DebrisBurstCounter { get; private set; }
    internal int EmittedBursts { get; private set; }
    internal int ActiveFragments => _carbon.Count;
    internal int ActiveSparks => _sparks.Count;
    internal int ActiveSmoke => _smoke.Count;
    internal bool EngineSmoking { get; private set; }
    internal byte SmokingBrakeMask { get; private set; }

    internal CarDamageAndVfxController(Node3D car, Node3D? frontWing, Node3D? rearWing,
        Node3D[] wheels, EraPhysicsConfig era, bool highDetail)
    {
        _car = car;
        _front = frontWing;
        _rear = rearWing;
        _wheels = wheels;
        _highDetail = highDetail;
        _floorY = -era.CgHeightM;
        _axleFront = -(1f - era.FrontWeightDistribution) * era.WheelbaseM;
        _axleRear = era.FrontWeightDistribution * era.WheelbaseM;
        _halfTrack = (era.FrontTrackM + era.RearTrackM) * 0.25f;
        bool frontEngine = era.FrontWheelDrive || era.YearStart < 1959;
        _engine = new Vector3(0, _floorY + (era.FrontWheelDrive ? 0.87f : 0.71f),
            frontEngine ? _axleFront * 0.85f : _axleRear * 0.73f);

        _carbon = new Batch(car, "CarbonChips", highDetail ? 28 : 12, new BoxMesh(),
            new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.12f, 0.14f), Roughness = 0.42f });
        _sparks = new Batch(car, "HotSparks", highDetail ? 56 : 24, new BoxMesh(),
            new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.74f, 0.24f), EmissionEnabled = true,
                Emission = new Color(1f, 0.42f, 0.03f), EmissionEnergyMultiplier = 4.5f
            });
        _smoke = new Batch(car, "FailureSmoke", highDetail ? 48 : 24, new QuadMesh(),
            new ShaderMaterial { Shader = GD.Load<Shader>("res://Scripts/Visual/FailureSmoke.gdshader") }, true);

        _lamp = new StandardMaterial3D { EmissionEnabled = true, EmissionEnergyMultiplier = 3.6f };
        _warning = new MeshInstance3D
        {
            Name = "PitAndRetirementLight", Visible = false,
            Position = new Vector3(0, _floorY + 0.38f, _axleRear + (era.FrontWheelDrive ? 1.09f : 0.61f)),
            Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.085f, 0.035f) },
            MaterialOverride = _lamp, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        car.AddChild(_warning);
    }

    internal void Apply(in VehiclePhysicsState car, float dt)
    {
        ref readonly var d = ref car.Damage;
        byte broken = (byte)((d.FrontWingDetached ? 1 : 0) | (d.RearWingDetached ? 2 : 0) |
            ((d.WheelDetachedMask & 15) << 2));
        Update(false, broken, car.Components.ActiveFailureFlags, car.Components.BrakeFailureMask,
            car.IsRetiredDnf, car.PitStop.Phase, d.DebrisBurstCounter,
            ProceduralCarNode3D.ToGodotVec3(d.LastImpactLocalDir), d.LastImpactImpulseNs,
            ProceduralCarNode3D.ToGodotVec3(car.LinearVelocityWorld), dt);
    }

    internal void ApplyRemote(in ReplicatedVehiclePose pose, float dt)
    {
        // The wire format omits the impulse, contact direction and brake corner mask.
        // Estimate the ejection from newly missing parts and the replicated damage fraction.
        var pit = pose.PitStopPhase <= (byte)PitStopPhase.ExitingLane ? (PitStopPhase)pose.PitStopPhase : PitStopPhase.None;
        Update(true, (byte)(pose.BrokenPartsFlags & 63), (MechanicalFailureFlags)pose.ActiveFailureFlags, 0,
            pose.IsRetiredDnf != 0, pit, pose.DebrisBurstCounter, Vector3.Zero,
            1800f + Mathf.Clamp(pose.CollisionDamage01, 0, 1) * 9000f,
            ProceduralCarNode3D.ToGodotVec3(pose.LinearVelocityWorld), dt);
    }

    private void Update(bool remote, byte broken, MechanicalFailureFlags failures, byte brakes,
        bool retired, PitStopPhase pit, int counter, Vector3 direction, float impulse, Vector3 velocity, float dt)
    {
        dt = Mathf.Clamp(dt, 0f, 0.1f);
        // A restored save or a newly observed remote car already includes previous collisions.
        bool reset = !_initialized || remote != _remote || counter < DebrisBurstCounter;
        if (reset)
        {
            _initialized = true;
            _remote = remote;
            DebrisBurstCounter = counter;
            EmittedBursts = 0;
            _carbon.Clear();
            _sparks.Clear();
            _smoke.Clear();
            _retiredSeconds = _engineTimer = _brakeTimer = 0f;
        }

        if (reset || broken != BrokenPartsFlags)
        {
            if (_front != null) _front.Visible = (broken & 1) == 0;
            if (_rear != null) _rear.Visible = (broken & 2) == 0;
            for (int i = 0; i < 4; i++) _wheels[i].Visible = (broken & (4 << i)) == 0;
        }
        if (reset || retired != IsRetiredDnf || pit != PitPhase)
        {
            _flash = 0;
            var color = retired ? new Color(1f, 0.02f, 0.01f) :
                pit == PitStopPhase.Servicing ? new Color(0.05f, 0.94f, 0.45f) : new Color(1f, 0.42f, 0.02f);
            _lamp.AlbedoColor = _lamp.Emission = color;
            _warning.Visible = retired || pit != PitStopPhase.None;
        }
        if (retired || pit != PitStopPhase.None)
        {
            float period = retired ? 0.83f : 0.38f;
            _flash = (_flash + dt) % period;
            _warning.Visible = (!retired && pit == PitStopPhase.Servicing) || _flash < period * 0.55f;
        }
        byte detached = (byte)(broken & ~BrokenPartsFlags);
        BrokenPartsFlags = broken;
        IsRetiredDnf = retired;
        PitPhase = pit;
        ActiveFailureFlags = failures;
        _retiredSeconds = retired ? _retiredSeconds + dt : 0f;
        EngineSmoking = (failures & EngineFaults) != 0 && _retiredSeconds < 9f;
        // Use the front axle if only the aggregate brake-failure bit is available.
        SmokingBrakeMask = (failures & MechanicalFailureFlags.BrakeFailure) != 0 && _retiredSeconds < 3f
            ? (byte)((brakes == 0 ? 3 : brakes) & ~(broken >> 2) & 15) : (byte)0;
        if (!EngineSmoking) _engineTimer = 0f;
        if (SmokingBrakeMask == 0) _brakeTimer = 0f;

        if (counter > DebrisBurstCounter || EngineSmoking || SmokingBrakeMask != 0)
        {
            var frame = _car.IsInsideTree() ? _car.GlobalTransform : _car.Transform;
            if (counter > DebrisBurstCounter)
            {
                // At most six parts can be lost between two rendered poses.
                int bursts = Math.Min(6, counter - DebrisBurstCounter);
                DebrisBurstCounter = counter;
                EmittedBursts += bursts;
                if (direction.LengthSquared() < 0.0001f) direction = EstimateDirection(detached);
                Burst(frame, velocity, direction.Normalized(), impulse, bursts);
            }
            if (EngineSmoking && (_engineTimer -= dt) <= 0f)
            {
                bool blown = (failures & MechanicalFailureFlags.IceBlownTerminal) != 0;
                _engineTimer = MathF.Max(0f, _engineTimer + (_highDetail ? 0.05f : 0.095f) * (blown ? 0.72f : 1f));
                Puff(frame * _engine, velocity, false, blown);
            }
            if (SmokingBrakeMask != 0 && (_brakeTimer -= dt) <= 0f)
            {
                _brakeTimer = MathF.Max(0f, _brakeTimer + (_highDetail ? 0.072f : 0.13f));
                for (int i = 0; i < 4; i++)
                {
                    if ((SmokingBrakeMask & (1 << i)) == 0) continue;
                    Vector3 hub = _wheels[i].IsInsideTree() ? _wheels[i].GlobalPosition : frame * _wheels[i].Position;
                    Puff(hub, velocity, true, false);
                    if (!retired && pit != PitStopPhase.Servicing)
                        for (int s = 0; s < 3; s++)
                            Spark(hub, velocity * 0.38f + frame.Basis.Z * 3.5f, frame.Origin.Y + _floorY);
                }
            }
        }
        _carbon.Advance(dt, Kind.Carbon);
        _sparks.Advance(dt, Kind.Spark);
        _smoke.Advance(dt, Kind.Smoke);
    }

    private static Vector3 EstimateDirection(byte detached)
    {
        int wheels = detached >> 2;
        bool left = (wheels & 0b0101) != 0;
        bool right = (wheels & 0b1010) != 0;
        bool rear = (detached & 2) != 0 || (wheels & 0b1100) != 0;
        return new Vector3(left == right ? 0f : left ? -1f : 1f, 0f, rear ? 1f : -1f);
    }

    private void Burst(Transform3D frame, Vector3 velocity, Vector3 direction, float impulse, int bursts)
    {
        float strength = Mathf.Clamp(impulse / 11500f, 0.12f, 1f);
        float reach = MathF.Min(_halfTrack / MathF.Max(MathF.Abs(direction.X), 0.01f),
            (direction.Z < 0 ? -_axleFront + 0.65f : _axleRear + 0.45f) / MathF.Max(MathF.Abs(direction.Z), 0.1f));
        Vector3 point = frame * new Vector3(direction.X * reach, _floorY + 0.31f, direction.Z * reach);
        Vector3 eject = frame.Basis * direction * (3f + 10f * strength);
        float floor = frame.Origin.Y + _floorY;
        int count = Math.Min(_highDetail ? 28 : 12, bursts * (3 + (int)(strength * (_highDetail ? 12 : 5))));
        for (int i = 0; i < count; i++)
        {
            ref var p = ref _carbon.Spawn(point, floor, 1.2f + Rand());
            p.Speed = velocity * 0.78f + eject * (0.6f + Rand()) + Scatter(2f + strength * 4f);
            p.Size = 0.055f + Rand() * 0.145f;
            p.Angle = Rand() * Mathf.Tau;
            Spark(point, velocity * 0.6f + eject, floor);
            Spark(point, velocity * 0.4f + eject, floor);
        }
    }

    private void Spark(Vector3 origin, Vector3 velocity, float floor)
    {
        ref var p = ref _sparks.Spawn(origin, floor, 0.16f + Rand() * 0.32f);
        p.Speed = velocity + Scatter(5f);
        p.Size = 0.012f + Rand() * 0.011f;
    }

    private void Puff(Vector3 origin, Vector3 velocity, bool brake, bool blown)
    {
        ref var p = ref _smoke.Spawn(origin, 0, (brake ? 0.48f : 0.92f) + Rand() * 0.34f);
        p.Speed = velocity * 0.38f + Vector3.Up * (brake ? 0.55f : 1.35f) + Scatter(0.83f);
        p.Size = (brake ? 0.36f : blown ? 1.26f : 0.78f) * (0.85f + Rand() * 0.35f);
        p.Color = brake ? new Color(0.075f, 0.068f, 0.062f, 0.68f) :
            blown ? new Color(0.95f, 0.96f, 0.98f, 0.85f) : new Color(0.67f, 0.70f, 0.73f, 0.55f);
    }

    private Vector3 Scatter(float factor) => new Vector3(Rand() - 0.5f, Rand(), Rand() - 0.5f) * factor;

    private float Rand()
    {
        _seed ^= _seed << 13;
        _seed ^= _seed >> 17;
        _seed ^= _seed << 5;
        return (_seed >> 8) * (1f / 16777216f);
    }

    private enum Kind { Carbon, Spark, Smoke }

    private struct Particle
    {
        public Vector3 Position, Speed;
        public float Floor, Angle, Size, Age, Life;
        public Color Color;
    }

    /// <summary>Dense active prefix. Recycle slots on saturation, compact by swapping the tail on expiry.</summary>
    private sealed class Batch
    {
        private readonly MultiMesh _mesh;
        private readonly Particle[] _slots;
        private int _next, _visible;
        internal int Count { get; private set; }

        internal Batch(Node3D car, string name, int capacity, Mesh geometry, Material material, bool colors = false)
        {
            _slots = new Particle[capacity];
            _mesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = colors, Mesh = geometry,
                InstanceCount = capacity, VisibleInstanceCount = 0
            };
            car.AddChild(new MultiMeshInstance3D
            {
                Name = name, TopLevel = true, Multimesh = _mesh, MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        internal ref Particle Spawn(Vector3 position, float floor, float life)
        {
            int slot;
            if (Count < _slots.Length) slot = Count++;
            else
            {
                slot = _next;
                _next = (_next + 1) % _slots.Length;
            }
            _slots[slot] = new Particle { Position = position, Floor = floor, Life = life };
            return ref _slots[slot];
        }

        internal void Clear()
        {
            Count = _next = _visible = 0;
            _mesh.VisibleInstanceCount = 0;
        }

        internal void Advance(float dt, Kind kind)
        {
            if (Count == 0) return;
            for (int i = 0; i < Count;)
            {
                ref var p = ref _slots[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    p = _slots[--Count];
                    continue;
                }
                if (kind == Kind.Smoke)
                    p.Speed *= 1f / (1f + dt * 1.75f);
                else
                    p.Speed.Y -= 9.81f * dt;
                p.Position += p.Speed * dt;
                if (kind != Kind.Smoke && p.Position.Y < p.Floor)
                {
                    p.Position.Y = p.Floor;
                    p.Speed.Y *= -0.32f;
                    p.Speed *= 0.78f;
                }
                Draw(i, in p, kind);
                i++;
            }
            if (_visible != Count) _mesh.VisibleInstanceCount = _visible = Count;
        }

        private void Draw(int i, in Particle p, Kind kind)
        {
            float t = p.Age / p.Life;
            Basis basis;
            if (kind == Kind.Smoke)
            {
                float width = p.Size * (0.35f + t * 1.55f);
                basis = Basis.FromScale(new Vector3(width, width, width));
                var color = p.Color;
                color.A *= 1f - t;
                _mesh.SetInstanceColor(i, color);
            }
            else if (kind == Kind.Spark)
            {
                var axis = p.Speed.LengthSquared() > 0.0001f ? p.Speed.Normalized() : Vector3.Forward;
                float width = p.Size * (1f - t);
                basis = Basis.LookingAt(axis, MathF.Abs(axis.Y) > 0.98f ? Vector3.Right : Vector3.Up)
                    * Basis.FromScale(new Vector3(width, width, width * 9f));
            }
            else
            {
                float size = p.Size * MathF.Min(1f, (1f - t) * 6f);
                basis = new Basis(Vector3.Up, p.Angle + t * 19f) * new Basis(Vector3.Right, p.Angle + t * 27f)
                    * Basis.FromScale(new Vector3(size, size * 0.075f, size * 0.48f));
            }
            _mesh.SetInstanceTransform(i, new Transform3D(basis, p.Position));
        }
    }
}
