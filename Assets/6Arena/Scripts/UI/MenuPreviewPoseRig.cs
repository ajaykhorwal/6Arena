using SixArena.Combat;
using SixArena.Core;
using UnityEngine;

namespace SixArena.UI
{
    /// <summary>
    /// Lightweight menu-only pose driver that holds the selected primary gun in BGMI / Free Fire stance
    /// and holsters the secondary gun on the character's back inside the 3D MainMenu showcase.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuPreviewPoseRig : MonoBehaviour
    {
        private static readonly int HashWeaponType = Animator.StringToHash("WeaponType");
        private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");

        private Animator animator;
        private Transform primaryMount;
        private Transform secondaryMount;
        private GameObject primaryVisual;
        private GameObject secondaryVisual;
        private WeaponVisualRig primaryRig;

        public void ApplyLoadoutPreview(WeaponStatsSO primaryStats, WeaponStatsSO secondaryStats)
        {
            if (animator == null)
                animator = GetComponent<Animator>();

            if (primaryMount == null)
                primaryMount = FindChildRecursive(transform, "WeaponMount");
            if (secondaryMount == null)
                secondaryMount = FindChildRecursive(transform, "BackSecondaryMount") ?? FindChildRecursive(transform, "BackPrimaryMount");

            if (primaryVisual != null)
                Destroy(primaryVisual);
            if (secondaryVisual != null)
                Destroy(secondaryVisual);
            primaryRig = null;

            if (primaryStats != null && primaryMount != null)
            {
                primaryRig = WeaponVisualBuilder.BuildWeaponVisual(primaryStats, primaryMount, isHolsteredOnBack: false);
                if (primaryRig != null)
                {
                    primaryVisual = primaryRig.gameObject;
                    SetLayerRecursive(primaryVisual, 0);
                }
            }

            if (secondaryStats != null && secondaryMount != null)
            {
                WeaponVisualRig secRig = WeaponVisualBuilder.BuildWeaponVisual(secondaryStats, secondaryMount, isHolsteredOnBack: true);
                if (secRig != null)
                {
                    secondaryVisual = secRig.gameObject;
                    SetLayerRecursive(secondaryVisual, 0);
                }
            }
        }

        private void LateUpdate()
        {
            if (animator == null || !animator.enabled || animator.avatar == null || !animator.isHuman)
                return;

            animator.SetBool(HashIsGrounded, true);
            animator.SetInteger(HashWeaponType, primaryRig != null ? 1 : 0);
            if (animator.layerCount > 1)
                animator.SetLayerWeight(1, primaryRig != null ? 1f : 0f);
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (animator == null || !animator.enabled || animator.avatar == null || !animator.isHuman || primaryRig == null)
                return;

            animator.SetLookAtWeight(0.35f, 0.1f, 0.65f, 0f, 0.5f);
            animator.SetLookAtPosition(transform.position + transform.up * 1.48f + transform.forward * 2.5f);

            if (primaryRig.LeftHandGripTarget != null)
            {
                animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 1f);
                animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
                animator.SetIKPosition(AvatarIKGoal.LeftHand, primaryRig.LeftHandGripTarget.position);

                Vector3 leftElbow = transform.position + transform.up * 1.04f - transform.right * 0.44f - transform.forward * 0.12f;
                animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0.75f);
                animator.SetIKHintPosition(AvatarIKHint.LeftElbow, leftElbow);
            }

            if (primaryRig.RightHandGripTarget != null)
            {
                animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 1f);
                animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);
                animator.SetIKPosition(AvatarIKGoal.RightHand, primaryRig.RightHandGripTarget.position);

                Vector3 rightElbow = transform.position + transform.up * 1.02f + transform.right * 0.48f - transform.forward * 0.16f;
                animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0.75f);
                animator.SetIKHintPosition(AvatarIKHint.RightElbow, rightElbow);
            }
        }

        private static Transform FindChildRecursive(Transform root, string exactName)
        {
            if (root.name == exactName)
                return root;
            foreach (Transform child in root)
            {
                Transform hit = FindChildRecursive(child, exactName);
                if (hit != null)
                    return hit;
            }
            return null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }
    }
}
