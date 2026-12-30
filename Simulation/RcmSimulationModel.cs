using System;
using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Data;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using MathF = TaleWorlds.Library.MathF;

namespace FixedSimulations.Simulation;

// Adaptation of RCM's per-hit pipeline for map-event simulations. No agents or hitboxes exist here, so each
// striker/struck troop pair gets one cached table of damage per body zone; per simulated hit it is a lookup and a zone draw.
internal static class RcmSimulationModel
{
    private static readonly Dictionary<CharacterObject, Offense> OffenseCache = new();
    private static readonly Dictionary<CharacterObject, Defense> DefenseCache = new();
    private static readonly Dictionary<(CharacterObject Striker, CharacterObject Struck), ZoneTable> PairCache = new();

    // Hit distribution: head-top 6%, face 4%, neck 5%, chest 20%, abdomen 15%, shoulders 15%, arms 15%, legs 20%.
    private static readonly (BoneBodyPartType Part, float Weight, float Exposed, bool IsHead)[] ZoneLayout =
    [
        (BoneBodyPartType.Head, Balance.HeadHitShare, 0f, true),
        (BoneBodyPartType.Head, Balance.FaceHitShare, 1f, true),   // face; Exposed refined per helmet at build time
        (BoneBodyPartType.Neck, Balance.NeckHitShare, 0f, false),
        (BoneBodyPartType.Chest, Balance.ChestHitShare, 0f, false),
        (BoneBodyPartType.Abdomen, Balance.AbdomenHitShare, 0f, false),
        (BoneBodyPartType.ShoulderLeft, Balance.ShoulderHitShare, 0f, false),
        (BoneBodyPartType.ArmLeft, Balance.ArmHitShare, 0f, false),
        (BoneBodyPartType.Legs, Balance.LegHitShare, 0f, false),
    ];

    private struct Zone
    {
        internal BoneBodyPartType Part;
        internal float Weight;
        internal float Armor;
        internal RcmBridge.Material Mat;
        internal object BoxedMat;
        internal float Exposed;
        internal bool OpenFace; // almost no face guard: missiles and thrusts find the gap
        internal bool IsHead;
    }

    private sealed class Defense
    {
        internal Zone[] Zones = [];
        internal bool Mounted;
        internal Zone HorseZone;
    }

    private sealed class Offense
    {
        internal WeaponClass Class;
        internal DamageTypes DamageType;
        internal float WeaponFactor;
        internal bool Thrust;
        internal bool ThrustBoosted;
        internal float? HelmetBlunt; // blunt melee weapons only: how well a rigid helmet stops them
        internal bool IsMissile;
        internal float MissileSpeed;
        internal float MissileMass;
        internal float MissileTypeMult;
        internal float Concussive;
        internal float SkillMult = 1f;
        internal float NakedNorm = 1f;
    }

    internal static void Clear()
    {
        OffenseCache.Clear();
        DefenseCache.Clear();
        PairCache.Clear();
    }

    // Null when RCM's code failed: the bridge is off then and the caller takes the next model.
    internal static ZoneTable? GetZoneTable(CharacterObject striker, CharacterObject struck)
    {
        (CharacterObject, CharacterObject) key = (striker, struck);
        if (PairCache.TryGetValue(key, out ZoneTable? cached)) return cached;
        try
        {
            Offense offense = GetOffense(striker);
            ZoneTable table = BuildTable(offense, GetDefense(struck), VanillaSimulationModel.NakedDamage(striker, offense.IsMissile));
            PairCache[key] = table;
            return table;
        }
        catch (Exception ex) // interop boundary: RCM's code
        {
            RcmBridge.SwitchOff(ex);
            return null;
        }
    }

    // Hits of tournament fighters in the gear of one match; nothing is cached. False when RCM's code failed, as in GetZoneTable.
    internal static bool BuildTables(List<TournamentFighter> fighters, ZoneTable?[,] melee, ZoneTable?[,] missile)
    {
        try
        {
            Defense[] defenses = new Defense[fighters.Count];
            for (int i = 0; i < defenses.Length; i++) defenses[i] = BuildDefense(fighters[i].Gear, fighters[i].IsMounted);
            for (int i = 0; i < defenses.Length; i++)
            {
                TournamentFighter fighter = fighters[i];
                Offense strike = BuildMelee(fighter.Character, fighter.Gear);
                Offense? shot = fighter.Missiles > 0 ? BuildRanged(fighter.Character, fighter.Gear) : null;
                float strikeNaked = VanillaSimulationModel.NakedDamage(fighter.Character, fighter.Gear, false);
                float shotNaked = shot is null ? 0f : VanillaSimulationModel.NakedDamage(fighter.Character, fighter.Gear, true);
                for (int j = 0; j < defenses.Length; j++)
                {
                    if (fighters[j].Team == fighter.Team) continue;
                    melee[i, j] = BuildTable(strike, defenses[j], strikeNaked);
                    missile[i, j] = shot is null ? null : BuildTable(shot, defenses[j], shotNaked);
                }
            }
            return true;
        }
        catch (Exception ex) // interop boundary: RCM's code
        {
            RcmBridge.SwitchOff(ex);
            return false;
        }
    }

    // RCM's pipeline runs at Balance.RcmReferenceMagnitude (it is linear in magnitude); its zone damages are rescaled so an unarmored
    // hit equals vanilla's mission damage for this weapon, times RCM's own skill scaling. Vanilla's skill bonus counts for missiles only:
    // RCM takes it out of melee hits.
    private static ZoneTable BuildTable(Offense off, Defense def, float vanillaNaked)
    {
        float reference = Balance.RcmReferenceMagnitude * off.NakedNorm;
        float scale = (vanillaNaked > 0f ? vanillaNaked / reference : 1f) * off.SkillMult;
        Zone[] zones = def.Zones;
        float[] damage = new float[zones.Length], weights = new float[zones.Length];
        for (int i = 0; i < zones.Length; i++)
        {
            damage[i] = ZoneDamage(off, in zones[i]) * scale;
            weights[i] = zones[i].Weight;
        }
        float horseShare = def.Mounted ? ModSettings.HorseHitShare * Balance.PercentToShare : 0f;
        return ZoneTable.Build(DamageModel.Rcm, off.IsMissile, damage, weights, horseShare > 0f ? ZoneDamage(off, in def.HorseZone) * scale : 0f, horseShare);
    }

    private static float ZoneDamage(Offense off, in Zone zone)
    {
        Zone z = zone;
        if (z.OpenFace && (off.IsMissile || off.Thrust))
        {
            z.Armor = 0f;
            z.Mat = RcmBridge.Material.None;
            z.BoxedMat = RcmBridge.BoxedNone;
            z.Exposed = 1f;
        }
        float weaponFactor = off.WeaponFactor;
        bool plate = z.Mat is RcmBridge.Material.PlateThin or RcmBridge.Material.PlateMedium or RcmBridge.Material.PlateThick;
        if (off.ThrustBoosted)
        {
            float boost = z.Exposed is > 0f and < 1f ? RcmBridge.FaceThrustBoost : RcmBridge.MeleeThrustBoost;
            if (plate) boost = 1f + (boost - 1f) * RcmBridge.ThrustBoostPlateReduction;
            weaponFactor *= boost;
        }
        if (off.IsMissile && z.Exposed > 0f) weaponFactor *= RcmBridge.RangedFaceBoost;

        float concussive = off.Concussive;
        float bluntEffectiveness, bluntThrough = 1f;
        if (z.IsHead)
        {
            bool rigid = plate || z.Mat is RcmBridge.Material.Scale or RcmBridge.Material.Lamellar;
            bluntEffectiveness = rigid ? RcmBridge.BluntArmorEffectiveness : RcmBridge.BluntArmorEffectiveness * Balance.SoftHelmetBluntArmor;
            if (!rigid) concussive *= Balance.SoftHelmetConcussion;
            if (off.HelmetBlunt is float helmet) bluntThrough = rigid ? helmet : helmet * Balance.SoftHelmetBluntArmor;
        }
        else
        {
            bluntEffectiveness = RcmBridge.BluntArmorEffectivenessBody;
            if (off.IsMissile && off.Class == WeaponClass.ThrowingAxe) concussive = RcmBridge.ConcussiveOneHandedAxe;
        }

        float penMult = 1f;
        if (off.IsMissile && RcmBridge.PenetrationOn && z.Armor > 0f && z.Mat != RcmBridge.Material.None)
        {
            float kineticEnergy = off.MissileMass * off.MissileSpeed * off.MissileSpeed;
            float resistance = z.Armor * RcmBridge.MaterialHardness(z.BoxedMat);
            float maxMult = off.Class == WeaponClass.ThrowingAxe ? RcmBridge.CuttingMissileMaxPenetrationMult : RcmBridge.MaxPenetrationMult;
            penMult = MBMath.ClampFloat(kineticEnergy * off.MissileTypeMult / MathF.Max(resistance * RcmBridge.PenetrationKEReference, Balance.MinPenetrationResistance),
                RcmBridge.MinPenetrationMult, maxMult);
        }

        float damage = RcmBridge.ComputeDamage(Balance.RcmReferenceMagnitude, z.Armor, off.DamageType, z.BoxedMat,
            weaponFactor, concussive, penMult, z.Exposed, bluntEffectiveness, z.IsHead, bluntThrough);
        return damage * RcmBridge.BodyPartMultiplier(z.Part, off.DamageType);
    }

    // With zero armor RCM's pipeline returns magnitude * weaponFactor, so the naked reference
    // reduces to plain arithmetic over the zone layout.
    private static float ComputeNakedNorm(Offense off)
    {
        float norm = 0f;
        for (int i = 0; i < ZoneLayout.Length; i++)
        {
            (BoneBodyPartType part, float weight, float exposed, bool _) = ZoneLayout[i];
            float weaponFactor = off.WeaponFactor;
            if (off.ThrustBoosted) weaponFactor *= exposed is > 0f and < 1f ? RcmBridge.FaceThrustBoost : RcmBridge.MeleeThrustBoost;
            if (off.IsMissile && exposed > 0f) weaponFactor *= RcmBridge.RangedFaceBoost;
            norm += weight * weaponFactor * RcmBridge.BodyPartMultiplier(part, off.DamageType);
        }
        return MathF.Max(norm, Balance.MinNakedHit);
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
        WeaponComponentData? weapon = null;
        ItemObject? item = null;
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
        {
            ItemObject? candidate = equipment[slot].Item;
            WeaponComponentData? data = candidate?.WeaponComponent?.PrimaryWeapon;
            if (data is null || data.IsShield || data.IsAmmo || !data.IsMeleeWeapon) continue;
            weapon = data;
            item = candidate;
            break;
        }
        Offense offense = new();
        if (weapon is null)
        {
            offense.DamageType = DamageTypes.Blunt;
            offense.WeaponFactor = 1f;
            offense.Concussive = RcmBridge.ConcussiveFactor(null, false, 0);
            Finish(offense, troop, null);
            return offense;
        }
        bool thrust = weapon.ThrustDamage > weapon.SwingDamage;
        DamageTypes type = thrust ? weapon.ThrustDamageType : weapon.SwingDamageType;
        if (type == DamageTypes.Invalid)
        {
            thrust = !thrust;
            type = thrust ? weapon.ThrustDamageType : weapon.SwingDamageType;
        }
        float rawFactor = thrust ? weapon.ThrustDamageFactor : weapon.SwingDamageFactor;
        offense.Class = weapon.WeaponClass;
        offense.DamageType = type == DamageTypes.Invalid ? DamageTypes.Blunt : type;
        offense.WeaponFactor = MathF.Sqrt(MathF.Max(rawFactor, Balance.MinDamageFactor));
        offense.Thrust = thrust;
        if (offense.DamageType == DamageTypes.Blunt)
            offense.HelmetBlunt = weapon.WeaponClass is WeaponClass.TwoHandedMace or WeaponClass.TwoHandedPolearm ? RcmBridge.MaceTwoHandedVsHelmet : RcmBridge.MaceVsHelmet;
        offense.ThrustBoosted = thrust && RcmBridge.MeleeThrustBoost != 1f
            && weapon.WeaponClass is WeaponClass.OneHandedPolearm or WeaponClass.TwoHandedPolearm or WeaponClass.LowGripPolearm;
        offense.Concussive = RcmBridge.ConcussiveFactor(weapon, false, thrust ? 1 : 0);
        if (RcmBridge.ConcussiveWeightCoefficient > 0f && item is not null && item.Weight > Balance.FreeWeaponWeight)
            offense.Concussive += (item.Weight - Balance.FreeWeaponWeight) * RcmBridge.ConcussiveWeightCoefficient;
        Finish(offense, troop, weapon);
        return offense;
    }

    private static Offense? BuildRanged(CharacterObject troop, Equipment equipment)
    {
        WeaponComponentData? launcher = null;
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
        {
            WeaponComponentData? data = equipment[slot].Item?.WeaponComponent?.PrimaryWeapon;
            if (data is null || data.IsShield || data.IsAmmo || !data.IsRangedWeapon) continue;
            launcher = data;
            break;
        }
        if (launcher is null) return null;
        WeaponComponentData projectile = launcher;
        // Bows/crossbows/slings consume external ammo; thrown weapons are their own projectile.
        if (launcher.AmmoClass != WeaponClass.Undefined && launcher.AmmoClass != launcher.WeaponClass)
        {
            WeaponComponentData? ammo = null;
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
            {
                WeaponComponentData? data = equipment[slot].Item?.WeaponComponent?.PrimaryWeapon;
                if (data is null || data.WeaponClass != launcher.AmmoClass) continue;
                ammo = data;
                break;
            }
            if (ammo is null) return null;
            projectile = ammo;
        }
        (float mass, float typeMult) = projectile.WeaponClass switch
        {
            WeaponClass.Arrow => (Balance.ArrowMass, RcmBridge.ArrowPenMult),
            WeaponClass.Bolt => (Balance.BoltMass, RcmBridge.BoltPenMult),
            WeaponClass.SlingStone => (Balance.SlingStoneMass, 1f),
            WeaponClass.Stone => (Balance.StoneMass, 1f),
            WeaponClass.ThrowingAxe => (Balance.ThrowingAxeMass, Balance.ThrowingAxePenetration),
            WeaponClass.ThrowingKnife => (Balance.ThrowingKnifeMass, Balance.ThrowingKnifePenetration),
            WeaponClass.Javelin => (Balance.JavelinMass, RcmBridge.JavelinPenMult),
            _ => (Balance.ArrowMass, 1f),
        };
        DamageTypes type = projectile.ThrustDamageType == DamageTypes.Invalid ? DamageTypes.Pierce : projectile.ThrustDamageType;
        Offense offense = new()
        {
            Class = projectile.WeaponClass,
            DamageType = type,
            WeaponFactor = MathF.Sqrt(MathF.Max(projectile.ThrustDamageFactor, Balance.MinDamageFactor)),
            IsMissile = true,
            MissileSpeed = launcher.MissileSpeed,
            MissileMass = mass,
            MissileTypeMult = typeMult,
            Concussive = RcmBridge.ConcussiveFactor(projectile, true, 1),
        };
        Finish(offense, troop, launcher);
        return offense;
    }

    private static void Finish(Offense offense, CharacterObject troop, WeaponComponentData? skillWeapon)
    {
        if (RcmBridge.SkillScalingOn && skillWeapon?.RelevantSkill is not null)
        {
            float t = MBMath.ClampFloat(troop.GetSkillValue(skillWeapon.RelevantSkill) / RcmBridge.SkillReference, 0f, 1f);
            offense.SkillMult = RcmBridge.MinSkillMult + (RcmBridge.MaxSkillMult - RcmBridge.MinSkillMult) * t;
        }
        offense.NakedNorm = ComputeNakedNorm(offense);
    }

    private static Defense GetDefense(CharacterObject troop)
    {
        if (DefenseCache.TryGetValue(troop, out Defense? cached)) return cached;
        Defense built = BuildDefense(troop.Equipment, troop.IsMounted);
        DefenseCache[troop] = built;
        return built;
    }

    private static Defense BuildDefense(Equipment equipment, bool mounted)
    {
        RcmBridge.ArmorSet armor = RcmBridge.ReadArmor(equipment);
        Zone[] zones = new Zone[ZoneLayout.Length];
        for (int i = 0; i < zones.Length; i++)
        {
            (BoneBodyPartType part, float weight, float exposed, bool isHead) = ZoneLayout[i];
            float coverage = 0f;
            bool face = exposed > 0f;
            RcmBridge.ZoneArmor zone = face ? armor.Face(out coverage) : part == BoneBodyPartType.Neck ? armor.Neck() : armor.At(part);
            zones[i] = new Zone
            {
                Part = part, Weight = weight, Armor = zone.Armor, Mat = zone.Mat, BoxedMat = zone.BoxedMat, IsHead = isHead,
                Exposed = face ? MathF.Pow(1f - coverage, RcmBridge.FaceExposureExponent) : 0f,
                OpenFace = face && coverage <= Balance.OpenFaceCoverage,
            };
        }

        Defense defense = new() { Zones = zones, Mounted = mounted };
        if (defense.Mounted)
        {
            RcmBridge.ZoneArmor harness = RcmBridge.HorseArmor(equipment[EquipmentIndex.HorseHarness], VanillaSimulationModel.HorseArmor(equipment));
            defense.HorseZone = new Zone { Part = BoneBodyPartType.Chest, Weight = 1f, Armor = harness.Armor, Mat = harness.Mat, BoxedMat = harness.BoxedMat };
        }
        return defense;
    }
}
