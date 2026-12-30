using System;
using System.Reflection;
using FixedSimulations.Diagnostics;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Compat;

// Reflection bridge into RBMCombat.dll. "Combat active" = RBM's armor prefix is really applied
// (Combat module enabled in RBM settings), not merely that the DLL is loaded. Strike magnitudes
// come from the same Equipment-only helpers RBM uses for its inventory tooltips (MagnitudeChanges).
internal static class RbmBridge
{
    private static bool _initialized, _active;
    private static MethodInfo? _zoneArmor, _computeDamage, _skillDamage, _effectiveSkill, _skillModifier, _bodyPartMult;
    private static MethodInfo? _swingMagnitude, _thrustMagnitude, _missileMagnitude, _launcherSpeed;
    private static MethodInfo? _horseBodyArmor, _swingFactor, _thrustFactor, _throwSpeed, _slingSpeed;
    private static float _throwCorrection;
    private static string[] _plateOverMail = [];
    private static readonly object?[] _damageArgs = new object?[10];
    private static readonly object?[] _skillArgs = new object?[9];
    private static readonly object?[] _six = new object?[6];
    private static readonly object?[] _five = new object?[5];
    private static readonly object?[] _four = new object?[4];
    private static readonly object?[] _three = new object?[3];
    private static readonly object?[] _two = new object?[2];
    private static readonly object?[] _one = new object?[1];

    // Which build of RBM Combat is installed (CombatSetup).
    internal static string Build { get; private set; } = "";

    internal static bool IsCombatActive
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
            // RBM is optional and not referenced at build time.
#pragma warning disable BHA0003
            Type? armor = AccessTools.TypeByName("RBMCombat.ArmorRework");
            Type? utils = AccessTools.TypeByName("RBMCombat.Utilities");
            Type? damage = AccessTools.TypeByName("RBMCombat.DamageRework");
            Type? magnitude = AccessTools.TypeByName("RBMCombat.MagnitudeChanges");
#pragma warning restore BHA0003
            if (armor is null || utils is null || damage is null || magnitude is null || !ArmorPrefixApplied()) return;
            Build = damage.Module.ModuleVersionId.ToString();
            Type byRefFloat = typeof(float).MakeByRefType();

            _zoneArmor = AccessTools.Method(armor, "GetBaseArmorEffectivenessForBodyPartRBMHuman", [typeof(Equipment), typeof(BoneBodyPartType)]);
            _computeDamage = AccessTools.Method(utils, "RBMComputeDamage",
                [typeof(string), typeof(DamageTypes), typeof(float), typeof(float), typeof(float), byRefFloat, byRefFloat, typeof(float), typeof(ArmorComponent.ArmorMaterialTypes), typeof(bool)]);
            _skillDamage = AccessTools.Method(utils, "GetSkillBasedDamage",
                [typeof(float), typeof(bool), typeof(string), typeof(DamageTypes), typeof(float), typeof(float), typeof(StrikeType), typeof(float), typeof(bool)]);
            _effectiveSkill = AccessTools.Method(utils, "GetEffectiveSkillWithDR", [typeof(int)]);
            _skillModifier = AccessTools.Method(utils, "CalculateSkillModifier", [typeof(int)]);
            _bodyPartMult = AccessTools.Method(damage, "GetBodyPartDamageMultiplier", [typeof(BoneBodyPartType), typeof(DamageTypes)]);
            _swingMagnitude = AccessTools.Method(magnitude, "CalculateSweetSpotSwingMagnitude", [typeof(EquipmentElement), typeof(int), typeof(int), byRefFloat]);
            _thrustMagnitude = AccessTools.Method(magnitude, "CalculateThrustMagnitude", [typeof(EquipmentElement), typeof(int), typeof(int)]);
            _missileMagnitude = AccessTools.Method(magnitude, "CalculateMissileMagnitude", [typeof(WeaponClass), typeof(float), typeof(float), typeof(float), typeof(float), typeof(DamageTypes)]);
            _launcherSpeed = AccessTools.Method(utils, "calculateMissileSpeed", [typeof(float), typeof(string), typeof(int)]);

            // Optional refinements; vanilla stats are used when absent.
            _horseBodyArmor = AccessTools.Method(armor, "getHorseBodyArmor", [typeof(Equipment)]);
            _swingFactor = AccessTools.Method(utils, "getSwingDamageFactor", [typeof(WeaponComponentData), typeof(ItemModifier)]);
            _thrustFactor = AccessTools.Method(utils, "getThrustDamageFactor", [typeof(WeaponComponentData), typeof(ItemModifier)]);
            _throwSpeed = AccessTools.Method(utils, "assignThrowableMissileSpeedForMenu", [typeof(float), typeof(int), typeof(float)]);
            _slingSpeed = AccessTools.Method(utils, "assignSlingMissileSpeed", [typeof(float), typeof(int), typeof(float), typeof(float), typeof(WeaponClass)]);
            _throwCorrection = Convert.ToSingle(AccessTools.Field(utils, "throwableCorrectionSpeed")?.GetValue(null)
                ?? AccessTools.Property(utils, "throwableCorrectionSpeed")?.GetValue(null) ?? 0f);
            _plateOverMail = AccessTools.Field(armor, "PlateOverMailBodyArmorIds")?.GetValue(null) as string[] ?? [];

            _active = _zoneArmor is not null && _computeDamage is not null && _skillDamage is not null && _effectiveSkill is not null
                   && _skillModifier is not null && _bodyPartMult is not null && _swingMagnitude is not null && _thrustMagnitude is not null
                   && _missileMagnitude is not null && _launcherSpeed is not null;
            if (!_active) FsLog.Warn("RBM Combat is on, but this RBM version has other method names or parameters: simulated hits use the vanilla damage model.");
        }
        catch (Exception e)
        {
            _active = false;
            FsLog.Error("RBM Combat could not be read, simulated hits use the vanilla damage model.", e);
        }
    }

    private static bool ArmorPrefixApplied()
    {
        MethodBase? target = AccessTools.Method(typeof(Agent), nameof(Agent.GetBaseArmorEffectivenessForBodyPart));
        HarmonyLib.Patches? patches = target is null ? null : Harmony.GetPatchInfo(target);
        if (patches is null) return false;
        for (int i = 0; i < patches.Prefixes.Count; i++)
            if (patches.Prefixes[i].PatchMethod.DeclaringType?.Namespace == "RBMCombat") return true;
        return false;
    }

    // ---- armor ----

    internal static float ZoneArmor(Equipment e, BoneBodyPartType part)
    {
        _two[0] = e; _two[1] = part;
        return Convert.ToSingle(_zoneArmor!.Invoke(null, _two));
    }

    // RBM face hits use the helmet's BodyArmor stat.
    internal static float FaceArmor(Equipment e) =>
        e[EquipmentIndex.NumAllWeaponSlots].IsEmpty ? 0f : e[EquipmentIndex.NumAllWeaponSlots].GetModifiedBodyArmor();

    internal static float HorseBodyArmor(Equipment e)
    {
        if (_horseBodyArmor is null) return 0f;
        _one[0] = e;
        return Convert.ToSingle(_horseBodyArmor.Invoke(null, _one));
    }

    internal static ArmorComponent.ArmorMaterialTypes HorseMaterial(Equipment e) =>
        e[EquipmentIndex.HorseHarness].Item?.ArmorComponent?.MaterialType ?? ArmorComponent.ArmorMaterialTypes.None;

    // Mirrors ArmorRework.GetArmorMaterialForBodyPartRBM, which only exists for Agent.
    internal static ArmorComponent.ArmorMaterialTypes ZoneMaterial(Equipment e, BoneBodyPartType part) => part switch
    {
        BoneBodyPartType.Head => Material(e[EquipmentIndex.NumAllWeaponSlots], ItemObject.ItemTypeEnum.HeadArmor),
        BoneBodyPartType.Neck or BoneBodyPartType.Chest or BoneBodyPartType.Abdomen => Material(e[EquipmentIndex.Body], ItemObject.ItemTypeEnum.BodyArmor),
        BoneBodyPartType.ShoulderLeft or BoneBodyPartType.ShoulderRight => ShoulderMaterial(e),
        BoneBodyPartType.ArmLeft or BoneBodyPartType.ArmRight => Material(e[EquipmentIndex.Gloves], ItemObject.ItemTypeEnum.HandArmor),
        BoneBodyPartType.Legs => Material(e[EquipmentIndex.Leg], ItemObject.ItemTypeEnum.LegArmor),
        _ => ArmorComponent.ArmorMaterialTypes.None,
    };

    private static ArmorComponent.ArmorMaterialTypes Material(EquipmentElement el, ItemObject.ItemTypeEnum type) =>
        el.Item?.ItemType == type ? el.Item.ArmorComponent?.MaterialType ?? ArmorComponent.ArmorMaterialTypes.None : ArmorComponent.ArmorMaterialTypes.None;

    private static ArmorComponent.ArmorMaterialTypes ShoulderMaterial(Equipment e)
    {
        EquipmentElement cape = e[EquipmentIndex.Cape], body = e[EquipmentIndex.Body];
        ArmorComponent.ArmorMaterialTypes mat = ArmorComponent.ArmorMaterialTypes.None;
        if (cape.Item?.ItemType == ItemObject.ItemTypeEnum.Cape && cape.Item.ArmorComponent is not null && cape.GetModifiedBodyArmor() + cape.GetModifiedArmArmor() > 0)
            mat = cape.Item.ArmorComponent.MaterialType;
        if (body.Item?.ItemType == ItemObject.ItemTypeEnum.BodyArmor && body.Item.ArmorComponent is not null)
        {
            ArmorComponent.ArmorMaterialTypes bodyMat = body.Item.ArmorComponent.MaterialType;
            if (bodyMat == ArmorComponent.ArmorMaterialTypes.Plate && Array.IndexOf(_plateOverMail, body.Item.StringId) >= 0)
                bodyMat = ArmorComponent.ArmorMaterialTypes.Chainmail;
            if (bodyMat > mat) mat = bodyMat;
        }
        return mat;
    }

    // ---- damage ----

    internal static float ComputeDamage(string weaponType, DamageTypes type, float magnitude, float armor, float weaponFactor, ArmorComponent.ArmorMaterialTypes mat)
    {
        _damageArgs[0] = weaponType; _damageArgs[1] = type; _damageArgs[2] = magnitude; _damageArgs[3] = armor; _damageArgs[4] = 1f;
        _damageArgs[5] = 0f; _damageArgs[6] = 0f; _damageArgs[7] = weaponFactor; _damageArgs[8] = mat; _damageArgs[9] = true; // the defaults of RBM: absorbed ratio 1, can penetrate
        return Convert.ToSingle(_computeDamage!.Invoke(null, _damageArgs));
    }

    internal static float BodyPartMultiplier(BoneBodyPartType part, DamageTypes type)
    {
        _two[0] = part; _two[1] = type;
        return Convert.ToSingle(_bodyPartMult!.Invoke(null, _two));
    }

    // RBM's effective-skill curve applied to a raw strike magnitude (tooltip flow).
    internal static float SkillMagnitude(float rawMagnitude, string weaponType, DamageTypes type, int skill, StrikeType strike, float weaponWeight)
    {
        _one[0] = skill;
        float effective = Convert.ToSingle(_effectiveSkill!.Invoke(null, _one));
        float modifier = Convert.ToSingle(_skillModifier!.Invoke(null, _one));
        _skillArgs[0] = rawMagnitude; _skillArgs[1] = false; _skillArgs[2] = weaponType; _skillArgs[3] = type; _skillArgs[4] = effective;
        _skillArgs[5] = modifier; _skillArgs[6] = strike; _skillArgs[7] = weaponWeight; _skillArgs[8] = false;
        return Convert.ToSingle(_skillDamage!.Invoke(null, _skillArgs));
    }

    // ---- magnitudes (usage index 0 = PrimaryWeapon) ----

    internal static float SwingMagnitude(EquipmentElement weapon, int skill)
    {
        _four[0] = weapon; _four[1] = 0; _four[2] = skill; _four[3] = 0f;
        return Convert.ToSingle(_swingMagnitude!.Invoke(null, _four));
    }

    internal static float ThrustMagnitude(EquipmentElement weapon, int skill)
    {
        _three[0] = weapon; _three[1] = 0; _three[2] = skill;
        return Convert.ToSingle(_thrustMagnitude!.Invoke(null, _three));
    }

    internal static float MissileMagnitude(WeaponClass projectile, float mass, float speed, float totalDamage, DamageTypes type)
    {
        _six[0] = projectile; _six[1] = mass; _six[2] = speed; _six[3] = totalDamage; _six[4] = 1f; _six[5] = type;
        return Convert.ToSingle(_missileMagnitude!.Invoke(null, _six));
    }

    internal static float LauncherSpeed(float ammoWeight, string? itemUsage, int missileSpeedStat)
    {
        _three[0] = ammoWeight; _three[1] = itemUsage ?? string.Empty; _three[2] = missileSpeedStat;
        return Convert.ToSingle(_launcherSpeed!.Invoke(null, _three));
    }

    internal static float ThrowSpeed(float weight, int skill, int fallback)
    {
        if (_throwSpeed is null) return fallback;
        _three[0] = weight; _three[1] = (int)_throwCorrection; _three[2] = (float)skill;
        return Convert.ToSingle(_throwSpeed.Invoke(null, _three));
    }

    internal static float SlingSpeed(float ammoWeight, int missileSpeedStat, int skill)
    {
        if (_slingSpeed is null) return missileSpeedStat;
        _one[0] = skill;
        _five[0] = ammoWeight; _five[1] = missileSpeedStat; _five[2] = Convert.ToSingle(_effectiveSkill!.Invoke(null, _one)); _five[3] = 0f; _five[4] = WeaponClass.Undefined;
        return Convert.ToSingle(_slingSpeed.Invoke(null, _five));
    }

    // RBM's modifier-aware damage factors; vanilla stat when the helper is missing.
    internal static float DamageFactor(WeaponComponentData weapon, bool thrust)
    {
        MethodInfo? m = thrust ? _thrustFactor : _swingFactor;
        if (m is null) return thrust ? weapon.ThrustDamageFactor : weapon.SwingDamageFactor;
        _two[0] = weapon; _two[1] = null;
        return Convert.ToSingle(m.Invoke(null, _two));
    }
}
