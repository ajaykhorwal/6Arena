using SixArena.Core;
using UnityEngine;

namespace SixArena.Combat
{
    /// <summary>
    /// Procedural multi-part weapon visual rig exposing sub-parts (magazine, bolt, muzzle, left-hand grip)
    /// for realistic reload, recoil, back-holster, and FPS/TPS animation.
    /// </summary>
    public sealed class WeaponVisualRig : MonoBehaviour
    {
        public Transform Root { get; private set; }
        public Transform MagazinePart { get; private set; }
        public Transform BoltPart { get; private set; }
        public Transform MuzzlePoint { get; private set; }
        public Transform RightHandGripTarget { get; private set; }
        public Transform LeftHandGripTarget { get; private set; }
        public WeaponId WeaponId { get; private set; }

        private Vector3 magRestPos;
        private Quaternion magRestRot;
        private Vector3 boltRestPos;
        private Quaternion boltRestRot;
        private float boltKick;

        public void Initialize(
            WeaponId weaponId,
            Transform root,
            Transform magazinePart,
            Transform boltPart,
            Transform muzzlePoint,
            Transform rightHandGripTarget,
            Transform leftHandGripTarget)
        {
            WeaponId = weaponId;
            Root = root;
            MagazinePart = magazinePart;
            BoltPart = boltPart;
            MuzzlePoint = muzzlePoint;
            RightHandGripTarget = rightHandGripTarget;
            LeftHandGripTarget = leftHandGripTarget;

            if (MagazinePart != null)
            {
                magRestPos = MagazinePart.localPosition;
                magRestRot = MagazinePart.localRotation;
            }
            if (BoltPart != null)
            {
                boltRestPos = BoltPart.localPosition;
                boltRestRot = BoltPart.localRotation;
            }
        }

        public void TriggerBoltKick()
        {
            boltKick = 1f;
        }

        public void UpdateProceduralParts(bool isReloading, float reloadProgress, float deltaTime)
        {
            if (boltKick > 0f)
                boltKick = Mathf.Max(0f, boltKick - deltaTime * 9f);

            if (MagazinePart != null)
            {
                if (isReloading)
                {
                    if (WeaponId == WeaponId.Shotgun)
                    {
                        // Break-action Katta Shotgun: hinge barrels open mid-reload
                        float openCurve = Mathf.Sin(Mathf.Clamp01(reloadProgress) * Mathf.PI);
                        MagazinePart.localRotation = magRestRot * Quaternion.Euler(34f * openCurve, 0f, 0f);
                        MagazinePart.localPosition = magRestPos + new Vector3(0f, -0.025f * openCurve, 0.02f * openCurve);
                    }
                    else
                    {
                        // Detach, lower toward pouch, and re-insert magazine
                        float detach = reloadProgress < 0.72f
                            ? Mathf.Sin(Mathf.Clamp01(reloadProgress / 0.72f) * Mathf.PI)
                            : 0f;
                        MagazinePart.localPosition = magRestPos + new Vector3(0f, -0.17f * detach, -0.02f * detach);
                        MagazinePart.localRotation = magRestRot * Quaternion.Euler(18f * detach, 0f, 0f);
                    }
                }
                else
                {
                    MagazinePart.localPosition = magRestPos;
                    MagazinePart.localRotation = magRestRot;
                }
            }

            if (BoltPart != null)
            {
                float chargePull = 0f;
                if (isReloading && reloadProgress > 0.72f)
                    chargePull = Mathf.Sin(((reloadProgress - 0.72f) / 0.28f) * Mathf.PI);

                float offset = Mathf.Max(boltKick * 0.055f, chargePull * 0.065f);
                BoltPart.localPosition = boltRestPos + new Vector3(0f, 0f, -offset);
                BoltPart.localRotation = boltRestRot;
            }
        }
    }

    /// <summary>
    /// Constructs detailed multi-part URP Lit weapon models (AK-47, AWM + 8x scope, UMP-45, Katta Shotgun,
    /// Combat Knife, Frag Grenade) for both TPS hands, back holsters, and FPS viewmodels.
    /// </summary>
    public static class WeaponVisualBuilder
    {
        private static Material metalDarkMat;
        private static Material steelMat;
        private static Material woodMat;
        private static Material polymerMat;
        private static Material oliveChassisMat;
        private static Material brassMat;
        private static Material scopeLensMat;
        private static Material holoDotMat;

        public static WeaponVisualRig BuildWeaponVisual(WeaponStatsSO stats, Transform parent, bool isHolsteredOnBack = false)
        {
            if (stats == null || parent == null)
                return null;

            EnsureSharedMaterials();

            var rootObj = new GameObject($"WeaponModel_{stats.weaponId}");
            rootObj.transform.SetParent(parent, false);
            Transform root = rootObj.transform;

            if (isHolsteredOnBack)
                root.localScale = Vector3.one * 0.92f;

            WeaponVisualRig rig = rootObj.AddComponent<WeaponVisualRig>();
            Transform mag = null;
            Transform bolt = null;
            Transform muzzle = null;
            Transform rightGrip = null;
            Transform leftGrip = null;

            switch (stats.weaponId)
            {
                case WeaponId.AssaultRifle:
                    BuildAk47(root, out mag, out bolt, out muzzle, out rightGrip, out leftGrip);
                    break;
                case WeaponId.SniperRifle:
                    BuildAwmSniper(root, out mag, out bolt, out muzzle, out rightGrip, out leftGrip);
                    break;
                case WeaponId.SMG:
                    BuildUmp45(root, out mag, out bolt, out muzzle, out rightGrip, out leftGrip);
                    break;
                case WeaponId.Shotgun:
                    BuildKattaShotgun(root, out mag, out bolt, out muzzle, out rightGrip, out leftGrip);
                    break;
                case WeaponId.CombatKnife:
                    BuildKnife(root, out muzzle, out rightGrip, out leftGrip);
                    break;
                case WeaponId.FragGrenade:
                    BuildGrenade(root, out muzzle, out rightGrip, out leftGrip);
                    break;
                default:
                    BuildPistol(root, out mag, out bolt, out muzzle, out rightGrip, out leftGrip);
                    break;
            }

            rig.Initialize(stats.weaponId, root, mag, bolt, muzzle, rightGrip, leftGrip);
            return rig;
        }

        private static void BuildAk47(Transform root, out Transform mag, out Transform bolt, out Transform muzzle, out Transform rightGrip, out Transform leftGrip)
        {
            // Gunmetal Receiver & Dust Cover + Open-Window Red-Dot Sight
            Part(PrimitiveType.Cube, root, "Receiver", new Vector3(0f, 0.025f, 0.07f), new Vector3(0.044f, 0.072f, 0.28f), metalDarkMat);
            Part(PrimitiveType.Cube, root, "DustCover", new Vector3(0f, 0.066f, 0.065f), new Vector3(0.038f, 0.024f, 0.25f), steelMat);
            Part(PrimitiveType.Cube, root, "RedDotMount", new Vector3(0f, 0.078f, 0.09f), new Vector3(0.030f, 0.008f, 0.056f), metalDarkMat);
            Part(PrimitiveType.Cube, root, "RedDotPostL", new Vector3(-0.014f, 0.096f, 0.09f), new Vector3(0.004f, 0.034f, 0.050f), metalDarkMat);
            Part(PrimitiveType.Cube, root, "RedDotPostR", new Vector3(0.014f, 0.096f, 0.09f), new Vector3(0.004f, 0.034f, 0.050f), metalDarkMat);
            Part(PrimitiveType.Cube, root, "RedDotHood", new Vector3(0f, 0.114f, 0.09f), new Vector3(0.032f, 0.004f, 0.050f), metalDarkMat);
            Part(PrimitiveType.Sphere, root, "RedDotGlow", new Vector3(0f, 0.096f, 0.09f), Vector3.one * 0.0032f, holoDotMat);

            // Wooden Buttstock + Grip + Handguard
            Part(PrimitiveType.Cube, root, "Stock", new Vector3(0f, 0.005f, -0.17f), new Vector3(0.040f, 0.090f, 0.24f), woodMat).transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
            Part(PrimitiveType.Cube, root, "Grip", new Vector3(0f, -0.052f, -0.025f), new Vector3(0.034f, 0.105f, 0.046f), woodMat).transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
            Part(PrimitiveType.Cube, root, "Handguard", new Vector3(0f, 0.026f, 0.30f), new Vector3(0.046f, 0.058f, 0.20f), woodMat);

            // Steel Barrel + Gas Tube + Front Sight
            Part(PrimitiveType.Cylinder, root, "Barrel", new Vector3(0f, 0.032f, 0.48f), new Vector3(0.020f, 0.22f, 0.020f), steelMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Cylinder, root, "GasTube", new Vector3(0f, 0.060f, 0.34f), new Vector3(0.018f, 0.13f, 0.018f), metalDarkMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Cube, root, "FrontSight", new Vector3(0f, 0.060f, 0.62f), new Vector3(0.014f, 0.046f, 0.022f), metalDarkMat);

            // Seamless Curved Banana Magazine Pivot
            GameObject magPivot = new GameObject("MagazinePart");
            magPivot.transform.SetParent(root, false);
            magPivot.transform.localPosition = new Vector3(0f, -0.015f, 0.135f);
            Part(PrimitiveType.Cube, magPivot.transform, "MagUpper", new Vector3(0f, -0.055f, 0.008f), new Vector3(0.032f, 0.10f, 0.060f), metalDarkMat).transform.localRotation = Quaternion.Euler(11f, 0f, 0f);
            Part(PrimitiveType.Cube, magPivot.transform, "MagLower", new Vector3(0f, -0.132f, 0.034f), new Vector3(0.030f, 0.095f, 0.058f), steelMat).transform.localRotation = Quaternion.Euler(26f, 0f, 0f);
            mag = magPivot.transform;

            GameObject boltObj = Part(PrimitiveType.Cube, root, "BoltPart", new Vector3(0.026f, 0.048f, 0.11f), new Vector3(0.024f, 0.016f, 0.045f), steelMat);
            bolt = boltObj.transform;

            muzzle = CreateAnchor(root, "MuzzlePoint", new Vector3(0f, 0.032f, 0.71f));
            rightGrip = CreateAnchor(root, "RightHandGrip", new Vector3(0.012f, -0.055f, -0.025f));
            leftGrip = CreateAnchor(root, "LeftHandGrip", new Vector3(-0.016f, 0.002f, 0.28f));
        }

        private static void BuildAwmSniper(Transform root, out Transform mag, out Transform bolt, out Transform muzzle, out Transform rightGrip, out Transform leftGrip)
        {
            Part(PrimitiveType.Cube, root, "Chassis", new Vector3(0f, 0.022f, 0.08f), new Vector3(0.048f, 0.072f, 0.44f), oliveChassisMat);
            Part(PrimitiveType.Cube, root, "Stock", new Vector3(0f, 0.008f, -0.22f), new Vector3(0.042f, 0.095f, 0.26f), oliveChassisMat);
            Part(PrimitiveType.Cube, root, "CheekPad", new Vector3(0f, 0.065f, -0.19f), new Vector3(0.040f, 0.032f, 0.12f), polymerMat);
            Part(PrimitiveType.Cube, root, "Grip", new Vector3(0f, -0.055f, -0.04f), new Vector3(0.036f, 0.10f, 0.048f), polymerMat).transform.localRotation = Quaternion.Euler(18f, 0f, 0f);

            Part(PrimitiveType.Cylinder, root, "Barrel", new Vector3(0f, 0.042f, 0.56f), new Vector3(0.024f, 0.34f, 0.024f), steelMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Cube, root, "MuzzleBrake", new Vector3(0f, 0.042f, 0.90f), new Vector3(0.034f, 0.032f, 0.065f), metalDarkMat);
            Part(PrimitiveType.Cylinder, root, "BipodLeft", new Vector3(-0.045f, -0.02f, 0.38f), new Vector3(0.012f, 0.12f, 0.012f), metalDarkMat).transform.localRotation = Quaternion.Euler(78f, 0f, 15f);
            Part(PrimitiveType.Cylinder, root, "BipodRight", new Vector3(0.045f, -0.02f, 0.38f), new Vector3(0.012f, 0.12f, 0.012f), metalDarkMat).transform.localRotation = Quaternion.Euler(78f, 0f, -15f);

            Part(PrimitiveType.Cube, root, "ScopeRingFront", new Vector3(0f, 0.078f, 0.16f), new Vector3(0.026f, 0.036f, 0.024f), metalDarkMat);
            Part(PrimitiveType.Cube, root, "ScopeRingRear", new Vector3(0f, 0.078f, 0.02f), new Vector3(0.026f, 0.036f, 0.024f), metalDarkMat);
            Part(PrimitiveType.Cylinder, root, "ScopeTube", new Vector3(0f, 0.105f, 0.09f), new Vector3(0.034f, 0.15f, 0.034f), metalDarkMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Cylinder, root, "ScopeBell", new Vector3(0f, 0.105f, 0.25f), new Vector3(0.052f, 0.055f, 0.052f), metalDarkMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Cylinder, root, "ScopeEyepiece", new Vector3(0f, 0.105f, -0.07f), new Vector3(0.044f, 0.04f, 0.044f), polymerMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Cylinder, root, "ScopeLens", new Vector3(0f, 0.105f, 0.305f), new Vector3(0.044f, 0.004f, 0.044f), scopeLensMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            GameObject magPivot = new GameObject("MagazinePart");
            magPivot.transform.SetParent(root, false);
            magPivot.transform.localPosition = new Vector3(0f, -0.035f, 0.10f);
            Part(PrimitiveType.Cube, magPivot.transform, "SniperMag", new Vector3(0f, -0.045f, 0f), new Vector3(0.034f, 0.095f, 0.088f), metalDarkMat);
            mag = magPivot.transform;

            GameObject boltObj = new GameObject("BoltPart");
            boltObj.transform.SetParent(root, false);
            boltObj.transform.localPosition = new Vector3(0.032f, 0.048f, 0.02f);
            Part(PrimitiveType.Cylinder, boltObj.transform, "BoltStem", new Vector3(0.018f, -0.01f, 0f), new Vector3(0.010f, 0.025f, 0.010f), steelMat).transform.localRotation = Quaternion.Euler(0f, 0f, 65f);
            Part(PrimitiveType.Sphere, boltObj.transform, "BoltKnob", new Vector3(0.042f, -0.02f, 0f), Vector3.one * 0.026f, metalDarkMat);
            bolt = boltObj.transform;

            muzzle = CreateAnchor(root, "MuzzlePoint", new Vector3(0f, 0.042f, 0.94f));
            rightGrip = CreateAnchor(root, "RightHandGrip", new Vector3(0.012f, -0.055f, -0.04f));
            leftGrip = CreateAnchor(root, "LeftHandGrip", new Vector3(-0.018f, -0.004f, 0.25f));
        }

        private static void BuildUmp45(Transform root, out Transform mag, out Transform bolt, out Transform muzzle, out Transform rightGrip, out Transform leftGrip)
        {
            Part(PrimitiveType.Cube, root, "UpperReceiver", new Vector3(0f, 0.032f, 0.08f), new Vector3(0.046f, 0.082f, 0.28f), polymerMat);
            Part(PrimitiveType.Cube, root, "BarrelShroud", new Vector3(0f, 0.035f, 0.26f), new Vector3(0.036f, 0.044f, 0.14f), metalDarkMat);
            Part(PrimitiveType.Cylinder, root, "BarrelTip", new Vector3(0f, 0.035f, 0.36f), new Vector3(0.020f, 0.06f, 0.020f), steelMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Cube, root, "Grip", new Vector3(0f, -0.055f, -0.02f), new Vector3(0.034f, 0.105f, 0.046f), polymerMat).transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
            Part(PrimitiveType.Cube, root, "Foregrip", new Vector3(0f, -0.045f, 0.22f), new Vector3(0.030f, 0.085f, 0.032f), polymerMat);

            Part(PrimitiveType.Cube, root, "StockTop", new Vector3(0f, 0.042f, -0.17f), new Vector3(0.024f, 0.020f, 0.21f), polymerMat);
            Part(PrimitiveType.Cube, root, "StockBottom", new Vector3(0f, -0.015f, -0.17f), new Vector3(0.024f, 0.018f, 0.21f), polymerMat).transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            Part(PrimitiveType.Cube, root, "StockButt", new Vector3(0f, 0.012f, -0.27f), new Vector3(0.030f, 0.095f, 0.032f), polymerMat);

            Part(PrimitiveType.Cube, root, "HoloBase", new Vector3(0f, 0.079f, 0.08f), new Vector3(0.034f, 0.010f, 0.068f), metalDarkMat);
            Part(PrimitiveType.Cube, root, "HoloWallL", new Vector3(-0.016f, 0.102f, 0.08f), new Vector3(0.004f, 0.038f, 0.052f), metalDarkMat);
            Part(PrimitiveType.Cube, root, "HoloWallR", new Vector3(0.016f, 0.102f, 0.08f), new Vector3(0.004f, 0.038f, 0.052f), metalDarkMat);
            Part(PrimitiveType.Cube, root, "HoloHood", new Vector3(0f, 0.122f, 0.08f), new Vector3(0.036f, 0.004f, 0.052f), metalDarkMat);
            Part(PrimitiveType.Sphere, root, "HoloDot", new Vector3(0f, 0.102f, 0.08f), Vector3.one * 0.0032f, holoDotMat);

            GameObject magPivot = new GameObject("MagazinePart");
            magPivot.transform.SetParent(root, false);
            magPivot.transform.localPosition = new Vector3(0f, -0.02f, 0.12f);
            Part(PrimitiveType.Cube, magPivot.transform, "UmpMag", new Vector3(0f, -0.095f, 0f), new Vector3(0.028f, 0.18f, 0.044f), polymerMat).transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
            mag = magPivot.transform;

            GameObject boltObj = Part(PrimitiveType.Cube, root, "BoltPart", new Vector3(-0.026f, 0.056f, 0.22f), new Vector3(0.024f, 0.014f, 0.036f), steelMat);
            bolt = boltObj.transform;

            muzzle = CreateAnchor(root, "MuzzlePoint", new Vector3(0f, 0.035f, 0.42f));
            rightGrip = CreateAnchor(root, "RightHandGrip", new Vector3(0.012f, -0.055f, -0.02f));
            leftGrip = CreateAnchor(root, "LeftHandGrip", new Vector3(-0.016f, -0.045f, 0.22f));
        }

        private static void BuildKattaShotgun(Transform root, out Transform mag, out Transform bolt, out Transform muzzle, out Transform rightGrip, out Transform leftGrip)
        {
            Part(PrimitiveType.Cube, root, "BreakActionBody", new Vector3(0f, 0.020f, 0.04f), new Vector3(0.052f, 0.062f, 0.13f), metalDarkMat);
            Part(PrimitiveType.Cube, root, "WoodGrip", new Vector3(0f, -0.038f, -0.075f), new Vector3(0.040f, 0.085f, 0.14f), woodMat).transform.localRotation = Quaternion.Euler(34f, 0f, 0f);

            GameObject barrelPivot = new GameObject("MagazinePart");
            barrelPivot.transform.SetParent(root, false);
            barrelPivot.transform.localPosition = new Vector3(0f, 0.015f, 0.10f);

            Part(PrimitiveType.Cylinder, barrelPivot.transform, "LeftBarrel", new Vector3(-0.014f, 0.016f, 0.17f), new Vector3(0.025f, 0.185f, 0.025f), steelMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Cylinder, barrelPivot.transform, "RightBarrel", new Vector3(0.014f, 0.016f, 0.17f), new Vector3(0.025f, 0.185f, 0.025f), steelMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Cube, barrelPivot.transform, "Forend", new Vector3(0f, -0.010f, 0.11f), new Vector3(0.048f, 0.038f, 0.18f), woodMat);
            Part(PrimitiveType.Cylinder, barrelPivot.transform, "ShellL", new Vector3(-0.014f, 0.016f, -0.01f), new Vector3(0.020f, 0.012f, 0.020f), brassMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Cylinder, barrelPivot.transform, "ShellR", new Vector3(0.014f, 0.016f, -0.01f), new Vector3(0.020f, 0.012f, 0.020f), brassMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(PrimitiveType.Sphere, barrelPivot.transform, "BrassBead", new Vector3(0f, 0.034f, 0.34f), Vector3.one * 0.010f, brassMat);
            mag = barrelPivot.transform;

            GameObject hammerObj = Part(PrimitiveType.Cube, root, "BoltPart", new Vector3(0f, 0.056f, 0.005f), new Vector3(0.018f, 0.024f, 0.038f), brassMat);
            bolt = hammerObj.transform;

            muzzle = CreateAnchor(root, "MuzzlePoint", new Vector3(0f, 0.031f, 0.45f));
            rightGrip = CreateAnchor(root, "RightHandGrip", new Vector3(0.012f, -0.042f, -0.07f));
            leftGrip = CreateAnchor(root, "LeftHandGrip", new Vector3(-0.016f, -0.010f, 0.18f));
        }

        private static void BuildKnife(Transform root, out Transform muzzle, out Transform rightGrip, out Transform leftGrip)
        {
            Part(PrimitiveType.Cube, root, "Handle", new Vector3(0f, -0.03f, 0f), new Vector3(0.028f, 0.11f, 0.038f), polymerMat);
            Part(PrimitiveType.Cube, root, "Guard", new Vector3(0f, 0.028f, 0f), new Vector3(0.036f, 0.014f, 0.058f), metalDarkMat);
            Part(PrimitiveType.Cube, root, "Blade", new Vector3(0f, 0.125f, 0.006f), new Vector3(0.010f, 0.18f, 0.042f), steelMat);
            muzzle = CreateAnchor(root, "MuzzlePoint", new Vector3(0f, 0.22f, 0f));
            rightGrip = CreateAnchor(root, "RightHandGrip", new Vector3(0.010f, -0.03f, 0f));
            leftGrip = null;
        }

        private static void BuildGrenade(Transform root, out Transform muzzle, out Transform rightGrip, out Transform leftGrip)
        {
            Part(PrimitiveType.Sphere, root, "Body", Vector3.zero, Vector3.one * 0.105f, oliveChassisMat);
            Part(PrimitiveType.Cube, root, "PinTop", new Vector3(0f, 0.06f, 0f), new Vector3(0.028f, 0.026f, 0.034f), metalDarkMat);
            muzzle = CreateAnchor(root, "MuzzlePoint", Vector3.forward * 0.08f);
            rightGrip = CreateAnchor(root, "RightHandGrip", Vector3.zero);
            leftGrip = null;
        }

        private static void BuildPistol(Transform root, out Transform mag, out Transform bolt, out Transform muzzle, out Transform rightGrip, out Transform leftGrip)
        {
            Part(PrimitiveType.Cube, root, "Frame", new Vector3(0f, 0.02f, 0.05f), new Vector3(0.034f, 0.036f, 0.19f), polymerMat);
            Part(PrimitiveType.Cube, root, "Grip", new Vector3(0f, -0.045f, -0.015f), new Vector3(0.032f, 0.10f, 0.046f), polymerMat).transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
            GameObject slideObj = Part(PrimitiveType.Cube, root, "BoltPart", new Vector3(0f, 0.048f, 0.05f), new Vector3(0.032f, 0.030f, 0.20f), metalDarkMat);
            GameObject magObj = Part(PrimitiveType.Cube, root, "MagazinePart", new Vector3(0f, -0.045f, -0.015f), new Vector3(0.024f, 0.09f, 0.036f), steelMat);
            mag = magObj.transform;
            bolt = slideObj.transform;
            muzzle = CreateAnchor(root, "MuzzlePoint", new Vector3(0f, 0.045f, 0.16f));
            rightGrip = CreateAnchor(root, "RightHandGrip", new Vector3(0.012f, -0.045f, -0.015f));
            leftGrip = CreateAnchor(root, "LeftHandGrip", new Vector3(-0.015f, -0.035f, 0.01f));
        }

        private static GameObject Part(PrimitiveType type, Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
                Object.Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return go;
        }

        private static Transform CreateAnchor(Transform parent, string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static void EnsureSharedMaterials()
        {
            if (metalDarkMat != null)
                return;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            metalDarkMat = MakeMat(urpLit, new Color(0.13f, 0.14f, 0.17f), 0.75f, 0.45f);
            steelMat = MakeMat(urpLit, new Color(0.32f, 0.34f, 0.38f), 0.88f, 0.62f);
            woodMat = MakeMat(urpLit, new Color(0.38f, 0.21f, 0.11f), 0.05f, 0.32f);
            polymerMat = MakeMat(urpLit, new Color(0.09f, 0.095f, 0.11f), 0.15f, 0.28f);
            oliveChassisMat = MakeMat(urpLit, new Color(0.22f, 0.27f, 0.19f), 0.2f, 0.35f);
            brassMat = MakeMat(urpLit, new Color(0.75f, 0.58f, 0.24f), 0.9f, 0.72f);

            scopeLensMat = MakeMat(urpLit, new Color(0.05f, 0.38f, 0.48f), 0.2f, 0.95f);
            if (scopeLensMat.HasProperty("_EmissionColor"))
            {
                scopeLensMat.EnableKeyword("_EMISSION");
                scopeLensMat.SetColor("_EmissionColor", new Color(0.05f, 0.32f, 0.42f));
            }

            holoDotMat = MakeMat(urpLit, new Color(0.95f, 0.15f, 0.12f), 0f, 0.8f);
            if (holoDotMat.HasProperty("_EmissionColor"))
            {
                holoDotMat.EnableKeyword("_EMISSION");
                holoDotMat.SetColor("_EmissionColor", new Color(1.2f, 0.12f, 0.08f));
            }
        }

        private static Material MakeMat(Shader shader, Color color, float metallic, float smoothness)
        {
            var mat = new Material(shader) { color = color };
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Metallic"))
                mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }
    }
}
