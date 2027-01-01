using Godot;

/// Action camera. Follows with a smoothed lead, keeps the fight (not just the hero) in frame,
/// turns gently toward the current opponent, and climbs instead of squashing at the arena edge.
public partial class ChaseCamera : Camera3D
{
    public Battle B;
    public float Yaw;
    public Actor Subject { get; private set; }
    const float Edge = 23f;
    float shake, orbit, orbitT, dragIdle = 9, height, spread;
    Vector3 focus, offset, look, lastPlayer, velocity;

    public override void _Ready()
    {
        Fov = 62;
        Current = true;
        focus = lastPlayer = B.Active.Position;
        height = Save.Data.CamHeight;
        Follow(1);
    }

    public void Drag(Vector2 rel)
    {
        Yaw -= rel.X * .006f * Save.Data.Sensitivity;
        height = Mathf.Clamp(height + rel.Y * .012f * Save.Data.Sensitivity, 2.4f, 10f);
        dragIdle = 0;
    }

    public void Kick(float s) { if (Save.Data.Shake) shake = Mathf.Max(shake, s); }
    public void Orbit(Vector3 at, float time) { if (Save.Data.Cinematics) { look = at; orbit = orbitT = time; } }

    static float Damp(float rate, float dt) => 1 - Mathf.Exp(-rate * dt);

    /// Lock target, else boss, else the closest threat, with hysteresis so it doesn't flicker between foes.
    Actor Pick()
    {
        if (B.Locked && B.Target != null && !B.Target.Dead) return B.Target;
        var p = B.Active.Position;
        float Score(Actor e) => e.Position.DistanceTo(p) - e.Radius - (e.Boss ? 14 : 0) - (e.ChargingUltimate ? 6 : 0);
        var best = Subject != null && IsInstanceValid(Subject) && !Subject.Dead && B.Enemies.Contains(Subject) ? Subject : null;
        float bestScore = best != null ? Score(best) - 3.5f : float.MaxValue;
        foreach (var e in B.Enemies)
            if (!e.Dead && e != best && Score(e) < bestScore) { best = e; bestScore = Score(e); }
        return best != null && (best.Boss || best is Fighter || best.Position.DistanceTo(p) < 17) ? best : null;
    }

    void Follow(float dt)
    {
        var p = B.Active.Position;
        var moved = (p - lastPlayer) / Mathf.Max(dt, .001f);
        lastPlayer = p;
        // Blinks and switches must not read as enormous speed.
        velocity = moved.Length() < 40 ? velocity.Lerp(new Vector3(moved.X, 0, moved.Z), Damp(6, dt)) : Vector3.Zero;

        Subject = Pick();
        var lead = (velocity * .16f).LimitLength(1.4f);
        var goal = new Vector3(p.X, p.Y * .55f, p.Z) + lead;
        focus = focus.Lerp(goal, Damp(focus.DistanceTo(goal) > 4 ? 14 : 10, dt));

        var want = Vector3.Zero;
        float wantSpread = 0;
        var forward = Vector3.Forward.Rotated(Vector3.Up, Yaw);
        var right = forward.Cross(Vector3.Up);
        if (Subject != null)
        {
            var to = Subject.Position - p; to.Y = 0;
            // A rival is the whole fight: frame the pair from their midpoint.
            bool duel = Subject is Fighter;
            want = to * (duel ? .48f : .38f);
            // Clamp in screen space so the hero can never be pushed out of frame.
            float f = Mathf.Clamp(want.Dot(forward), duel ? -3f : -1.8f, duel ? 6f : 2.6f), r = Mathf.Clamp(want.Dot(right), -3.6f, 3.6f);
            want = forward * f + right * r;
            wantSpread = Mathf.Clamp((to.Length() - 4) * .42f, 0, 5) + (Subject.Boss ? 3 : 0);
        }
        offset = offset.Lerp(want, Damp(4, dt));
        spread = Mathf.Lerp(spread, wantSpread, Damp(2.5f, dt));
        Turn(p, dt);
    }

    void Turn(Vector3 p, float dt)
    {
        dragIdle += dt;
        if (dragIdle < 1.6f || (!Save.Data.AutoCamera && !B.Locked)) return;
        var stick = B.Game.Hud.Stick;
        if (Subject != null)
        {
            var to = Subject.Position - p; to.Y = 0;
            if (to.Length() < 1.8f + Subject.Radius) return; // too close for a stable angle
            float error = Mathf.AngleDifference(Yaw, Mathf.Atan2(-to.X, -to.Z));
            float dead = B.Locked ? .08f : Subject is Fighter ? .12f : Subject.Boss ? .22f : .42f;
            // Running away on purpose: don't swing the view round and reverse the controls.
            if (!B.Locked && Subject is not Fighter && stick.Y > .45f && Mathf.Abs(error) > 1.6f) return;
            float excess = Mathf.Abs(error) - dead;
            if (excess <= 0) return;
            bool tight = B.Locked || Subject is Fighter;
            float rate = Mathf.Min(excess * (tight ? 5f : 2.2f), tight ? 3.6f : 1.7f);
            Yaw += Mathf.Sign(error) * rate * dt;
        }
        else if (stick.Length() > .5f && stick.Y < .3f)
            Yaw = Mathf.RotateToward(Yaw, B.Active.Rotation.Y, dt * .9f * Mathf.Abs(stick.X));
    }

    public override void _Process(double delta)
    {
        // Camera runs on real time so slow-motion beats don't make it sluggish.
        float dt = Mathf.Min(.05f, (float)delta / (float)Mathf.Max(.05, Engine.TimeScale));
        Follow(dt);
        shake = Mathf.Max(0, shake - dt * 1.6f);

        float dist = Save.Data.CamDistance * .9f + spread, up = height * .85f - 1f + spread * .45f;
        var aim = focus + offset + Vector3.Up * 1.2f;
        var back = new Vector3(0, 0, 1).Rotated(Vector3.Up, Yaw);
        var pos = aim + back * dist + Vector3.Up * up;
        // At the rim, pull in horizontally and rise by the same length, so the framing distance holds.
        if (new Vector2(pos.X, pos.Z).Length() > Edge)
        {
            float low = .3f, high = 1f;
            for (int i = 0; i < 10; i++)
            {
                float mid = (low + high) / 2;
                var q = aim + back * dist * mid;
                if (new Vector2(q.X, q.Z).Length() > Edge) high = mid; else low = mid;
            }
            float flat = dist * low;
            pos = aim + back * flat + Vector3.Up * Mathf.Sqrt(Mathf.Max(up * up, dist * dist + up * up - flat * flat));
        }

        if (orbit > 0)
        {
            orbit -= dt;
            float k = Mathf.SmoothStep(0, 1, Mathf.Sin(Mathf.Clamp(orbit / orbitT, 0, 1) * Mathf.Pi));
            var cine = look + new Vector3(0, 2.6f, 6.5f).Rotated(Vector3.Up, Yaw + 1.1f - orbit / orbitT * 1.6f);
            pos = pos.Lerp(cine, k);
            aim = aim.Lerp(look + Vector3.Up * 1.3f, k);
        }
        Position = pos + new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0), 0) * shake * .35f;
        LookAt(aim);
    }
}
