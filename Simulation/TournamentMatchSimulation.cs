using System.Collections.Generic;
using FixedSimulations.Core;
using FixedSimulations.Data;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations.Simulation;

// One match: every turn each fighter shoots at or strikes a random enemy. Half of the teams go on, with their fallen, as in the game.
internal static class TournamentMatchSimulation
{
    // Adds the fighters of the teams that go on to winners. False: no damage model could be used.
    internal static bool Fight(List<TournamentFighter> fighters, int teams, List<TournamentFighter> winners)
    {
        ZoneTable?[,] melee = new ZoneTable?[fighters.Count, fighters.Count], missile = new ZoneTable?[fighters.Count, fighters.Count];
        if (!TournamentHits.BuildTables(fighters, melee, missile)) return false;

        int standing = teams, goal = teams / 2;
        for (int turn = 0; turn < Balance.TournamentMaxTurns && standing > goal; turn++)
        {
            bool approach = turn < Balance.TournamentApproachTurns;
            int first = MBRandom.RandomInt(fighters.Count);
            for (int k = 0; k < fighters.Count && standing > goal; k++)
            {
                int i = (first + k) % fighters.Count;
                TournamentFighter fighter = fighters[i];
                if (fighter.Health <= 0f) continue;
                int j = PickEnemy(fighters, fighter.Team);
                if (j < 0) break;
                TournamentFighter enemy = fighters[j];
                if (missile[i, j] is { } shot && fighter.Missiles > 0 && (approach || fighter.IsMounted || HasShieldWall(fighters, fighter))) Shoot(fighter, enemy, shot);
                else if (!approach && melee[i, j] is { } strike) Strike(fighter, enemy, strike);
                if (enemy.Health <= 0f && HealthLeft(fighters, enemy.Team) <= 0f) standing--;
            }
        }
        while (standing > goal)
        {
            DropWeakest(fighters, teams);
            standing--;
        }
        for (int team = 0; team < teams; team++)
        {
            if (HealthLeft(fighters, team) <= 0f) continue;
            for (int i = 0; i < fighters.Count; i++)
                if (fighters[i].Team == team) winners.Add(fighters[i]);
        }
        return true;
    }

    private static void Strike(TournamentFighter fighter, TournamentFighter enemy, ZoneTable table)
    {
        float attack = fighter.Melee * fighter.Form;
        if (MBRandom.RandomFloat * (attack + enemy.Melee * enemy.Form) < attack) Hit(fighter, enemy, table);
    }

    private static void Shoot(TournamentFighter fighter, TournamentFighter enemy, ZoneTable table)
    {
        fighter.Missiles--;
        float aim = fighter.Aim * fighter.Form;
        if (MBRandom.RandomFloat * (aim + Balance.TournamentMissileEvasion) >= aim) return;
        if (enemy.HasShield && MBRandom.RandomFloat < (enemy.IsMounted ? BattleLearning.MountedMissileBlock : BattleLearning.FootMissileBlock)) return;
        Hit(fighter, enemy, table);
    }

    private static void Hit(TournamentFighter fighter, TournamentFighter enemy, ZoneTable table)
    {
        float roll = MBRandom.RandomFloat;
        if (roll < table.HorseShare) return; // the horse takes it
        enemy.Health -= MathF.Max(table.Sample(roll) * Balance.HitQuality * fighter.DamageFactor, 1f);
    }

    // A shooter on foot keeps shooting only while somebody of his team fights hand to hand in front of him.
    private static bool HasShieldWall(List<TournamentFighter> fighters, TournamentFighter shooter)
    {
        for (int i = 0; i < fighters.Count; i++)
            if (fighters[i] != shooter && fighters[i].Team == shooter.Team && fighters[i].Health > 0f && fighters[i].Missiles <= 0) return true;
        return false;
    }

    private static int PickEnemy(List<TournamentFighter> fighters, int team)
    {
        int picked = -1, seen = 0;
        for (int i = 0; i < fighters.Count; i++)
        {
            if (fighters[i].Team == team || fighters[i].Health <= 0f) continue;
            seen++;
            if (MBRandom.RandomInt(seen) == 0) picked = i;
        }
        return picked;
    }

    private static float HealthLeft(List<TournamentFighter> fighters, int team)
    {
        float health = 0f;
        for (int i = 0; i < fighters.Count; i++)
            if (fighters[i].Team == team && fighters[i].Health > 0f) health += fighters[i].Health;
        return health;
    }

    private static void DropWeakest(List<TournamentFighter> fighters, int teams)
    {
        int weakest = -1;
        float least = float.MaxValue;
        for (int team = 0; team < teams; team++)
        {
            float health = HealthLeft(fighters, team);
            if (health <= 0f || health >= least) continue;
            least = health;
            weakest = team;
        }
        for (int i = 0; i < fighters.Count; i++)
            if (fighters[i].Team == weakest) fighters[i].Health = 0f;
    }
}
