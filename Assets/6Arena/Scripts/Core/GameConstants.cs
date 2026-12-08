namespace SixArena.Core
{
    /// <summary>
    /// Centralized constants for networking, match rules, simulation rates, layers, and scenes.
    /// </summary>
    public static class GameConstants
    {
        public const string GameTitle = "6Arena";
        public const string GameVersion = "0.1.0";

        // Networking & LAN Discovery
        public const ushort DefaultGamePort = 7777;
        public const ushort LanDiscoveryPort = 47777;
        public const string LanDiscoveryMagic = "6ARENA_LAN_V1";
        public const string LanDiscoveryResponseMagic = "6ARENA_LAN_V2";
        public const string LanDiscoveryProbeMagic = "6ARENA_LAN_PROBE_V1";
        public const string LanDiscoveryCloseMagic = "6ARENA_LAN_CLOSE_V1";
        public const string WebSocketPath = "/6arena";
        public const int MinPlayers = 2;
        public const int ClassicRoomPlayers = 6;
        public const int MaxPlayers = 12;
        public const int RequiredReadyPlayers = ClassicRoomPlayers;
        public const int ServerSimulationTickRate = 60;
        public const int ServerSnapshotSendRate = 60;
        public const float MaxLagCompensationSeconds = 0.25f;
        public const float HitboxHistoryWindowSeconds = 1.0f;
        public const float DisconnectTimeoutSeconds = 15.0f;

        // Match Defaults
        public const float DefaultMatchDurationSeconds = 600f;
        public const float TdmMatchDurationSeconds = 180f;
        public const float TdmRespawnDelaySeconds = 3.0f;
        public const float PreMatchCountdownSeconds = 5.0f;
        public const float KillcamDurationSeconds = 4.0f;

        // Scene Names
        public const string SceneMainMenu = "MainMenu";
        public const string SceneLobby = "Lobby";
        public const string SceneBattlefield = "Battlefield";
        public const string SceneBRIsland = "BRIsland";
        public const string SceneTraining = "Training";

        // Layer Names
        public const string LayerPlayer = "Player";
        public const string LayerLocalPlayerModel = "LocalPlayerModel";
        public const string LayerRemotePlayerModel = "RemotePlayerModel";
        public const string LayerHitbox = "Hitbox";
        public const string LayerEnvironment = "Environment";
        public const string LayerDestructible = "Destructible";
        public const string LayerProjectile = "Projectile";
        public const string LayerWeaponPreview = "WeaponPreview";
        public const string LayerMinimapOnly = "MinimapOnly";

        // Tag Names
        public const string TagSpawnPoint = "SpawnPoint";
        public const string TagDestructible = "Destructible";
        public const string TagWeaponPreview = "WeaponPreview";
        public const string TagHitboxHead = "HitboxHead";
        public const string TagHitboxBody = "HitboxBody";
        public const string TagHitboxLimb = "HitboxLimb";
        public const string TagIndoorAudioZone = "IndoorAudioZone";
        public const string TagDoor = "Door";
    }
}
