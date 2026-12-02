using System;
using UnityEngine;

namespace SixArena.Player
{
    [Serializable]
    public struct CharacterCommand
    {
        public Vector2 Move;
        public Vector2 Look;
        public bool WalkHeld;
        public bool SprintHeld;
        public bool JumpPressed;
        public bool CrouchHeld;
        public bool CrouchPressed;
        public bool PronePressed;
        public bool SlidePressed;
        public bool AimHeld;
        public bool PausePressed;
        public bool FirePressed;
        public bool FireHeld;
        public bool ReloadPressed;
        public bool PrimaryWeaponPressed;
        public bool SecondaryWeaponPressed;
        public bool MeleeWeaponPressed;
        public bool GrenadeWeaponPressed;
        public bool MeleePressed;
        public bool GrenadePressed;
        public bool InteractPressed;
        public bool InteractHeld;
        public bool HealPressed;
        public bool CameraTogglePressed;
        public bool InventoryPressed;
        public bool FireModePressed;
        public bool InspectPressed;
        public bool HolsterTogglePressed;
        public bool ScopeTogglePressed;
    }
}
