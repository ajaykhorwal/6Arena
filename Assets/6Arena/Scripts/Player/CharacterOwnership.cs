using System;
using UnityEngine;

namespace SixArena.Player
{
    [DisallowMultipleComponent]
    public sealed class CharacterOwnership : MonoBehaviour
    {
        [SerializeField] private bool isLocallyOwned;
        [SerializeField] private ulong ownerClientId;

        public bool IsLocallyOwned => isLocallyOwned;
        public ulong OwnerClientId => ownerClientId;
        public event Action<bool> LocalOwnershipChanged;

        public void SetOwnership(ulong clientId, bool locallyOwned)
        {
            ownerClientId = clientId;
            if (isLocallyOwned == locallyOwned)
                return;

            isLocallyOwned = locallyOwned;
            LocalOwnershipChanged?.Invoke(isLocallyOwned);
        }
    }
}
