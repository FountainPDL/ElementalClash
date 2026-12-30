using System.Collections.Generic;
using Godot;

public partial class Main : Node3D
{
    public Player Player;
    public Hud Hud;
    public readonly List<Enemy> Enemies = new();
    public float Yaw, Shake;
    public int Wave;
    Camera3D camera;

    public override void _Ready()
    {
        AddChild(new WorldEnvironment { Environment = new Godot.Environment {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("1a1035"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color("8877bb") } });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-55, 30, 0) });

        var floor = new StaticBody3D();
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(60, 1, 60) }, Position = new Vector3(0, -0.5f, 0) });
        floor.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 23, BottomRadius = 16, Height = 2 }, Position = new Vector3(0, -1, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("3b3350") } });
        AddChild(floor);
        for (int i = 0; i < 10; i++)
        {
            var at = new Vector3(0, 2, 22).Rotated(Vector3.Up, i * Mathf.Tau / 10);
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1, 4, 1) }, Position = at,
                MaterialOverride = new StandardMaterial3D { AlbedoColor = Elements.Roster[i].Color } });
        }

        Player = new Player { Game = this };
        AddChild(Player);
        camera = new Camera3D { Fov = 65 };
        AddChild(camera);
        var layer = new CanvasLayer();
        AddChild(layer);
        Hud = new Hud { Game = this };
        layer.AddChild(Hud);
    }

    public override void _Process(double delta)
    {
        if (Enemies.Count == 0) Spawn();
        Shake = Mathf.Max(0, Shake - (float)delta);
        var jitter = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0), 0) * Shake * 0.3f;
        camera.Position = Player.Position + new Vector3(0, 6, 9).Rotated(Vector3.Up, Yaw) + jitter;
        camera.LookAt(Player.Position + Vector3.Up);
    }

    void Spawn()
    {
        Wave++;
        Say($"WAVE {Wave}");
        int count = Mathf.Min(2 + Wave, 10);
        for (int i = 0; i < count; i++)
        {
            var e = new Enemy { Game = this, Hp = 70 + Wave * 10, Position = new Vector3(0, 0.1f, 14).Rotated(Vector3.Up, i * Mathf.Tau / count) };
            Enemies.Add(e);
            AddChild(e);
        }
    }

    public Enemy Nearest(Vector3 from, float range)
    {
        Enemy best = null;
        foreach (var e in Enemies)
            if (e.Position.DistanceTo(from) < range) { best = e; range = e.Position.DistanceTo(from); }
        return best;
    }

    public void Kill(Enemy e) { if (Enemies.Remove(e)) e.QueueFree(); }
    public void Say(string text) { Hud.Message = text; Hud.MessageTime = 1.2f; }

    public void Ring(Vector3 at, float radius, Color color)
    {
        var ring = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.85f, OuterRadius = 1f }, Position = at + Vector3.Up * 0.3f, Scale = Vector3.One * 0.3f,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } };
        AddChild(ring);
        var tween = ring.CreateTween();
        tween.TweenProperty(ring, "scale", Vector3.One * radius, 0.2);
        tween.TweenCallback(Callable.From(ring.QueueFree));
    }
}
