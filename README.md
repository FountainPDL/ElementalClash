# Elemental Clash
3D elemental action-fighter for Android (Godot 4.4, C#, Compatibility renderer).
Every push to `main` builds an APK and publishes it under **Releases**. Nothing needs to run on your own device.

## In the game
- Free 3D movement, chase camera with lock-on and boss framing, touch controls (movable, resizable, left-handed).
- Ten fighters, each with its own combo, charged attack, skill, burst, assist and awakening.
- Three-fighter teams: switching, switch-in strikes, assists, Trinity Clash team technique.
- Elemental reactions, projectile clashes, burst-versus-ultimate clash.
- Perfect dodge, counters (Water, Light, Darkness), escape from holds.
- Enemy types: melee, caster, shielded, flanker, area control, flying, elite, corrupted echo.
- Bosses: Ancient Titan (2 phases), The Catalyst (3 phases).
- Sixteen arenas, Arcade, Survival, Boss Rush, Training, settings, quality tiers, versioned save.

## Not there yet
- Hand-made character models and skeletal animation. Fighters are built and animated in code.
- Painted PBR textures, portraits, recorded music and sound. Shaders and audio are generated.
- Choreographed cinematics. Ultimates use short camera moves and effects.
- Story mode. `src/data/Encounters.cs` holds the mission and dialogue records it will build on.
- Shared-health team battles.
- Balance and performance on real phones have not been measured.

## Layout
`src/data` fighters, arenas, encounters · `src/actors` fighters, enemies, rig · `src/combat` battle rules, camera ·
`src/arenas` environments · `src/ui` HUD, menus · `src/vfx`, `src/audio`, `src/core`.
