using Godot;

public struct Dmg
{
    public float Amount, Knock, Launch, Poise, Freeze, Root, Slow, Burn;
    public Element Element;
    public Vector3 From;
    public bool Heavy, NoReact;
    public Actor Source;
}

/// Shared body: health, statuses, reactions, knockback. Gameplay only; visuals live in Rig/Vfx.
public partial class Actor : CharacterBody3D
{
    public Battle B;
    public bool Friendly, Dead, Flying, Boss;
    public virtual float Hp { get; set; } = 100;
    public virtual float MaxHp { get; set; } = 100;
    public Element Element;
    public bool ChargingUltimate;
    public float Radius = .45f, Tall = 1.8f, Weight = 1f, PoiseMax = 40;
    public float Frozen, Rooted, Slowed, Burning, Broken, Stun, HitStop, Poise, MarkTime;
    public Element? Mark;
    float burnTick, reactCd;
    public Vector3 Knock;
    protected float VelY;

    public Vector3 Facing => -Basis.Z;
    public Vector3 Center => Position + Vector3.Up * Tall * .55f;
    public bool Airborne => Position.Y > .35f && !Flying;
    public bool Disabled => Frozen > 0 || Broken > 0 || Stun > 0;

    protected void Collider(float radius, float height)
    {
        Radius = radius; Tall = height;
        CollisionLayer = Friendly ? 2u : 4u;
        CollisionMask = 1u;
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = radius, Height = height }, Position = new Vector3(0, height / 2, 0) });
    }

    public void Face(Vector3 dir)
    {
        if (dir.X * dir.X + dir.Z * dir.Z > .001f) Rotation = new Vector3(0, Mathf.Atan2(-dir.X, -dir.Z), 0);
    }

    /// Ticks statuses, gravity and knockback, then moves with the wanted planar velocity.
    protected void Move(Vector3 wanted, float dt)
    {
        reactCd -= dt; Slowed -= dt; Rooted -= dt; Frozen -= dt; Stun -= dt;
        if (Broken > 0 && (Broken -= dt) <= 0) Poise = 0;
        else if (Broken <= 0) Poise = Mathf.Max(0, Poise - dt * PoiseMax * .08f);
        if ((MarkTime -= dt) <= 0) Mark = null;
        if (Burning > 0)
        {
            Burning -= dt;
            if ((burnTick -= dt) <= 0) { burnTick = .5f; Lose(4, new Color("ff7a30")); if (Dead) return; }
        }
        if (Rooted > 0 || Frozen > 0) wanted = Vector3.Zero;
        else if (Slowed > 0) wanted *= .5f;
        if (Flying) VelY = (2.2f - Position.Y) * 4;
        else VelY = Position.Y <= .02f && VelY <= 0 ? 0 : VelY - 26 * dt;
        Velocity = wanted + Knock + Vector3.Up * VelY;
        Knock = Knock.MoveToward(Vector3.Zero, dt * 30);
        MoveAndSlide();
        var p = Position;
        var flat = new Vector2(p.X, p.Z).LimitLength(Battle.Bound - Radius);
        Position = new Vector3(flat.X, Mathf.Max(0, p.Y), flat.Y);
        // Being launched into the edge of the stage is a wall slam.
        if (Knock.LengthSquared() > 64 && flat.DistanceSquaredTo(new Vector2(p.X, p.Z)) > .0004f)
        {
            Knock = -Knock * .35f;
            B.Vfx.Debris(Position + Vector3.Up, new Color("8a807a"), 12);
            B.Vfx.Shockwave(Position, 3, Colors.White);
            B.Camera.Kick(.3f);
            Audio.Play("break", .8f);
            if (this is Enemy) { Stun = Mathf.Max(Stun, Boss ? 0 : .6f); Lose(12, Colors.Orange); if (Dead) return; }
        }
        if (Position.Y <= 0 && VelY < 0) VelY = 0;
    }

    public void Jump(float speed) { VelY = speed; Position += Vector3.Up * .05f; }

    /// Return true to ignore the hit entirely (dodge, invulnerability).
    protected virtual bool Evade(in Dmg d) => false;
    protected virtual float Guard(in Dmg d) => 1f;
    /// Lets a defender soften a hit (blocking) before it is applied.
    protected virtual void Filter(ref Dmg d) { }
    protected virtual void Hurt(in Dmg d, float amount) { }
    protected virtual void Die() { }

    /// A technique clash takes the place of a charged ultimate.
    public virtual void CancelUltimate() => ChargingUltimate = false;

    public void Lose(float amount, Color c)
    {
        if (Dead) return;
        Hp -= amount;
        B.Vfx.Number(Center + Vector3.Up * .6f, Mathf.RoundToInt(amount).ToString(), c);
        if (Hp <= 0) { Hp = 0; Dead = true; Die(); }
    }

    public void TakeHit(Dmg d)
    {
        if (Dead || Evade(d)) return;
        Filter(ref d);
        float amount = d.Amount * Guard(d);
        var color = Fighters.Of(d.Element).Color;
        if (Frozen > 0 && d.Heavy) { amount *= 1.4f; Frozen = 0; B.Say("SHATTER", color); B.Vfx.Sparks(Center, new Color("cfefff")); }
        if (Broken > 0) amount *= 1.6f;
        if (!d.NoReact && reactCd <= 0)
        {
            var (mult, name) = Mark is Element m ? Reactions.React(m, d.Element) : (1f, "");
            if (name != "")
            {
                amount *= mult;
                reactCd = Boss ? 2.5f : 1f;
                var first = Mark.Value;
                Mark = null;
                B.React(this, name, first, d);
                if (Dead) return;
            }
            else if (d.Element != Element.Wind || Mark == null) { Mark = d.Element; MarkTime = 5; }
        }
        float control = Boss ? .25f : 1f;
        Frozen = Mathf.Max(Frozen, d.Freeze * control);
        Rooted = Mathf.Max(Rooted, d.Root * control);
        Slowed = Mathf.Max(Slowed, d.Slow);
        Burning = Mathf.Max(Burning, d.Burn);
        var away = Position - d.From; away.Y = 0;
        if (away.LengthSquared() > .01f) Knock += away.Normalized() * d.Knock / Weight;
        if (d.Launch > 0 && !Boss && Weight < 2.5f) Jump(d.Launch / Mathf.Sqrt(Weight));
        else if (Airborne && !Boss) Jump(3); // juggle
        if (Broken <= 0 && (Poise += d.Poise) >= PoiseMax) { Broken = Boss ? 4.5f : 1.6f; if (Boss) B.Say("BROKEN!", Colors.Gold); }
        HitStop = d.Heavy ? .09f : .045f;
        B.Vfx.Sparks(Center, color);
        Audio.Play(d.Heavy ? "heavy" : "hit");
        Hurt(d, amount);
        Lose(amount, d.Heavy ? Colors.Orange : color.Lightened(.4f));
    }
}
