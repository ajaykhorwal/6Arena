using System;

namespace SixArena.Core
{
    /// <summary>
    /// Authoritative match configuration replicated to lobby clients and used by the dedicated server.
    /// </summary>
    [Serializable]
    public struct MatchConfig
    {
        public string serverName;
        public ushort port;
        public int minPlayers;
        public int maxPlayers;
        public float matchDurationSeconds;
        public float countdownSeconds;
        public bool armorEnabled;
        public WeatherMode weatherMode;

        public static MatchConfig CreateDefault()
        {
            return new MatchConfig
            {
                serverName = "6Arena Tactical LAN",
                port = GameConstants.DefaultGamePort,
                minPlayers = GameConstants.MinPlayers,
                maxPlayers = GameConstants.MaxPlayers,
                matchDurationSeconds = GameConstants.DefaultMatchDurationSeconds,
                countdownSeconds = GameConstants.PreMatchCountdownSeconds,
                armorEnabled = true,
                weatherMode = WeatherMode.ClearDay
            };
        }
    }
}
