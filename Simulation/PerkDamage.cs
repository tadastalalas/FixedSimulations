using System;
using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ComponentInterfaces;

namespace FixedSimulations.Simulation;

// How much the perks of a captain, and of a hero for his own hits, change the damage of a strike. Asks the game's own damage model for the same hit
// with and without them, so there is no copied list of perks and models of other mods count, too.
// Only the two steps of the model that work outside a mission (no agents): ApplyDamageAmplifications and ApplyDamageReductions.
// War Sails needs a patch for it: Compat\WarSailsBridge.cs.
internal static class PerkDamage
{
    private static readonly AttackCollisionData Swing = Collision(StrikeType.Swing);
    private static readonly AttackCollisionData Thrust = Collision(StrikeType.Thrust);
    private static bool _failed;

    internal static void Clear() => _failed = false;

    // Own = whose captain it is: the striker, or with StrikeKind.Taken the struck troop.
    internal static float Factor(Dictionary<(CharacterObject?, CharacterObject, CharacterObject, StrikeKind), float> cache,
        CharacterObject? captain, CharacterObject own, CharacterObject other, StrikeKind kind, float damage)
    {
        if (_failed || (captain is null && !own.IsHero)) return 1f;
        (CharacterObject?, CharacterObject, CharacterObject, StrikeKind) key = (captain, own, other, kind);
        if (cache.TryGetValue(key, out float factor)) return factor;
        factor = Compute(captain, own, other, kind, MathF.Max(damage, 1f));
        cache[key] = factor;
        return factor;
    }

    private static float Compute(CharacterObject? captain, CharacterObject own, CharacterObject other, StrikeKind kind, float damage)
    {
        try // interop boundary: models of other mods may expect a running mission
        {
            if (MissionGameModels.Current?.AgentApplyDamageModel is not { } model) return 1f;
            bool taken = (kind & StrikeKind.Taken) != 0;
            bool missile = (kind & StrikeKind.Missile) != 0;
            AttackInformation strike = Describe(taken ? other : own, taken ? own : other, kind);
            AttackCollisionData collision = !missile && IsThrust(strike.AttackerWeapon.CurrentUsageItem) ? Thrust : Swing;
            // A hero's own perks count, so his hit is compared with one without any perks.
            float without = own.IsHero ? damage : Ask(model, strike, collision, taken, null, damage);
            float factor = without > 0f ? MathF.Max(Ask(model, strike, collision, taken, captain, damage) / without, 0f) : 1f;
            return taken || !own.IsHero ? factor : factor * (1f + SkillMasteryBridge.DamageBonus(own.HeroObject, missile));
        }
        catch (Exception e)
        {
            _failed = true;
            FsLog.Warn($"The damage model of the game could not be asked outside a battle: perks of captains and heroes do not count in simulated battles. {e}");
            return 1f;
        }
    }

    private static float Ask(AgentApplyDamageModel model, AttackInformation strike, in AttackCollisionData collision, bool taken, CharacterObject? captain, float damage)
    {
        if (!taken)
        {
            strike.AttackerCaptainCharacter = captain;
            return model.ApplyDamageAmplifications(in strike, in collision, damage);
        }
        strike.VictimCaptainCharacter = captain;
        strike.DoesAttackerHaveMountAgent = false; // the riding penalty needs an agent and is no perk
        return model.ApplyDamageReductions(in strike, in collision, damage);
    }

    private static AttackInformation Describe(CharacterObject striker, CharacterObject struck, StrikeKind kind)
    {
        BattleEnvironment environment = (kind & StrikeKind.Naval) != 0 ? BattleEnvironment.Naval : BattleEnvironment.Land;
        return new AttackInformation
        {
            AttackerAgentCharacter = striker,
            VictimAgentCharacter = struck,
            IsAttackerAgentHuman = true,
            IsVictimAgentHuman = true,
            IsAttackerAIControlled = true,
            DoesAttackerHaveMountAgent = (kind & StrikeKind.StrikerMounted) != 0,
            DoesVictimHaveMountAgent = (kind & StrikeKind.StruckMounted) != 0,
            AttackerBattleEnvironment = environment,
            VictimBattleEnvironment = environment,
            AttackerWeapon = (kind & StrikeKind.Missile) != 0 ? Missile(striker) : MeleeWeapon(striker),
            OffHandItem = (kind & StrikeKind.Missile) != 0 ? default : Shield(striker),
            VictimMainHandWeapon = Launcher(struck) is { IsEmpty: false } launcher ? launcher : MeleeWeapon(struck),
            // Neither fresh nor badly hurt: perks for these moments do not count.
            AttackerHitPointRate = Balance.PerkHitPointRate,
            VictimHitPointRate = Balance.PerkHitPointRate,
            VictimAgentHealth = Balance.PerkHitPointRate,
            VictimAgentMaxHealth = 1f,
        };
    }

    private static bool IsThrust(WeaponComponentData? weapon) => weapon is not null && weapon.ThrustDamage > weapon.SwingDamage;

    // The same weapons as VanillaSimulationModel: the first one of its kind.
    private static MissionWeapon MeleeWeapon(CharacterObject troop) => FirstWeapon(troop.Equipment, IsMelee);

    private static MissionWeapon Launcher(CharacterObject troop) => FirstWeapon(troop.Equipment, IsLauncher);

    private static MissionWeapon Shield(CharacterObject troop) => FirstWeapon(troop.Equipment, IsShield);

    // In a mission the weapon of a missile hit is the arrow, bolt or javelin itself.
    private static MissionWeapon Missile(CharacterObject troop)
    {
        MissionWeapon launcher = Launcher(troop);
        if (launcher.CurrentUsageItem is not { } usage || usage.AmmoClass == WeaponClass.Undefined || usage.AmmoClass == usage.WeaponClass) return launcher;
        Equipment equipment = troop.Equipment;
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
            if (equipment[slot].Item?.WeaponComponent?.PrimaryWeapon is { } ammo && ammo.WeaponClass == usage.AmmoClass)
                return new MissionWeapon(equipment[slot].Item, equipment[slot].ItemModifier, null);
        return launcher;
    }

    private static bool IsMelee(WeaponComponentData weapon) => !weapon.IsShield && !weapon.IsAmmo && weapon.IsMeleeWeapon;

    private static bool IsLauncher(WeaponComponentData weapon) => !weapon.IsShield && !weapon.IsAmmo && weapon.IsRangedWeapon;

    private static bool IsShield(WeaponComponentData weapon) => weapon.IsShield;

    private static MissionWeapon FirstWeapon(Equipment equipment, Func<WeaponComponentData, bool> fits)
    {
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
            if (equipment[slot].Item?.WeaponComponent?.PrimaryWeapon is { } weapon && fits(weapon))
                return new MissionWeapon(equipment[slot].Item, equipment[slot].ItemModifier, null);
        return default;
    }

    // A plain hit on the body: no shield, no charge, no fall.
    private static AttackCollisionData Collision(StrikeType strike) =>
        AttackCollisionData.GetAttackCollisionDataForDebugPurpose(false, false, false, true, false, false, false, false, false, false, false, false,
            CombatCollisionResult.StrikeAgent, 0, (int)strike, (int)DamageTypes.Cut, 0, BoneBodyPartType.Chest, 0, Agent.UsageDirection.AttackLeft, 0,
            CombatHitResultFlags.NormalHit, 1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, Vec3.Up, Vec3.Forward, Vec3.Zero, Vec3.Zero, Vec3.Zero, Vec3.Zero, Vec3.Up);
}
