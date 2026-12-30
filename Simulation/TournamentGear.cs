using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Data;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations.Simulation;

// Weapons of a match as TournamentFightMissionController.PrepareForMatch hands them out: one template of the town's culture for the
// match, the n-th fighter of every team gets its n-th set. Armor stays the fighter's own (TournamentArmor).
internal static class TournamentGear
{
    // Null when the game has no template at all.
    internal static Equipment[]? DrawSets(CultureObject culture, int teamSize)
    {
        MBReadOnlyList<CharacterObject> templates = teamSize switch
        {
            2 => culture.TournamentTeamTemplatesForTwoParticipant,
            4 => culture.TournamentTeamTemplatesForFourParticipant,
            _ => culture.TournamentTeamTemplatesForOneParticipant,
        };
        CharacterObject? template = templates.Count > 0 ? templates[MBRandom.RandomInt(templates.Count)]
            : Game.Current.ObjectManager.GetObject<CharacterObject>(teamSize switch
            {
                2 => "tournament_template_empire_two_participant_set_v1",
                4 => "tournament_template_empire_four_participant_set_v1",
                _ => "tournament_template_empire_one_participant_set_v1",
            });
        if (template is null) return null;
        List<Equipment> sets = [];
        foreach (Equipment set in template.BattleEquipments) sets.Add(set.Clone());
        if (sets.Count == 0) return null;
        Equipment[] drawn = sets.ToArray();
        if (RbmTournamentBridge.IsActive) RbmTournamentBridge.Arm(drawn, teamSize);
        return drawn;
    }

    // The weapons and the horse of the set, the armor of the fighter.
    internal static void Dress(TournamentFighter fighter, Equipment set)
    {
        Equipment gear = set.Clone();
        for (EquipmentIndex slot = EquipmentIndex.ArmorItemBeginSlot; slot < EquipmentIndex.ArmorItemEndSlot; slot++)
            if (!fighter.Armor[slot].IsEmpty) gear[slot] = fighter.Armor[slot];
        Equip(fighter, gear);
    }

    // Skills and missiles for this gear.
    internal static void Equip(TournamentFighter fighter, Equipment gear)
    {
        fighter.Gear = gear;
        fighter.Health = fighter.MaxHealth;
        fighter.HasShield = false;
        WeaponComponentData? melee = null, launcher = null;
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
        {
            WeaponComponentData? weapon = gear[slot].Item?.PrimaryWeapon;
            if (weapon is null || weapon.IsAmmo) continue;
            if (weapon.IsShield) fighter.HasShield = true;
            else if (weapon.IsRangedWeapon) launcher ??= weapon;
            else if (weapon.IsMeleeWeapon) melee ??= weapon;
        }
        SkillObject footwork = fighter.IsMounted ? DefaultSkills.Riding : DefaultSkills.Athletics;
        fighter.Melee = Skill(fighter.Character, melee?.RelevantSkill ?? DefaultSkills.Athletics) + Balance.FootworkShare * Skill(fighter.Character, footwork);
        fighter.Melee = MathF.Max(fighter.Melee, Balance.MinCompetence);
        fighter.Aim = launcher is null ? 0f : MathF.Max(Skill(fighter.Character, launcher.RelevantSkill), Balance.MinCompetence);
        fighter.Missiles = launcher is null ? 0 : CountMissiles(gear, launcher);
        // Gumbel draw: with it the odds of two single fighters are (strength ratio) to the power of Skill Decisiveness.
        float roll = MBMath.ClampFloat(MBRandom.RandomFloat, Balance.MinFormRoll, 1f - Balance.MinFormRoll);
        fighter.Form = MathF.Pow(-MathF.Log(roll), -1f / ModSettings.TournamentDecisiveness);
    }

    private static float Skill(CharacterObject character, SkillObject? skill) =>
        skill is null ? 0f : character.GetSkillValue(skill) / Balance.TournamentSkillCap;

    private static int CountMissiles(Equipment gear, WeaponComponentData launcher)
    {
        WeaponClass ammo = launcher.AmmoClass == WeaponClass.Undefined ? launcher.WeaponClass : launcher.AmmoClass;
        int count = 0;
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
            if (gear[slot].Item?.PrimaryWeapon is { } weapon && weapon.WeaponClass == ammo) count += MathF.Max((int)weapon.MaxDataValue, 1);
        return count;
    }
}
