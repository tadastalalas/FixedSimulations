using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Data;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations.Simulation;

// Damage of tournament fighters, from the same damage model as simulated battles (RCM, else RBM Combat, else vanilla), for the weapons
// and armor of the match.
internal static class TournamentHits
{
    private const int Self = 0, Unarmored = 1, Twin = 2;
    private static readonly List<TournamentFighter> Probe = [];
    private static readonly ZoneTable?[,] ProbeMelee = new ZoneTable?[Twin + 1, Twin + 1];
    private static readonly ZoneTable?[,] ProbeMissile = new ZoneTable?[Twin + 1, Twin + 1];

    // One landed hit of fighter i on fighter j of another team. False: no model could be used.
    internal static bool BuildTables(List<TournamentFighter> fighters, ZoneTable?[,] melee, ZoneTable?[,] missile)
    {
        if (ModSettings.RcmSimulationDamage && RcmBridge.IsActive && RcmSimulationModel.BuildTables(fighters, melee, missile)) return true;
        return ModSettings.RbmSimulationDamage && RbmBridge.IsCombatActive
            ? RbmSimulationModel.BuildTables(fighters, melee, missile)
            : VanillaSimulationModel.BuildTables(fighters, melee, missile);
    }

    internal static TournamentFighter NewFighter(CharacterObject character, Equipment armor) => new(character, armor)
    {
        MaxHealth = MathF.Max(character.MaxHitPoints(), 1),
        DamageFactor = character.IsHero ? 1f : ModSettings.TournamentTroopStrength * Balance.PercentToShare,
    };

    // The two numbers the game's skipped matches are fought with (damage per turn, damage to go down), made of the same parts as a
    // simulated match: skill, weapon, armor, hit points and form. Skill and form count in the attack, so they count once in a duel.
    // Armor against his own weapon: in a duel the enemy has the same one, in team matches it is an approximation.
    internal static bool TryStrength(CharacterObject character, Equipment gear, out float attack, out float defence)
    {
        attack = defence = 0f;
        Probe.Clear();
        for (int i = Self; i <= Twin; i++)
        {
            TournamentFighter fighter = NewFighter(character, gear);
            fighter.Team = i;
            TournamentGear.Equip(fighter, i == Unarmored ? new Equipment() : gear);
            Probe.Add(fighter);
        }
        bool isBuilt = BuildTables(Probe, ProbeMelee, ProbeMissile);
        TournamentFighter self = Probe[Self];
        Probe.Clear();
        if (!isBuilt || ProbeMelee[Self, Unarmored] is not { } unarmored || ProbeMelee[Self, Twin] is not { } armored) return false;

        float power = unarmored.RiderMean * self.Melee;
        if (ProbeMissile[Self, Unarmored] is { } shot) power = (power + shot.RiderMean * self.Aim) / 2f; // shoots about half of the match
        attack = MathF.Max(power * Balance.HitQuality * self.DamageFactor * self.Form, 1f);
        float through = MathF.Max(armored.RiderMean * (1f - armored.HorseShare) * Balance.HitQuality, 1f);
        defence = self.MaxHealth * MathF.Max(unarmored.RiderMean * Balance.HitQuality, 1f) / through;
        return true;
    }
}
