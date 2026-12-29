using System;
using System.Reflection;
using FixedSimulations.Diagnostics;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Compat;

// Soft bridge into Realistic Combat Mod. Nothing is copied from RCM: we invoke its compiled
// classifier and damage pipeline via reflection so simulations mirror real-battle math exactly,
// and stay fully inert when RCM is not installed.
internal static class RcmBridge
{
    internal enum Material { None, Cloth, Gambeson, LeatherLight, LeatherHeavy, Mail, MailPadded, Scale, Lamellar, PlateThin, PlateMedium, PlateThick }

    internal readonly struct SlotProfile(Material mat, object boxedMat, float head, float neck, float body, float arm, float leg, float faceCoverage, bool hasNeck, bool hasFace)
    {
        internal readonly Material Mat = mat;
        internal readonly object BoxedMat = boxedMat;
        internal readonly float HeadArmor = head;
        internal readonly float NeckArmor = neck;
        internal readonly float BodyArmor = body;
        internal readonly float ArmArmor = arm;
        internal readonly float LegArmor = leg;
        internal readonly float FaceCoverage = faceCoverage;
        internal readonly bool HasNeckProtection = hasNeck;
        internal readonly bool HasFaceProtection = hasFace;
    }

    private static bool _initialized;
    private static bool _active;

    private static MethodInfo? _classifyEquipment;      // RCM.MaterialClassifier.ClassifyEquipment(EquipmentElement)
    private static MethodInfo? _computeMaterialDamage;  // RCM.DamageCalculationPatch.ComputeMaterialDamage(...)
    private static MethodInfo? _getConcussiveFactor;    // RCM.DamageCalculationPatch.GetConcussiveFactor(...)
    private static MethodInfo? _getMaterialHardness;    // RCM.DamageCalculationPatch.GetMaterialHardness(mat)
    private static MethodInfo? _getBodyPartMultiplier;  // RCM.DamageCalculationPatch.GetBodyPartMultiplier(part, type)
    private static FieldInfo? _fMaterial, _fHeadArmor, _fNeckArmor, _fBodyArmor, _fArmArmor, _fLegArmor, _fFaceCoverage, _fHasNeck, _fHasFace;
    private static object _boxedNone = default!;

    // RCMConfig snapshot, read once (RCM loads its XML at submodule load and never reloads).
    internal static bool ArmorSystemOn, WeaponSystemOn, PenetrationOn, SkillScalingOn;
    internal static float MeleeThrustBoost, FaceThrustBoost, ThrustBoostPlateReduction, RangedFaceBoost;
    internal static float BluntArmorEffectiveness, BluntArmorEffectivenessBody;
    internal static float MinSkillMult, MaxSkillMult, SkillReference;
    internal static float PenetrationKEReference, MinPenetrationMult, MaxPenetrationMult, CuttingMissileMaxPenetrationMult;
    internal static float ArrowPenMult, BoltPenMult, JavelinPenMult;
    internal static float ConcussiveWeightCoefficient, ConcussiveOneHandedAxe;
    internal static float FaceExposureExponent;

    internal static object BoxedNone => _boxedNone;

    internal static bool IsActive
    {
        get
        {
            if (!_initialized) Initialize();
            return _active;
        }
    }

    private static void Initialize()
    {
        _initialized = true;
        try
        {
            // RCM is optional and not referenced at build time.
#pragma warning disable BHA0003
            Type? classifier = AccessTools.TypeByName("RCM.MaterialClassifier");
            Type? damagePatch = AccessTools.TypeByName("RCM.DamageCalculationPatch");
            Type? config = AccessTools.TypeByName("RCM.RCMConfig");
            Type? profile = AccessTools.TypeByName("RCM.ArmorProfile");
            Type? materialEnum = AccessTools.TypeByName("RCM.RealArmorMaterial");
#pragma warning restore BHA0003
            if (classifier is null || damagePatch is null || config is null || profile is null || materialEnum is null) return;

            _classifyEquipment = AccessTools.Method(classifier, "ClassifyEquipment");
            _computeMaterialDamage = AccessTools.Method(damagePatch, "ComputeMaterialDamage");
            _getConcussiveFactor = AccessTools.Method(damagePatch, "GetConcussiveFactor");
            _getMaterialHardness = AccessTools.Method(damagePatch, "GetMaterialHardness");
            _getBodyPartMultiplier = AccessTools.Method(damagePatch, "GetBodyPartMultiplier");
            _fMaterial = AccessTools.Field(profile, "Material");
            _fHeadArmor = AccessTools.Field(profile, "HeadArmor");
            _fNeckArmor = AccessTools.Field(profile, "NeckArmor");
            _fBodyArmor = AccessTools.Field(profile, "BodyArmor");
            _fArmArmor = AccessTools.Field(profile, "ArmArmor");
            _fLegArmor = AccessTools.Field(profile, "LegArmor");
            _fFaceCoverage = AccessTools.Field(profile, "FaceCoverage");
            _fHasNeck = AccessTools.Field(profile, "HasNeckProtection");
            _fHasFace = AccessTools.Field(profile, "HasFaceProtection");
            if (_classifyEquipment is null || _computeMaterialDamage is null || _getConcussiveFactor is null
                || _getMaterialHardness is null || _getBodyPartMultiplier is null || _fMaterial is null
                || _fHeadArmor is null || _fNeckArmor is null || _fBodyArmor is null || _fArmArmor is null
                || _fLegArmor is null || _fFaceCoverage is null || _fHasNeck is null || _fHasFace is null)
            {
                FsLog.Warn("Realistic Combat Mod is loaded, but this version has other names inside: simulated hits do not use its rules.");
                return;
            }

            _boxedNone = Enum.Parse(materialEnum, "None");
            ReadConfig(config);
            _active = ArmorSystemOn || WeaponSystemOn;
            FsLog.Debug("RCM bridge " + (_active ? "active." : "found RCM but its systems are disabled."));
        }
        catch (Exception ex)
        {
            _active = false;
            FsLog.Error("RCM bridge init failed, simulated hits do not use RCM's rules.", ex);
        }
    }

    private static void ReadConfig(Type config)
    {
        float F(string name) => (float)AccessTools.PropertyGetter(config, name).Invoke(null, null)!;
        bool B(string name) => (bool)AccessTools.PropertyGetter(config, name).Invoke(null, null)!;
        ArmorSystemOn = B("ArmorSystemEnabled");
        WeaponSystemOn = B("WeaponDamageSystemEnabled");
        PenetrationOn = B("PenetrationSystemEnabled");
        SkillScalingOn = B("SkillScalingEnabled");
        MeleeThrustBoost = F("MeleeThrustBoost");
        FaceThrustBoost = F("FaceThrustBoost");
        ThrustBoostPlateReduction = F("ThrustBoostPlateReduction");
        RangedFaceBoost = F("RangedFaceBoost");
        BluntArmorEffectiveness = F("BluntArmorEffectiveness");
        BluntArmorEffectivenessBody = F("BluntArmorEffectivenessBody");
        MinSkillMult = F("MinSkillMult");
        MaxSkillMult = F("MaxSkillMult");
        SkillReference = F("SkillReference");
        PenetrationKEReference = F("PenetrationKEReference");
        MinPenetrationMult = F("MinPenetrationMult");
        MaxPenetrationMult = F("MaxPenetrationMult");
        CuttingMissileMaxPenetrationMult = F("CuttingMissileMaxPenetrationMult");
        ArrowPenMult = F("ArrowPenetrationMultiplier");
        BoltPenMult = F("BoltPenetrationMultiplier");
        JavelinPenMult = F("JavelinPenetrationMultiplier");
        ConcussiveWeightCoefficient = F("ConcussiveWeightCoefficient");
        ConcussiveOneHandedAxe = F("ConcussiveOneHandedAxe");
        FaceExposureExponent = F("FaceExposureExponent");
    }

    // Below wrappers run only while building per-troop/per-pair caches, never per simulated hit.

    internal static SlotProfile Classify(EquipmentElement element)
    {
        object boxed = _classifyEquipment!.Invoke(null, [element])!;
        object boxedMat = _fMaterial!.GetValue(boxed) ?? _boxedNone;
        Material mat = Enum.TryParse(boxedMat.ToString(), out Material parsed) ? parsed : Material.None;
        return new SlotProfile(mat, boxedMat,
            (float)_fHeadArmor!.GetValue(boxed)!, (float)_fNeckArmor!.GetValue(boxed)!,
            (float)_fBodyArmor!.GetValue(boxed)!, (float)_fArmArmor!.GetValue(boxed)!,
            (float)_fLegArmor!.GetValue(boxed)!, (float)_fFaceCoverage!.GetValue(boxed)!,
            (bool)_fHasNeck!.GetValue(boxed)!, (bool)_fHasFace!.GetValue(boxed)!);
    }

    internal static float ComputeDamage(float magnitude, float armor, DamageTypes damageType, object boxedMat,
        float weaponFactor, float concussive, float penMult, float exposed, float bluntArmorEffectiveness, bool allowMissileBluntFloor)
        => (float)_computeMaterialDamage!.Invoke(null,
            [magnitude, armor, damageType, boxedMat, weaponFactor, concussive, penMult, exposed, bluntArmorEffectiveness, allowMissileBluntFloor])!;

    internal static float ConcussiveFactor(WeaponComponentData? weapon, bool isMissile, int strikeType)
        => (float)_getConcussiveFactor!.Invoke(null, [weapon, null, isMissile, strikeType])!;

    internal static float MaterialHardness(object boxedMat)
        => (float)_getMaterialHardness!.Invoke(null, [boxedMat])!;

    internal static float BodyPartMultiplier(BoneBodyPartType part, DamageTypes damageType)
        => (float)_getBodyPartMultiplier!.Invoke(null, [part, damageType])!;
}
