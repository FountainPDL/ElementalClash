using Godot;

public partial class Enemy : Body
{
    public float Hp = 80;
    public Main Game;
    Element? mark;
    float markTime, windup, cooldown = 1.5f, stagger;

    public override void _Ready() { Build(1f); Mat.AlbedoColor = new Color("555566"); }

    public void Hit(float damage, Element element)
    {
        var (mult, name) = mark is Element m ? Elements.React(m, element) : (1f, "");
        if (name != "") { Game.Say(name); mark = null; }
        else { mark = element; markTime = 4; }
        Hp -= damage * mult;
        stagger = 0.25f;
        windup = 0;
        if (Hp <= 0) Game.Kill(this);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if ((markTime -= dt) <= 0) mark = null;
        cooldown -= dt;
        var to = Game.Player.Position - Position;
        to.Y = 0;
        var move = Vector3.Zero;
        if (stagger > 0) stagger -= dt;
        else if (windup > 0)
        {
            // Yellow means an attack is coming: dodge or step away.
            if ((windup -= dt) <= 0) { if (to.Length() < 2.4f) Game.Player.Hurt(9); cooldown = 2; }
        }
        else if (to.Length() > 1.8f) move = to.Normalized() * 3f;
        else if (cooldown <= 0) windup = 0.7f;
        Face(to);
        Velocity = new Vector3(move.X, IsOnFloor() ? 0 : Velocity.Y - 25 * dt, move.Z);
        MoveAndSlide();
        Mat.AlbedoColor = windup > 0 ? Colors.Yellow : mark is Element e ? Elements.Roster[System.Array.FindIndex(Elements.Roster, f => f.Element == e)].Color.Darkened(0.3f) : new Color("555566");
    }
}
