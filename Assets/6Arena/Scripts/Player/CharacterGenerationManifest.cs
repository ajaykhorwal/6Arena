using UnityEngine;

namespace SixArena.Player
{
    public sealed class CharacterGenerationManifest : ScriptableObject
    {
        [SerializeField] private int version = 1;

        public int Version => version;
    }
}
