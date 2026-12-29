using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Data;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Simulation;

// Adaptation of RCM's per-hit pipeline for map-event simulations. No agents or hitboxes exist here, so each
// striker/struck troop pair gets one cached table of damage per body zone; per simulated hit it is a lookup and a zone draw.
internal static class RcmSimulationModel
{
    private static readonly Dictionary<CharacterObject, Offense> OffenseCache = new();
    private static readonly Dictionary<CharacterObject, Defense> DefenseCache = new();
    private static readonly Dictionary<(CharacterObject Striker, CharacterObject Struck), ZoneTable> PairCache = new();

    private static readonly Dictionary<CharacterObject, float> BluntThroughCache = new();
    private static Offense? _practiceBlunt;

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
        internal bool ThrustBoosted;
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
        BluntThroughCache.Clear();
        _practiceBlunt = null;
    }

    internal static ZoneTable GetZoneTable(CharacterObject striker, CharacterObject struck)
    {
        (CharacterObject, CharacterObject) key = (striker, struck);
        if (PairCache.TryGetValue(key, out ZoneTable? cached)) return cached;
        ZoneTable table = BuildTable(GetOffense(striker), GetDefense(struck), VanillaSimulationModel.NakedDamage(striker));
        PairCache[key] = table;
        return table;
    }

    // RCM's pipeline runs at Balance.RcmReferenceMagnitude (it is linear in magnitude); its zone damages are rescaled so an unarmored
    // hit equals vanilla's mission damage for this weapon and skill, times RCM's own skill scaling.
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
        return ZoneTable.Build(damage, weights, horseShare > 0f ? ZoneDamage(off, in def.HorseZone) * scale : 0f, horseShare);
    }

    private static float ZoneDamage(Offense off, in Zone z)
    {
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
        float bluntEffectiveness;
        if (z.IsHead)
        {
            bool rigid = plate || z.Mat is RcmBridge.Material.Scale or RcmBridge.Material.Lamellar;
            bluntEffectiveness = rigid ? RcmBridge.BluntArmorEffectiveness : RcmBridge.BluntArmorEffectiveness * Balance.SoftHelmetBluntArmor;
            if (!rigid) concussive *= Balance.SoftHelmetConcussion;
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
            weaponFactor, concussive, penMult, z.Exposed, bluntEffectiveness, z.IsHead);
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
        Defense built = BuildDefense(troop);
        DefenseCache[troop] = built;
        return built;
    }

    private static Defense BuildDefense(CharacterObject troop)
    {
        Equipment equipment = troop.Equipment;
        RcmBridge.SlotProfile head = RcmBridge.Classify(equipment[EquipmentIndex.NumAllWeaponSlots]);
        RcmBridge.SlotProfile body = RcmBridge.Classify(equipment[EquipmentIndex.Body]);
        RcmBridge.SlotProfile legs = RcmBridge.Classify(equipment[EquipmentIndex.Leg]);
        RcmBridge.SlotProfile hands = RcmBridge.Classify(equipment[EquipmentIndex.Gloves]);
        RcmBridge.SlotProfile cape = RcmBridge.Classify(equipment[EquipmentIndex.Cape]);

        // Mirrors RCM's GetArmorValueAtHitLocation / GetMaterialAtHitLocation zone mapping.
        float neckHead = head.HasNeckProtection ? head.NeckArmor : 0f;
        float neckBody = body.HasNeckProtection ? body.NeckArmor : 0f;
        float neckCape = cape.HasNeckProtection ? cape.NeckArmor : 0f;
        float neckArmor = neckHead + neckBody + neckCape;
        RcmBridge.SlotProfile neckSource =
            neckHead >= neckBody && neckHead >= neckCape && head.HasNeckProtection ? head
            : neckBody >= neckCape && body.HasNeckProtection ? body
            : cape.HasNeckProtection ? cape : default;
        RcmBridge.Material neckMat = neckSource.Mat;
        object neckBoxed = neckSource.BoxedMat ?? RcmBridge.BoxedNone;
        if (neckArmor <= 0f && body.BodyArmor > 0f)
        {
            neckArmor = body.BodyArmor * Balance.NeckArmorFromBody;
            neckMat = body.Mat;
            neckBoxed = body.BoxedMat;
        }

        bool faceProtected = head.HasFaceProtection && head.FaceCoverage > 0f;
        float faceExposed = faceProtected ? MathF.Pow(1f - head.FaceCoverage, RcmBridge.FaceExposureExponent) : 1f;

        RcmBridge.Material armsMat = hands.Mat != RcmBridge.Material.None ? hands.Mat : body.Mat;
        object armsBoxed = hands.Mat != RcmBridge.Material.None ? hands.BoxedMat : body.BoxedMat;
        RcmBridge.Material legsMat = legs.Mat != RcmBridge.Material.None ? legs.Mat : body.Mat;
        object legsBoxed = legs.Mat != RcmBridge.Material.None ? legs.BoxedMat : body.BoxedMat;

        Zone[] zones =
        [
            new Zone { Part = BoneBodyPartType.Head, Weight = ZoneLayout[0].Weight, Armor = head.HeadArmor, Mat = head.Mat, BoxedMat = head.BoxedMat ?? RcmBridge.BoxedNone, Exposed = 0f, IsHead = true },
            new Zone { Part = BoneBodyPartType.Head, Weight = ZoneLayout[1].Weight, Armor = faceProtected ? head.HeadArmor : 0f, Mat = faceProtected ? head.Mat : RcmBridge.Material.None, BoxedMat = faceProtected ? head.BoxedMat! : RcmBridge.BoxedNone, Exposed = faceExposed, IsHead = true },
            new Zone { Part = BoneBodyPartType.Neck, Weight = ZoneLayout[2].Weight, Armor = neckArmor, Mat = neckMat, BoxedMat = neckBoxed },
            new Zone { Part = BoneBodyPartType.Chest, Weight = ZoneLayout[3].Weight, Armor = body.BodyArmor, Mat = body.Mat, BoxedMat = body.BoxedMat ?? RcmBridge.BoxedNone },
            new Zone { Part = BoneBodyPartType.Abdomen, Weight = ZoneLayout[4].Weight, Armor = body.BodyArmor * Balance.AbdomenArmorFromBody, Mat = body.Mat, BoxedMat = body.BoxedMat ?? RcmBridge.BoxedNone },
            new Zone { Part = BoneBodyPartType.ShoulderLeft, Weight = ZoneLayout[5].Weight, Armor = body.ArmArmor + hands.ArmArmor * Balance.ShoulderArmorFromHands, Mat = body.Mat, BoxedMat = body.BoxedMat ?? RcmBridge.BoxedNone },
            new Zone { Part = BoneBodyPartType.ArmLeft, Weight = ZoneLayout[6].Weight, Armor = hands.ArmArmor + body.ArmArmor * Balance.ArmArmorFromBody, Mat = armsMat, BoxedMat = armsBoxed ?? RcmBridge.BoxedNone },
            new Zone { Part = BoneBodyPartType.Legs, Weight = ZoneLayout[7].Weight, Armor = legs.LegArmor + body.LegArmor, Mat = legsMat, BoxedMat = legsBoxed ?? RcmBridge.BoxedNone },
        ];

        Defense defense = new() { Zones = zones, Mounted = troop.IsMounted };
        if (defense.Mounted)
        {
            RcmBridge.SlotProfile harness = RcmBridge.Classify(equipment[EquipmentIndex.HorseHarness]);
            defense.HorseZone = new Zone { Part = BoneBodyPartType.Chest, Weight = 1f, Armor = harness.BodyArmor, Mat = harness.Mat, BoxedMat = harness.BoxedMat ?? RcmBridge.BoxedNone };
        }
        return defense;
    }

    // Tournament: blunt practice weapon vs the troop's own armor. Frontal EV, no horse share, uncompressed.
    internal static float GetBluntDamageThrough(CharacterObject troop)
    {
        if (BluntThroughCache.TryGetValue(troop, out float cached)) return cached;
        Offense off = _practiceBlunt ??= BuildPracticeBlunt();
        Zone[] zones = GetDefense(troop).Zones;
        float total = 0f;
        for (int i = 0; i < zones.Length; i++) total += ZoneDamage(off, in zones[i]) * zones[i].Weight;
        float through = MBMath.ClampFloat(total / (Balance.RcmReferenceMagnitude * off.NakedNorm), Balance.MinArmorThrough, 1f);
        BluntThroughCache[troop] = through;
        return through;
    }

    private static Offense BuildPracticeBlunt()
    {
        Offense offense = new() { Class = WeaponClass.Mace, DamageType = DamageTypes.Blunt, WeaponFactor = 1f, Concussive = RcmBridge.ConcussiveFactor(null, false, 0) };
        offense.NakedNorm = ComputeNakedNorm(offense);
        return offense;
    }
}
