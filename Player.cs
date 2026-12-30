using Godot;

public partial class Player : Body
{
    public Main Game;
    public int[] Team = { 0, 1, 2 };
    public int Active;
    public float[] Hp = { 100, 100, 100 };
    public float Energy, SkillCd, SwitchCd;
    float attackCd, comboTime, dodge, dodgeCd;
    int combo;

    public FighterData Data => Elements.Roster[Team[Active]];

    public override void _Ready() { Build(1.1f); Mat.AlbedoColor = Data.Color; }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        SkillCd -= dt; SwitchCd -= dt; attackCd -= dt; dodgeCd -= dt;
        if ((comboTime -= dt) <= 0) combo = 0;
        var s = Game.Hud.Stick;
        var move = new Vector3(s.X, 0, s.Y).Rotated(Vector3.Up, Game.Yaw);
        float speed = Data.Speed;
        if (dodge > 0) { dodge -= dt; speed = 18; move = -Basis.Z; }
        else Face(move);
        Velocity = new Vector3(move.X * speed, Velocity.Y - 25 * dt, move.Z * speed);
        MoveAndSlide();
        if (Position.Length() > 22) Position = Position.Normalized() * 22;
    }

    void Aim()
    {
        var t = Game.Nearest(Position, 7);
        if (t != null) Face(t.Position - Position);
    }

    void Area(float radius, float damage, bool frontOnly)
    {
        foreach (var e in Game.Enemies.ToArray())
        {
            var to = e.Position - Position;
            if (to.Length() > radius || (frontOnly && to.Length() > 1 && to.Normalized().Dot(-Basis.Z) < 0.3f)) continue;
            e.Hit(damage, Data.Element);
            Energy = Mathf.Min(100, Energy + 6);
        }
        Game.Ring(Position, radius, Data.Color);
    }

    public void Attack()
    {
        if (attackCd > 0) return;
        Aim();
        combo = combo % 3 + 1;
        comboTime = 0.8f;
        attackCd = combo == 3 ? 0.55f : 0.25f;
        Area(Data.Reach, Data.Damage * (combo == 3 ? 1.8f : 1f), true);
    }

    public void Skill() { if (SkillCd > 0) return; Aim(); SkillCd = 6; Area(Data.SkillRadius, Data.Damage * 2.2f, false); }
    public void Burst() { if (Energy < 100) return; Area(11, Data.Damage * 6, false); Energy = 0; Game.Say(Data.Element.ToString().ToUpper() + " BURST"); Game.Shake = 0.5f; }
    public void Dodge() { if (dodgeCd > 0) return; dodge = 0.22f; dodgeCd = 0.8f; }
    public void Jump() { if (IsOnFloor()) Velocity = new Vector3(Velocity.X, 9, Velocity.Z); }

    public void Switch(bool forced = false)
    {
        if (SwitchCd > 0 && !forced) return;
        for (int i = 1; i < 3; i++)
        {
            int next = (Active + i) % 3;
            if (Hp[next] <= 0) continue;
            Active = next; SwitchCd = 1; Mat.AlbedoColor = Data.Color;
            Game.Ring(Position, 2.5f, Data.Color);
            return;
        }
    }

    public void NextTeam()
    {
        for (int i = 0; i < 3; i++) Team[i] = (Team[i] + 1) % Elements.Roster.Length;
        Mat.AlbedoColor = Data.Color;
    }

    public void Hurt(float damage)
    {
        if (dodge > 0) { Game.Say("DODGED"); return; }
        if ((Hp[Active] -= damage) > 0) return;
        Switch(true);
        if (Hp[Active] <= 0) Game.GetTree().CallDeferred(SceneTree.MethodName.ReloadCurrentScene);
    }
}
