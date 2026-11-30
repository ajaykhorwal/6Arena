namespace SixArena.Core
{
    /// <summary>
    /// Physical surface classification used for footsteps, bullet impacts, penetration, and decals.
    /// </summary>
    public enum SurfaceType : byte
    {
        Dirt = 0,
        Grass = 1,
        Rock = 2,
        Wood = 3,
        Metal = 4,
        Glass = 5,
        Concrete = 6,
        Flesh = 7
    }

    /// <summary>
    /// Playable weapon categories. Every player selects one Primary and carries the standard Pistol.
    /// </summary>
    public enum WeaponId : byte
    {
        None = 0,
        AssaultRifle = 1,
        SMG = 2,
        SniperRifle = 3,
        Shotgun = 4,
        Pistol = 5
    }

    /// <summary>
    /// Weapon equip slots.
    /// </summary>
    public enum WeaponSlot : byte
    {
        Primary = 0,
        Secondary = 1
    }

    /// <summary>
    /// Fire modes supported by weapons.
    /// </summary>
    public enum FireMode : byte
    {
        SemiAuto = 0,
        FullAuto = 1,
        Burst = 2,
        BoltAction = 3,
        PumpAction = 4
    }

    /// <summary>
    /// Tactical hit zone multipliers for server-authoritative damage calculation.
    /// </summary>
    public enum HitZone : byte
    {
        Body = 0,
        Head = 1,
        Limb = 2
    }

    /// <summary>
    /// Optional environmental weather states for the Battlefield scene.
    /// </summary>
    public enum WeatherMode : byte
    {
        ClearDay = 0,
        Overcast = 1,
        Rain = 2,
        Night = 3
    }

    /// <summary>
    /// High-level match lifecycle states managed exclusively by the server.
    /// </summary>
    public enum MatchPhase : byte
    {
        Lobby = 0,
        Countdown = 1,
        InProgress = 2,
        MatchOver = 3
    }
}
