using SixArena.Core;
using SixArena.Player;
using UnityEngine;

namespace SixArena.Combat
{
    /// <summary>
    /// Marks a character collider with its tactical hit zone so server/offline damage applies
    /// accurate headshot, torso, and limb multipliers while preventing self-damage.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HitboxZone : MonoBehaviour
    {
        [SerializeField] private HitZone zone = HitZone.Body;
        [SerializeField] private CharacterHealth ownerHealth;

        public HitZone Zone => zone;
        public CharacterHealth OwnerHealth => ownerHealth != null ? ownerHealth : (ownerHealth = GetComponentInParent<CharacterHealth>());

        public void Configure(HitZone hitZone, CharacterHealth health)
        {
            zone = hitZone;
            ownerHealth = health;
        }
    }
}
