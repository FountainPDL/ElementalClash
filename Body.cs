using Godot;

public partial class Body : CharacterBody3D
{
    public StandardMaterial3D Mat = new();

    public void Build(float scale)
    {
        AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.4f * scale, Height = 1.8f * scale }, MaterialOverride = Mat, Position = new Vector3(0, 0.9f * scale, 0) });
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.15f, 0.2f) * scale }, Position = new Vector3(0, 1.4f * scale, -0.38f * scale) });
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.4f * scale, Height = 1.8f * scale }, Position = new Vector3(0, 0.9f * scale, 0) });
    }

    public void Face(Vector3 dir)
    {
        if (new Vector2(dir.X, dir.Z).LengthSquared() > 0.001f)
            Rotation = new Vector3(0, Mathf.Atan2(-dir.X, -dir.Z), 0);
    }
}
