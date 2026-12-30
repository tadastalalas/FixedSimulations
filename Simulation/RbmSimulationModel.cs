using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Data;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Simulation;

// RBM Combat counterpart of RcmSimulationModel: same zones and caches, one damage table per troop pair; armor values
// and materials come from RBM's ArmorRework, damage from RBMComputeDamage, both via RbmBridge.
internal static class RbmSimulationModel
{
    private sealed class Offense
    {
        internal string Type = "otherDamage";
        internal DamageTypes DamageType;
        internal float Magnitude;
        internal bool IsMissile;
        internal float WeaponFactor = 1f;
        internal float NakedNorm = 1f;
    }

    private struct Zone
    {
        internal BoneBodyPartType Part;
        internal float Weight;
        internal float Armor;
        internal ArmorComponent.ArmorMaterialTypes Mat;
    }

    private sealed class Defense
    {
        internal Zone[] Zones = [];
        internal bool Mounted;
        internal Zone HorseZone;
    }

    private static readonly (BoneBodyPartType Part, float Weight, bool Face)[] ZoneLayout =
    [
        (BoneBodyPartType.Head, Balance.HeadHitShare, false), (BoneBodyPartType.Head, Balance.FaceHitShare, true), (BoneBodyPartType.Neck, Balance.NeckHitShare, false),
        (BoneBodyPartType.Chest, Balance.ChestHitShare, false), (BoneBodyPartType.Abdomen, Balance.AbdomenHitShare, false), (BoneBodyPartType.ShoulderLeft, Balance.ShoulderHitShare, false),
        (BoneBodyPartType.ArmLeft, Balance.ArmHitShare, false), (BoneBodyPartType.Legs, Balance.LegHitShare, false),
    ];

    private static readonly Dictionary<CharacterObject, Offense> OffenseCache = new();
    private static readonly Dictionary<CharacterObject, Defense> DefenseCache = new();
    private static readonly Dictionary<(CharacterObject Striker, CharacterObject Struck), ZoneTable> PairCache = new();

    internal static void Clear()
    {
        OffenseCache.Clear();
        DefenseCache.Clear();
        PairCache.Clear();
    }

    internal static ZoneTable GetZoneTable(CharacterObject striker, CharacterObject struck)
    {
        (CharacterObject, CharacterObject) key = (striker, struck);
        if (PairCache.TryGetValue(key, out ZoneTable? cached)) return cached;
        ZoneTable table = BuildTable(GetOffense(striker), GetDefense(struck));
        PairCache[key] = table;
        return table;
    }

    // Hits of tournament fighters in the gear of one match; nothing is cached.
    internal static bool BuildTables(List<TournamentFighter> fighters, ZoneTable?[,] melee, ZoneTable?[,] missile)
    {
        Defense[] defenses = new Defense[fighters.Count];
        for (int i = 0; i < defenses.Length; i++) defenses[i] = BuildDefense(fighters[i].Gear, fighters[i].IsMounted);
        for (int i = 0; i < defenses.Length; i++)
        {
            TournamentFighter fighter = fighters[i];
            Offense strike = BuildMelee(fighter.Character, fighter.Gear);
            Offense? shot = fighter.Missiles > 0 ? BuildRanged(fighter.Character, fighter.Gear) : null;
            for (int j = 0; j < defenses.Length; j++)
            {
                if (fighters[j].Team == fighter.Team) continue;
                melee[i, j] = BuildTable(strike, defenses[j]);
                missile[i, j] = shot is null ? null : BuildTable(shot, defenses[j]);
            }
        }
        return true;
    }

    // RBM's own damage per zone (its magnitudes, armor rework and body-part multipliers), in HP.
    private static ZoneTable BuildTable(Offense off, Defense def)
    {
        Zone[] zones = def.Zones;
        float[] damage = new float[zones.Length], weights = new float[zones.Length];
        for (int i = 0; i < zones.Length; i++)
        {
            damage[i] = ZoneDamage(off, in zones[i]);
            weights[i] = zones[i].Weight;
        }
        float horseShare = def.Mounted ? ModSettings.HorseHitShare * Balance.PercentToShare : 0f;
        return ZoneTable.Build(DamageModel.Rbm, off.IsMissile, damage, weights, horseShare > 0f ? ZoneDamage(off, in def.HorseZone) : 0f, horseShare);
    }

    private static float ZoneDamage(Offense off, in Zone z) =>
        RbmBridge.ComputeDamage(off.Type, off.DamageType, off.Magnitude, z.Armor, off.WeaponFactor, z.Mat)
        * RbmBridge.BodyPartMultiplier(z.Part, off.DamageType);

    // Zero armor gives the same raw number for every zone; only the body-part weights differ.
    private static float ComputeNakedNorm(Offense off)
    {
        float raw = RbmBridge.ComputeDamage(off.Type, off.DamageType, off.Magnitude, 0f, off.WeaponFactor, ArmorComponent.ArmorMaterialTypes.None);
        float weights = 0f;
        for (int i = 0; i < ZoneLayout.Length; i++) weights += ZoneLayout[i].Weight * RbmBridge.BodyPartMultiplier(ZoneLayout[i].Part, off.DamageType);
        return MathF.Max(raw * weights, Balance.MinNakedHit);
    }

    private static Offense GetOffense(CharacterObject troop)
    {
        if (OffenseCache.TryGetValue(troop, out Offense? cached)) return cached;
        Equipment equipment = troop.Equipment;
        Offense built = (troop.IsRanged ? BuildRanged(troop, equipment) : null) ?? BuildMelee(troop, equipment);
        OffenseCache[troop] = built;
        return built;
    }

    private static Offense BuildMelee(CharacterObject troop, Equipment equipment)
    {
        EquipmentElement element = default;
        WeaponComponentData? weapon = null;
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
        {
            EquipmentElement candidate = equipment[slot];
            WeaponComponentData? data = candidate.Item?.WeaponComponent?.PrimaryWeapon;
            if (data is null || data.IsShield || data.IsAmmo || !data.IsMeleeWeapon) continue;
            weapon = data;
            element = candidate;
            break;
        }
        if (weapon is null)
            return Strike("unarmedAttack", DamageTypes.Blunt,
                RbmBridge.SkillMagnitude(Balance.UnarmedBaseMagnitude, "unarmedAttack", DamageTypes.Blunt, troop.GetSkillValue(DefaultSkills.Athletics), StrikeType.Swing, Balance.UnarmedWeight), 1f);

        int skill = weapon.RelevantSkill is null ? 0 : troop.GetSkillValue(weapon.RelevantSkill);
        string type = weapon.WeaponClass.ToString();
        float weight = element.Item!.Weight;
        Offense? swing = weapon.SwingDamage > 0 && weapon.SwingDamageType != DamageTypes.Invalid
            ? Strike(type, weapon.SwingDamageType,
                RbmBridge.SkillMagnitude(RbmBridge.SwingMagnitude(element, skill), type, weapon.SwingDamageType, skill, StrikeType.Swing, weight),
                MathF.Sqrt(MathF.Max(RbmBridge.DamageFactor(weapon, false), Balance.MinDamageFactor)))
            : null;
        Offense? thrust = weapon.ThrustDamage > 0 && weapon.ThrustDamageType != DamageTypes.Invalid
            ? Strike(type, weapon.ThrustDamageType,
                RbmBridge.SkillMagnitude(RbmBridge.ThrustMagnitude(element, skill), type, weapon.ThrustDamageType, skill, StrikeType.Thrust, weight),
                MathF.Sqrt(MathF.Max(RbmBridge.DamageFactor(weapon, true), Balance.MinDamageFactor)))
            : null;
        // AI mixes both; keep the strike that hurts an unarmored target more (NakedNorm is body-part weighted).
        return swing is null ? thrust ?? Strike(type, DamageTypes.Blunt, 0f, 1f)
             : thrust is null || swing.NakedNorm >= thrust.NakedNorm ? swing : thrust;
    }

    private static Offense? BuildRanged(CharacterObject troop, Equipment equipment)
    {
        WeaponComponentData? launcher = null;
        ItemObject? launcherItem = null;
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
        {
            ItemObject? candidate = equipment[slot].Item;
            WeaponComponentData? data = candidate?.WeaponComponent?.PrimaryWeapon;
            if (data is null || data.IsShield || data.IsAmmo || !data.IsRangedWeapon) continue;
            launcher = data;
            launcherItem = candidate;
            break;
        }
        if (launcher is null || launcherItem is null) return null;

        int skill = launcher.RelevantSkill is null ? 0 : troop.GetSkillValue(launcher.RelevantSkill);
        WeaponComponentData projectile = launcher;
        ItemObject projectileItem = launcherItem;
        bool thrown = launcher.AmmoClass == WeaponClass.Undefined || launcher.AmmoClass == launcher.WeaponClass;
        if (!thrown)
        {
            projectileItem = null!;
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
            {
                ItemObject? candidate = equipment[slot].Item;
                WeaponComponentData? data = candidate?.WeaponComponent?.PrimaryWeapon;
                if (data is null || data.WeaponClass != launcher.AmmoClass) continue;
                projectile = data;
                projectileItem = candidate!;
                break;
            }
            if (projectileItem is null) return null;
        }

        float mass = projectileItem.Weight;
        float speed, totalDamage;
        DamageTypes type;
        if (thrown)
        {
            speed = RbmBridge.ThrowSpeed(mass, skill, launcher.MissileSpeed);
            totalDamage = projectile.ThrustDamage;
            type = projectile.WeaponClass == WeaponClass.ThrowingAxe ? projectile.SwingDamageType : projectile.ThrustDamageType;
        }
        else
        {
            // In-mission RBM rebases launcher+ammo damage to ammo+100 before CalculateMissileMagnitude's (x-100)*0.01.
            speed = launcher.WeaponClass == WeaponClass.Sling
                ? RbmBridge.SlingSpeed(mass, launcher.MissileSpeed, skill)
                : RbmBridge.LauncherSpeed(mass, launcher.ItemUsage, launcher.MissileSpeed);
            totalDamage = projectile.ThrustDamage + Balance.RbmLauncherDamage;
            type = projectile.ThrustDamageType;
        }
        if (type == DamageTypes.Invalid) type = DamageTypes.Pierce;

        float weaponFactor = MathF.Sqrt(MathF.Max(RbmBridge.DamageFactor(projectile, projectile.WeaponClass != WeaponClass.ThrowingAxe), Balance.MinDamageFactor));
        if (projectile.WeaponClass == WeaponClass.Javelin && (projectile.WeaponFlags & WeaponFlags.BonusAgainstShield) != 0) weaponFactor *= Balance.PilumFactor;
        Offense offense = Strike(projectile.WeaponClass.ToString(), type, RbmBridge.MissileMagnitude(projectile.WeaponClass, mass, speed, totalDamage, type), weaponFactor);
        offense.IsMissile = true;
        return offense;
    }

    private static Offense Strike(string type, DamageTypes damageType, float magnitude, float weaponFactor)
    {
        Offense offense = new() { Type = type, DamageType = damageType, Magnitude = MathF.Max(magnitude, 0f), WeaponFactor = weaponFactor };
        offense.NakedNorm = ComputeNakedNorm(offense);
        return offense;
    }

    private static Defense GetDefense(CharacterObject troop)
    {
        if (DefenseCache.TryGetValue(troop, out Defense? cached)) return cached;
        Defense built = BuildDefense(troop.Equipment, troop.IsMounted);
        DefenseCache[troop] = built;
        return built;
    }

    private static Defense BuildDefense(Equipment e, bool mounted)
    {
        Zone[] zones = new Zone[ZoneLayout.Length];
        for (int i = 0; i < zones.Length; i++)
        {
            (BoneBodyPartType part, float weight, bool face) = ZoneLayout[i];
            zones[i] = new Zone
            {
                Part = part,
                Weight = weight,
                Armor = face ? RbmBridge.FaceArmor(e) : RbmBridge.ZoneArmor(e, part),
                Mat = RbmBridge.ZoneMaterial(e, part),
            };
        }
        Defense defense = new() { Zones = zones, Mounted = mounted };
        if (defense.Mounted)
            defense.HorseZone = new Zone { Part = BoneBodyPartType.Chest, Weight = 1f, Armor = RbmBridge.HorseBodyArmor(e), Mat = RbmBridge.HorseMaterial(e) };
        return defense;
    }
}
