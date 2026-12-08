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
    /// High-level weapon category for animation, ballistics, and UI behavior.
    /// </summary>
    public enum WeaponCategory : byte
    {
        AssaultRifle = 0,
        SMG = 1,
        Shotgun = 2,
        SniperRifle = 3,
        Pistol = 4,
        Melee = 5,
        Grenade = 6
    }

    /// <summary>
    /// Playable weapon identifiers.
    /// </summary>
    public enum WeaponId : byte
    {
        None = 0,
        AssaultRifle = 1,
        SMG = 2,
        SniperRifle = 3,
        Shotgun = 4,
        Pistol = 5,
        CombatKnife = 6,
        FragGrenade = 7,
        SmokeGrenade = 8,
        FlashGrenade = 9
    }

    /// <summary>
    /// Weapon equip slots.
    /// </summary>
    public enum WeaponSlot : byte
    {
        Primary = 0,
        Secondary = 1,
        Melee = 2,
        Throwable = 3,
        Unarmed = 4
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
    /// Loot rarity tiers for Battle Royale ground loot, crates, and attachments.
    /// </summary>
    public enum LootRarity : byte
    {
        Common = 0,
        Uncommon = 1,
        Rare = 2,
        Epic = 3,
        Legendary = 4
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

    /// <summary>
    /// Supported multiplayer match modes.
    /// </summary>
    public enum MatchMode : byte
    {
        BattleRoyale = 0, // Solo Battle Royale
        TeamDeathmatch = 1,
        BattleRoyaleDuo = 2,
        BattleRoyaleSquad = 3
    }
}
