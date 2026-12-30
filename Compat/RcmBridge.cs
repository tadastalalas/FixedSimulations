using System;
using System.Reflection;
using FixedSimulations.Core;
using FixedSimulations.Diagnostics;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Compat;

// Soft bridge into Realistic Combat Mod. Its compiled classifier, armor rules and damage formula are called by reflection, so
// simulations use the real-battle math; inert when RCM is not installed. Any failure switches the bridge off and the next damage
// model takes over. Checked against RCM 1.0.0.
internal static class RcmBridge
{
    internal enum Material { None, Cloth, Gambeson, LeatherLight, LeatherHeavy, Mail, MailPadded, Scale, Lamellar, PlateThin, PlateMedium, PlateThick }

    // Armor value and material that a hit on one body part meets.
    internal readonly struct ZoneArmor(float armor, Material mat, object boxedMat)
    {
        internal readonly float Armor = armor;
        internal readonly Material Mat = mat;
        internal readonly object BoxedMat = boxedMat;
    }

    // Neck and face fields of one worn item; every other body part comes from RCM's own functions.
    private readonly struct SlotProfile(object boxed)
    {
        internal readonly ZoneArmor Head = new((float)_fHeadArmor.GetValue(boxed)!, MaterialOf(_fMaterial.GetValue(boxed)!), _fMaterial.GetValue(boxed)!);
        internal readonly ZoneArmor Body = new((float)_fBodyArmor.GetValue(boxed)!, MaterialOf(_fMaterial.GetValue(boxed)!), _fMaterial.GetValue(boxed)!);
        internal readonly float NeckArmor = (bool)_fHasNeck.GetValue(boxed)! ? (float)_fNeckArmor.GetValue(boxed)! : 0f;
        internal readonly float FaceCoverage = (bool)_fHasFace.GetValue(boxed)! ? (float)_fFaceCoverage.GetValue(boxed)! : 0f;
    }

    private const string NoMaterial = "None";
    private const string LightLeather = "LeatherLight";
    private const string AnyLimbPart = "Unknown";
    private const string HalfBarding = "half";

    private static bool _initialized;
    private static bool _active;

    private static MethodInfo _classifyEquipment = null!;      // MaterialClassifier.ClassifyEquipment
    private static MethodInfo _armorAt = null!;                // DamageCalculationPatch.GetArmorValueAtHitLocation
    private static MethodInfo _materialAt = null!;             // DamageCalculationPatch.GetMaterialAtHitLocation
    private static MethodInfo _neckMaterial = null!;           // DamageCalculationPatch.NeckHitMaterial
    private static MethodInfo _computeMaterialDamage = null!;  // DamageCalculationPatch.ComputeMaterialDamage
    private static MethodInfo _getConcussiveFactor = null!;    // DamageCalculationPatch.GetConcussiveFactor
    private static MethodInfo _getMaterialHardness = null!;    // DamageCalculationPatch.GetMaterialHardness
    private static MethodInfo _getBodyPartMultiplier = null!;  // DamageCalculationPatch.GetBodyPartMultiplier
    private static FieldInfo _fMaterial = null!, _fHeadArmor = null!, _fNeckArmor = null!, _fBodyArmor = null!, _fFaceCoverage = null!, _fHasNeck = null!, _fHasFace = null!;
    private static Type _setType = null!;                      // MaterialClassifier.AgentArmorSet
    private static FieldInfo _setHead = null!, _setBody = null!, _setLegs = null!, _setHands = null!, _setCape = null!, _setValid = null!;
    private static object _boxedNone = null!;
    private static object _boxedLightLeather = null!;
    private static object _anyLimbPart = null!;

    // RCMConfig snapshot, read once (RCM loads its XML at submodule load and never reloads).
    internal static bool ArmorSystemOn, WeaponSystemOn, PenetrationOn, SkillScalingOn;
    internal static float MeleeThrustBoost, FaceThrustBoost, ThrustBoostPlateReduction, RangedFaceBoost;
    internal static float BluntArmorEffectiveness, BluntArmorEffectivenessBody, MaceVsHelmet, MaceTwoHandedVsHelmet;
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

    // RCM's code failed while a troop was built: the bridge stays off for this game run.
    internal static void SwitchOff(Exception ex)
    {
        _active = false;
        FsLog.Error("Realistic Combat Mod's damage rules failed, simulated hits use the next damage model.", ex);
    }

    // Which build of RCM is installed (CombatSetup).
    internal static string Build { get; private set; } = "";

    private static void Initialize()
    {
        _initialized = true;
        // RCM is optional and not referenced at build time.
#pragma warning disable BHA0003
        Type? classifier = AccessTools.TypeByName("RCM.MaterialClassifier");
#pragma warning restore BHA0003
        if (classifier is null) return;
        Build = classifier.Module.ModuleVersionId.ToString();
        try // interop boundary: another version of RCM may look different inside
        {
            Bind(classifier.Assembly, classifier);
            TryOut();
            _active = ArmorSystemOn || WeaponSystemOn;
            FsLog.Debug("RCM bridge " + (_active ? "active." : "found RCM but its systems are disabled."));
        }
        catch (Exception ex)
        {
            SwitchOff(ex);
        }
    }

    private static void Bind(Assembly rcm, Type classifier)
    {
        Type damage = rcm.GetType("RCM.DamageCalculationPatch", true)!;
        Type profile = rcm.GetType("RCM.ArmorProfile", true)!;
        Type material = rcm.GetType("RCM.RealArmorMaterial", true)!;
        _setType = rcm.GetType("RCM.MaterialClassifier+AgentArmorSet", true)!;
        Type limb = rcm.GetType("RCM.DamageCalculationPatch+LimbSegment", true)!;

        _classifyEquipment = Method(classifier, "ClassifyEquipment", typeof(EquipmentElement));
        _armorAt = Method(damage, "GetArmorValueAtHitLocation", _setType, typeof(BoneBodyPartType), limb);
        _materialAt = Method(damage, "GetMaterialAtHitLocation", _setType, typeof(BoneBodyPartType), limb);
        _neckMaterial = Method(damage, "NeckHitMaterial", _setType, typeof(bool), typeof(bool));
        _computeMaterialDamage = Method(damage, "ComputeMaterialDamage", typeof(float), typeof(float), typeof(DamageTypes), material,
            typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(bool), typeof(float));
        _getConcussiveFactor = Method(damage, "GetConcussiveFactor", typeof(WeaponComponentData), typeof(Agent), typeof(bool), typeof(int));
        _getMaterialHardness = Method(damage, "GetMaterialHardness", material);
        _getBodyPartMultiplier = Method(damage, "GetBodyPartMultiplier", typeof(BoneBodyPartType), typeof(DamageTypes));

        _fMaterial = Field(profile, "Material");
        _fHeadArmor = Field(profile, "HeadArmor");
        _fNeckArmor = Field(profile, "NeckArmor");
        _fBodyArmor = Field(profile, "BodyArmor");
        _fFaceCoverage = Field(profile, "FaceCoverage");
        _fHasNeck = Field(profile, "HasNeckProtection");
        _fHasFace = Field(profile, "HasFaceProtection");
        _setHead = Field(_setType, "Head");
        _setBody = Field(_setType, "Body");
        _setLegs = Field(_setType, "Legs");
        _setHands = Field(_setType, "Hands");
        _setCape = Field(_setType, "Cape");
        _setValid = Field(_setType, "IsValid");
        _boxedNone = Enum.Parse(material, NoMaterial);
        _boxedLightLeather = Enum.Parse(material, LightLeather);
        _anyLimbPart = Enum.Parse(limb, AnyLimbPart);
        ReadConfig(rcm.GetType("RCM.RCMConfig", true)!);
    }

    private static MethodInfo Method(Type type, string name, params Type[] parameters) =>
        AccessTools.Method(type, name, parameters) ?? throw new MissingMethodException(type.FullName, name);

    private static FieldInfo Field(Type type, string name) => AccessTools.Field(type, name) ?? throw new MissingFieldException(type.FullName, name);

    // Every call once with an unarmored troop, so a changed RCM is found now and not in the middle of a battle.
    private static void TryOut()
    {
        ArmorSet set = ReadArmor(new Equipment());
        ZoneArmor chest = set.At(BoneBodyPartType.Chest);
        ZoneArmor neck = set.Neck();
        ZoneArmor face = set.Face(out _);
        HorseArmor(EquipmentElement.Invalid, 0f);
        ComputeDamage(Balance.RcmReferenceMagnitude, chest.Armor + neck.Armor + face.Armor, DamageTypes.Cut, chest.BoxedMat, 1f, ConcussiveFactor(null, false, 0), 1f, 0f, 1f, false, 1f);
        MaterialHardness(neck.BoxedMat);
        BodyPartMultiplier(BoneBodyPartType.Chest, DamageTypes.Cut);
    }

    private static void ReadConfig(Type config)
    {
        MethodInfo Getter(string name) => AccessTools.PropertyGetter(config, name) ?? throw new MissingMemberException(config.FullName, name);
        float F(string name) => (float)Getter(name).Invoke(null, null)!;
        bool B(string name) => (bool)Getter(name).Invoke(null, null)!;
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
        MaceVsHelmet = F("MaceVsHelmet");
        MaceTwoHandedVsHelmet = F("MaceTwoHandedVsHelmet");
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

    // RCM's armor of one troop (its AgentArmorSet), as its CacheAgentArmor builds it from the equipment (without its rule for monster hides, which also cover the head).
    internal static ArmorSet ReadArmor(Equipment equipment)
    {
        object head = Classify(equipment[EquipmentIndex.NumAllWeaponSlots]), cape = Classify(equipment[EquipmentIndex.Cape]), body = Classify(equipment[EquipmentIndex.Body]);
        object set = Activator.CreateInstance(_setType)!;
        _setHead.SetValue(set, head);
        _setBody.SetValue(set, body);
        _setLegs.SetValue(set, Classify(equipment[EquipmentIndex.Leg]));
        _setHands.SetValue(set, Classify(equipment[EquipmentIndex.Gloves]));
        _setCape.SetValue(set, cape);
        _setValid.SetValue(set, true);
        return new ArmorSet(set, head, body, cape);
    }

    // Body of a horse, as in RCM's ComputeBlowDamage: the mission's horse armor, and next to nothing there with half barding.
    internal static ZoneArmor HorseArmor(EquipmentElement harness, float armor)
    {
        if (IsHalfBarding(harness.Item)) return new ZoneArmor(MathF.Min(armor, Balance.HalfBardingBodyArmor), Material.LeatherLight, _boxedLightLeather);
        ZoneArmor worn = new SlotProfile(Classify(harness)).Body;
        return new ZoneArmor(armor, worn.Mat, worn.BoxedMat);
    }

    // RCM looks for the word in the id and in the untranslated name.
    private static bool IsHalfBarding(ItemObject? harness) => harness is not null
        && (Contains(harness.StringId, HalfBarding) || Contains(harness.Name?.Value, HalfBarding));

    private static bool Contains(string? text, string word) => text is not null && text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;

    private static object Classify(EquipmentElement element) => _classifyEquipment.Invoke(null, [element])!;

    private static Material MaterialOf(object boxed) => Enum.TryParse(boxed.ToString(), out Material parsed) ? parsed : Material.None;

    internal readonly struct ArmorSet
    {
        private readonly object _set;
        private readonly SlotProfile _head, _body, _cape;

        internal ArmorSet(object set, object head, object body, object cape)
        {
            _set = set;
            _head = new SlotProfile(head);
            _body = new SlotProfile(body);
            _cape = new SlotProfile(cape);
        }

        // Head (without the face), chest, abdomen, shoulders, arms or legs. A simulated hit has no direction and no exact spot on the limb.
        internal ZoneArmor At(BoneBodyPartType part)
        {
            object material = _materialAt.Invoke(null, [_set, part, _anyLimbPart])!;
            return new ZoneArmor((float)_armorAt.Invoke(null, [_set, part, _anyLimbPart])!, MaterialOf(material), material);
        }

        // Neck hit from the front, as in RCM's ComputeBlowDamage.
        internal ZoneArmor Neck()
        {
            float armor = _head.NeckArmor + _body.NeckArmor + _cape.NeckArmor;
            if (armor <= 0f) armor = _body.Body.Armor * Balance.NeckArmorFromBody;
            object material = _neckMaterial.Invoke(null, [_set, false, true])!;
            return new ZoneArmor(armor, MaterialOf(material), material);
        }

        // Face hit, as in RCM's ComputeBlowDamage: the helmet covers it, else the cape (a mail collar). Coverage 0 = bare face.
        internal ZoneArmor Face(out float coverage)
        {
            coverage = MathF.Min(_head.FaceCoverage + _cape.FaceCoverage, Balance.MaxFaceCoverage);
            return coverage <= 0f ? new ZoneArmor(0f, Material.None, _boxedNone) : _head.FaceCoverage > 0f ? _head.Head : _cape.Body;
        }
    }

    internal static float ComputeDamage(float magnitude, float armor, DamageTypes damageType, object boxedMat, float weaponFactor, float concussive,
        float penMult, float exposed, float bluntArmorEffectiveness, bool allowMissileBluntFloor, float bluntThroughEffectiveness)
        => (float)_computeMaterialDamage.Invoke(null,
            [magnitude, armor, damageType, boxedMat, weaponFactor, concussive, penMult, exposed, bluntArmorEffectiveness, allowMissileBluntFloor, bluntThroughEffectiveness])!;

    internal static float ConcussiveFactor(WeaponComponentData? weapon, bool isMissile, int strikeType)
        => (float)_getConcussiveFactor.Invoke(null, [weapon, null, isMissile, strikeType])!;

    internal static float MaterialHardness(object boxedMat)
        => (float)_getMaterialHardness.Invoke(null, [boxedMat])!;

    internal static float BodyPartMultiplier(BoneBodyPartType part, DamageTypes damageType)
        => (float)_getBodyPartMultiplier.Invoke(null, [part, damageType])!;
}
