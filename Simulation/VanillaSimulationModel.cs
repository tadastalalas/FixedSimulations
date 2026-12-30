using System.Collections.Generic;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Simulation;

// FS-FEATURE: Vanilla damage model (setups without RCM or RBM Combat) | gate: always (fallback model)
// Same zones and caches as RbmSimulationModel; one cached damage table per troop pair. Zone damage goes through the active mission models
// (StrikeMagnitudeModel.ComputeRawDamage, AgentApplyDamageModel.GetDamageMultiplierForBodyPart), so a mod that
// changes them in missions changes them here too. Magnitudes: listed weapon damage × skill damage bonus; missiles at launch speed.
internal static class VanillaSimulationModel
{
    private sealed class Offense
    {
        internal DamageTypes DamageType;
        internal float Magnitude;
        internal bool IsMissile;
        internal float SkillBonus = 1f;
        internal float NakedNorm = 1f;
    }

    private struct Zone
    {
        internal BoneBodyPartType Part;
        internal float Weight;
        internal float Armor;
    }

    private sealed class Defense
    {
        internal Zone[] Zones = [];
        internal bool Mounted;
        internal float HorseArmor;
        internal float HorseAbsorbed = 1f;
    }

    // Hit distribution of the RCM/RBM models; vanilla has no face zone, so its 4 % joins the head (head armor).
    private static readonly (BoneBodyPartType Part, float Weight)[] ZoneLayout =
    [
        (BoneBodyPartType.Head, Balance.HeadAndFaceHitShare), (BoneBodyPartType.Neck, Balance.NeckHitShare), (BoneBodyPartType.Chest, Balance.ChestHitShare),
        (BoneBodyPartType.Abdomen, Balance.AbdomenHitShare), (BoneBodyPartType.ShoulderLeft, Balance.ShoulderHitShare), (BoneBodyPartType.ArmLeft, Balance.ArmHitShare),
        (BoneBodyPartType.Legs, Balance.LegHitShare),
    ];

    private static readonly Dictionary<CharacterObject, Offense> OffenseCache = new();
    private static readonly Dictionary<CharacterObject, Defense> DefenseCache = new();
    private static readonly Dictionary<(CharacterObject Striker, CharacterObject Struck), ZoneTable?> PairCache = new();
    private static bool _reported;

    internal static void Clear()
    {
        OffenseCache.Clear();
        DefenseCache.Clear();
        PairCache.Clear();
    }

    internal static ZoneTable? GetZoneTable(CharacterObject striker, CharacterObject struck)
    {
        (CharacterObject, CharacterObject) key = (striker, struck);
        if (PairCache.TryGetValue(key, out ZoneTable? cached)) return cached;
        ZoneTable? table = null;
        try
        {
            if (MissionGameModels.Current is { } models) table = BuildTable(models, GetOffense(models, striker), GetDefense(struck));
        }
        catch (System.Exception e) // interop boundary: other mods may patch the mission models; the pair keeps vanilla's number
        {
            Report(e);
        }
        PairCache[key] = table;
        return table;
    }

    // Hits of tournament fighters in the gear of one match; nothing is cached. False when the mission models are missing or failed.
    internal static bool BuildTables(List<TournamentFighter> fighters, ZoneTable?[,] melee, ZoneTable?[,] missile)
    {
        try
        {
            if (MissionGameModels.Current is not { } models) return false;
            Defense[] defenses = new Defense[fighters.Count];
            for (int i = 0; i < defenses.Length; i++) defenses[i] = BuildDefense(fighters[i].Gear, fighters[i].IsMounted);
            for (int i = 0; i < defenses.Length; i++)
            {
                TournamentFighter fighter = fighters[i];
                Offense strike = BuildMelee(models, fighter.Character, fighter.Gear);
                Offense? shot = fighter.Missiles > 0 ? BuildRanged(models, fighter.Character, fighter.Gear) : null;
                for (int j = 0; j < defenses.Length; j++)
                {
                    if (fighters[j].Team == fighter.Team) continue;
                    melee[i, j] = BuildTable(models, strike, defenses[j]);
                    missile[i, j] = shot is null ? null : BuildTable(models, shot, defenses[j]);
                }
            }
            return true;
        }
        catch (System.Exception e) // interop boundary, as above
        {
            Report(e);
            return false;
        }
    }

    // As NakedDamage below, for a fighter in other gear than his own.
    internal static float NakedDamage(CharacterObject striker, Equipment gear, bool missile)
    {
        try
        {
            if (MissionGameModels.Current is not { } models) return 0f;
            Offense? shot = missile ? BuildRanged(models, striker, gear) : null;
            return NakedDamage(shot ?? BuildMelee(models, striker, gear), missile);
        }
        catch (System.Exception e) // interop boundary, as above
        {
            Report(e);
            return 0f;
        }
    }

    private static float NakedDamage(Offense offense, bool withSkillBonus) =>
        withSkillBonus || offense.SkillBonus <= 0f ? offense.NakedNorm : offense.NakedNorm / offense.SkillBonus;

    // Unarmored, zone-weighted hit in HP (vanilla weapon damage, with or without its skill bonus); scales the RCM model. 0 if unavailable.
    internal static float NakedDamage(CharacterObject striker, bool withSkillBonus)
    {
        try
        {
            if (MissionGameModels.Current is not { } models) return 0f;
            return NakedDamage(GetOffense(models, striker), withSkillBonus);
        }
        catch (System.Exception e) // interop boundary, as above
        {
            Report(e);
            return 0f;
        }
    }

    private static void Report(System.Exception e)
    {
        if (_reported) return;
        _reported = true;
        FsLog.Error("Vanilla damage model failed, affected pairs keep vanilla's number.", e);
    }

    private static ZoneTable BuildTable(MissionGameModels models, Offense off, Defense def)
    {
        Zone[] zones = def.Zones;
        float[] damage = new float[zones.Length], weights = new float[zones.Length];
        for (int i = 0; i < zones.Length; i++)
        {
            damage[i] = ZoneDamage(models, off, zones[i].Part, zones[i].Armor, 1f, true);
            weights[i] = zones[i].Weight;
        }
        float horseShare = def.Mounted ? ModSettings.HorseHitShare * Balance.PercentToShare : 0f;
        float horse = horseShare > 0f ? ZoneDamage(models, off, BoneBodyPartType.Chest, def.HorseArmor, def.HorseAbsorbed, false) : 0f;
        return ZoneTable.Build(DamageModel.Vanilla, off.IsMissile, damage, weights, horse, horseShare);
    }

    // One landed hit on one zone, as MissionCombatMechanicsHelper.ComputeBlowDamage (no perks, shield or sneak attack).
    private static float ZoneDamage(MissionGameModels models, Offense off, BoneBodyPartType part, float armor, float absorbed, bool human) =>
        models.StrikeMagnitudeModel.ComputeRawDamage(off.DamageType, off.Magnitude, armor, absorbed)
        * models.AgentApplyDamageModel.GetDamageMultiplierForBodyPart(part, off.DamageType, human, off.IsMissile);

    private static Offense GetOffense(MissionGameModels models, CharacterObject troop)
    {
        if (OffenseCache.TryGetValue(troop, out Offense? cached)) return cached;
        Equipment equipment = troop.Equipment;
        Offense built = (troop.IsRanged ? BuildRanged(models, troop, equipment) : null) ?? BuildMelee(models, troop, equipment);
        OffenseCache[troop] = built;
        return built;
    }

    private static Offense BuildMelee(MissionGameModels models, CharacterObject troop, Equipment equipment)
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
        if (weapon is null) return Strike(models, DamageTypes.Blunt, Balance.UnarmedBaseMagnitude, false);
        float skill = SkillMultiplier(troop, weapon.RelevantSkill);
        // Listed damage = sweet-spot magnitude × damage factor at the weapon's own speed (Crafting), i.e. a full mission swing.
        Offense? swing = weapon.SwingDamage > 0 && weapon.SwingDamageType != DamageTypes.Invalid
            ? Strike(models, weapon.SwingDamageType, element.GetModifiedSwingDamageForUsage(0) * skill, false)
            : null;
        Offense? thrust = weapon.ThrustDamage > 0 && weapon.ThrustDamageType != DamageTypes.Invalid
            ? Strike(models, weapon.ThrustDamageType, element.GetModifiedThrustDamageForUsage(0) * skill, false)
            : null;
        // AI mixes both; keep the strike that hurts an unarmored target more (NakedNorm is body-part weighted).
        Offense best = swing is null ? thrust ?? Strike(models, DamageTypes.Blunt, 0f, false)
             : thrust is null || swing.NakedNorm >= thrust.NakedNorm ? swing : thrust;
        best.SkillBonus = skill;
        return best;
    }

    private static Offense? BuildRanged(MissionGameModels models, CharacterObject troop, Equipment equipment)
    {
        EquipmentElement launcherElement = default;
        WeaponComponentData? launcher = null;
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
        {
            EquipmentElement candidate = equipment[slot];
            WeaponComponentData? data = candidate.Item?.WeaponComponent?.PrimaryWeapon;
            if (data is null || data.IsShield || data.IsAmmo || !data.IsRangedWeapon) continue;
            launcher = data;
            launcherElement = candidate;
            break;
        }
        if (launcher is null) return null;

        WeaponComponentData projectile = launcher;
        float totalDamage;
        bool thrown = launcher.AmmoClass == WeaponClass.Undefined || launcher.AmmoClass == launcher.WeaponClass;
        if (thrown) totalDamage = launcherElement.GetModifiedMissileDamageForUsage(0);
        else
        {
            EquipmentElement ammoElement = default;
            WeaponComponentData? ammo = null;
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
            {
                EquipmentElement candidate = equipment[slot];
                WeaponComponentData? data = candidate.Item?.WeaponComponent?.PrimaryWeapon;
                if (data is null || data.WeaponClass != launcher.AmmoClass) continue;
                ammo = data;
                ammoElement = candidate;
                break;
            }
            if (ammo is null) return null;
            projectile = ammo;
            // Mission.OnAgentShootMissile adds the launcher's thrust damage to the ammo's missile damage.
            totalDamage = ammoElement.GetModifiedMissileDamageForUsage(0) + launcherElement.GetModifiedThrustDamageForUsage(0);
        }
        DamageTypes type = projectile.WeaponClass == WeaponClass.ThrowingAxe ? projectile.SwingDamageType : projectile.ThrustDamageType;
        if (type == DamageTypes.Invalid) type = DamageTypes.Pierce;
        // Missile magnitude = (speed ÷ base speed)² × total damage; at launch speed the ratio is 1.
        return Strike(models, type, totalDamage * SkillMultiplier(troop, launcher.RelevantSkill), true);
    }

    // As SandboxAgentStatCalculateModel.GetWeaponDamageMultiplier (which needs an Agent); crossbows get no bonus there.
    private static float SkillMultiplier(CharacterObject troop, SkillObject? skill)
    {
        SkillEffect? effect = skill == DefaultSkills.OneHanded ? DefaultSkillEffects.OneHandedDamage
            : skill == DefaultSkills.TwoHanded ? DefaultSkillEffects.TwoHandedDamage
            : skill == DefaultSkills.Polearm ? DefaultSkillEffects.PolearmDamage
            : skill == DefaultSkills.Bow ? DefaultSkillEffects.BowDamage
            : skill == DefaultSkills.Throwing ? DefaultSkillEffects.ThrowingDamage
            : null;
        if (effect is null || skill is null) return 1f;
        ExplainedNumber multiplier = new(1f);
        SkillHelper.AddSkillBonusForSkillLevel(effect, ref multiplier, troop.GetSkillValue(skill));
        return MathF.Max(0f, multiplier.ResultNumber);
    }

    private static Offense Strike(MissionGameModels models, DamageTypes damageType, float magnitude, bool missile)
    {
        Offense offense = new() { DamageType = damageType, Magnitude = MathF.Max(magnitude, 0f), IsMissile = missile };
        float naked = 0f;
        for (int i = 0; i < ZoneLayout.Length; i++)
            naked += ZoneDamage(models, offense, ZoneLayout[i].Part, 0f, 1f, true) * ZoneLayout[i].Weight;
        offense.NakedNorm = MathF.Max(naked, Balance.MinNakedHit);
        return offense;
    }

    private static Defense GetDefense(CharacterObject troop)
    {
        if (DefenseCache.TryGetValue(troop, out Defense? cached)) return cached;
        Defense built = BuildDefense(troop.Equipment, troop.IsMounted);
        DefenseCache[troop] = built;
        return built;
    }

    // Armor per zone as Agent.GetBaseArmorEffectivenessForBodyPart with SandboxAgentStatCalculateModel's sums (no perks).
    private static Defense BuildDefense(Equipment e, bool mounted)
    {
        float head = e.GetHeadArmorSum(), body = e.GetHumanBodyArmorSum(), arms = e.GetArmArmorSum(), legs = e.GetLegArmorSum();
        Zone[] zones = new Zone[ZoneLayout.Length];
        for (int i = 0; i < zones.Length; i++)
        {
            BoneBodyPartType part = ZoneLayout[i].Part;
            zones[i] = new Zone
            {
                Part = part,
                Weight = ZoneLayout[i].Weight,
                Armor = part switch
                {
                    BoneBodyPartType.Head or BoneBodyPartType.Neck => head,
                    BoneBodyPartType.ArmLeft or BoneBodyPartType.ArmRight => arms,
                    BoneBodyPartType.Legs => legs,
                    _ => body,
                },
            };
        }
        Defense defense = new() { Zones = zones, Mounted = mounted };
        if (!defense.Mounted) return defense;
        defense.HorseArmor = HorseArmor(e);
        defense.HorseAbsorbed = e[EquipmentIndex.Horse].Item?.HorseComponent?.Monster?.AbsorbedDamageRatio ?? 1f;
        return defense;
    }

    // Mount armor as the mission's horse stats: mount body armor of every item after the first weapon slot.
    internal static float HorseArmor(Equipment e)
    {
        float armor = 0f;
        for (int i = 1; i <= (int)EquipmentIndex.HorseHarness; i++)
            if (e[i].Item is not null) armor += e[i].GetModifiedMountBodyArmor();
        return armor;
    }
}
