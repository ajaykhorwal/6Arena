using UnityEngine;

namespace SixArena.Combat
{
    [DisallowMultipleComponent]
    public sealed class CombatHud : MonoBehaviour
    {
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private SixArena.Player.CharacterHealth playerHealth;
        [SerializeField] private bool showCrosshair = true;

        private void OnGUI()
        {
            if (weaponController == null)
                weaponController = FindFirstObjectByType<WeaponController>();
            if (playerHealth == null)
                playerHealth = FindFirstObjectByType<SixArena.Player.CharacterHealth>();

            if (showCrosshair)
            {
                float size = weaponController != null && weaponController.IsAiming ? 5f : 8f;
                float centerX = Screen.width * 0.5f;
                float centerY = Screen.height * 0.5f;
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(centerX - size, centerY - 1f, size * 2f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(centerX - 1f, centerY - size, 2f, size * 2f), Texture2D.whiteTexture);
            }

            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold
            };

            if (playerHealth != null)
                GUI.Label(new Rect(20f, Screen.height - 70f, 260f, 30f),
                    $"Health {playerHealth.CurrentHealth:0}/{playerHealth.MaximumHealth:0}",
                    style);

            if (weaponController != null)
            {
                string ammo = $"{weaponController.MagazineAmmo} / {weaponController.ReserveAmmo}";
                GUI.Label(new Rect(Screen.width - 190f, Screen.height - 70f, 170f, 30f),
                    $"AR Ammo {ammo}",
                    style);

                if (weaponController.IsReloading)
                {
                    GUI.Label(new Rect(Screen.width * 0.5f - 70f, Screen.height - 110f, 140f, 30f),
                        $"Reload {(weaponController.ReloadProgress * 100f):0}%",
                        style);
                }
            }
        }
    }
}
