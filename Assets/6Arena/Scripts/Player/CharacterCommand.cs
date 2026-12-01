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
        public bool SlidePressed;
        public bool AimHeld;
        public bool PausePressed;
        public bool FirePressed;
        public bool ReloadPressed;
    }
}
