using Godot;

public partial class ChaseCamera : Camera3D
{
    public Battle B;
    public float Yaw;
    float shake, orbit, orbitT, dragIdle;
    Vector3 focus, look;

    public override void _Ready()
    {
        Fov = 62;
        Current = true;
        focus = B.Active.Position;
    }

    public void Drag(float dx) { Yaw -= dx * .006f * Save.Data.Sensitivity; dragIdle = 2.5f; }
    public void Kick(float s) { if (Save.Data.Shake) shake = Mathf.Max(shake, s); }
    public void Orbit(Vector3 at, float time) { if (Save.Data.Cinematics) { look = at; orbit = orbitT = time; } }
    public void Recenter() => Yaw = B.Active.Rotation.Y;

    public override void _Process(double delta)
    {
        float dt = (float)delta / (float)Mathf.Max(.05, Engine.TimeScale);
        var p = B.Active.Position;
        focus = focus.Lerp(p, Mathf.Min(1, dt * 12));
        shake = Mathf.Max(0, shake - dt * 1.6f);
        dragIdle -= dt;

        float dist = Save.Data.CamDistance, height = Save.Data.CamHeight;
        var aim = focus + Vector3.Up * 1.2f;
        // Frame bosses and locked targets so their telegraphs stay on screen.
        var boss = B.Locked && B.Target != null ? B.Target : B.Enemies.Find(e => e.Boss);
        if (boss != null)
        {
            var to = boss.Position - focus; to.Y = 0;
            if (boss.Boss) { dist += 3.5f; height += 2; }
            aim += to * .28f + Vector3.Up * (boss.Boss ? 1 : 0);
            if (B.Locked && to.Length() > 2 && dragIdle <= 0) Yaw = Mathf.LerpAngle(Yaw, Mathf.Atan2(-to.X, -to.Z), Mathf.Min(1, dt * 3));
        }
        else if (Save.Data.AutoCamera && dragIdle <= 0 && B.Game.Hud.Stick.Length() > .5f && B.Game.Hud.Stick.Y < .3f)
            Yaw = Mathf.LerpAngle(Yaw, B.Active.Rotation.Y, dt * .7f);

        var pos = aim + new Vector3(0, height - 1.2f, dist).Rotated(Vector3.Up, Yaw);
        if (orbit > 0)
        {
            orbit -= dt;
            float k = Mathf.Sin(Mathf.Clamp(orbit / orbitT, 0, 1) * Mathf.Pi);
            var cine = look + new Vector3(0, 2.6f, 6.5f).Rotated(Vector3.Up, Yaw + 1.1f - (orbit / orbitT) * 1.6f);
            pos = pos.Lerp(cine, k);
            aim = aim.Lerp(look + Vector3.Up * 1.3f, k);
        }
        // Stay inside the arena shell so props never block the view.
        var flat = new Vector2(pos.X, pos.Z).LimitLength(Battle.Bound + 3);
        pos = new Vector3(flat.X, pos.Y, flat.Y);
        Position = pos + new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0), 0) * shake * .35f;
        LookAt(aim);
    }
}
