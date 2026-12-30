using Godot;

/// Floor: 0 stone tiles, 1 cracked basalt, 2 sand, 3 snow/ice, 4 metal plates, 5 grass/moss, 6 crystal, 7 void, 8 planks.
/// Fluid ring: "" none, "lava", "water", "void", "cloud". Motes: particle style name.
public record ArenaDef(string Name, string Props, int Floor, string FloorA, string FloorB, string SkyTop, string SkyLow,
    string Fog, float FogDensity, string Sun, float SunEnergy, float SunPitch, string Ambient, string Fluid, string Motes, string Accent);

public static class Arenas
{
    public static readonly ArenaDef[] All =
    {
        new("Volcanic Caldera", "volcano", 1, "2a2022", "ff5a14", "1c0b12", "a2361c", "6b2414", .012f, "ffb27a", 1.1f, -28, "7a4a44", "lava", "ember", "ff6a20"),
        new("Sunken Ruins", "ruins", 0, "3e5c5a", "24403f", "06222e", "2a7f86", "1d5f66", .018f, "a8fff0", .9f, -60, "4f8a92", "water", "bubble", "5fe8d0"),
        new("Desert Pyramid", "pyramid", 2, "d0a860", "a87c3c", "3a6ea8", "f0c878", "d8ac68", .009f, "ffe0a8", 1.3f, -35, "9a8060", "", "dust", "ffcf5a"),
        new("Cloud Airships", "airships", 8, "8a6444", "5c3f2a", "2a5ab0", "c8ddf5", "aac4e8", .007f, "fff4dc", 1.2f, -45, "8aa0c8", "cloud", "dust", "ffd27a"),
        new("Glacial Throne", "glacier", 3, "cfe4f4", "88b0d8", "14284a", "9cc4e6", "8fb4d8", .016f, "dcefff", 1.0f, -30, "6c90c0", "water", "snow", "9be8ff"),
        new("Power Station Canyon", "power", 4, "505660", "30343c", "0e1020", "46507a", "303a60", .012f, "b8c8ff", .9f, -50, "5a6898", "", "spark", "ffe23c"),
        new("Ancient Great Tree", "greattree", 5, "4c7a34", "34552a", "143024", "8ac878", "4a8050", .013f, "f4ffc8", 1.1f, -55, "6a9068", "water", "leaf", "7cff6a"),
        new("Mountain Sanctuary", "sanctuary", 0, "8c887c", "66625a", "33508c", "e8b8a0", "b09aa8", .008f, "ffd8b0", 1.15f, -32, "8c84a0", "cloud", "petal", "ff7a8a"),
        new("Corrupted City", "city", 0, "3a2f46", "c23cff", "10061c", "4a1864", "3a1452", .016f, "d090ff", .85f, -48, "70488a", "void", "mote", "d040ff"),
        new("Clockwork Foundry", "foundry", 4, "7a5a32", "4a3620", "180e08", "70481c", "503418", .012f, "ffc878", 1.0f, -52, "8a6a48", "lava", "spark", "ffaa33"),
        new("Geothermal Plant", "geothermal", 4, "48524e", "2c3432", "101a1c", "587874", "4a6864", .017f, "d8fff4", .95f, -50, "668880", "water", "steam", "4affc8"),
        new("Astral Observatory", "observatory", 0, "2c3460", "8aa0ff", "03041a", "281c5c", "141440", .006f, "c8d0ff", .8f, -42, "6a70b0", "cloud", "star", "8aa8ff"),
        new("Bioluminescent Cavern", "cavern", 5, "14303a", "1affc0", "02080e", "0c2c3a", "0a2430", .022f, "7ae8ff", .55f, -65, "3a7884", "water", "mote", "2affd0"),
        new("Void Spire", "voidspire", 7, "17102a", "7a3cff", "000004", "1c0838", "12062a", .010f, "b090ff", .85f, -40, "584888", "void", "mote", "9a5cff"),
        new("Sky Clockwork Altar", "altar", 4, "c0a060", "80602c", "1c3c80", "f8d0a0", "c0b0c0", .006f, "fff0c8", 1.25f, -38, "90889c", "cloud", "dust", "ffd860"),
        new("Crystal Tree Sanctuary", "crystal", 6, "486890", "b0f0ff", "0a0c2c", "5a58a8", "383c78", .011f, "d8e8ff", 1.0f, -46, "7880c0", "water", "mote", "8affff"),
    };
}
