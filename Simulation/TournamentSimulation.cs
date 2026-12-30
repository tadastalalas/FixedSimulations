using System.Collections.Generic;
using System.Text;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;
using FixedSimulations.Patches;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.TournamentGames;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations.Simulation;

// A tournament without the player, fought in the bracket the game uses with the player: every round draws the number and the size of the
// teams (TournamentBehavior.CreateTournamentTree), half of the fighters go on, the final is a duel. The limits come from the tournament,
// so tournaments made of duels only (Arena Overhaul Redux: Grand and Kingdom Tournaments) stay duels.
internal static class TournamentSimulation
{
    // Null: it could not be fought, the game's own winner stays.
    internal static CharacterObject? Simulate(MBList<CharacterObject> participants, Town town, TournamentGame? game)
    {
        CultureObject culture = town.Culture;
        TournamentArmor.Prepare();
        bool isRbm = RbmTournamentBridge.IsActive;
        if (isRbm) RbmTournamentBridge.CollectWeapons(culture);

        List<TournamentFighter> pool = new(participants.Count);
        for (int i = 0; i < participants.Count; i++)
            if (participants[i] is { } character) pool.Add(TournamentHits.NewFighter(character, TournamentArmor.ArmorOf(character, culture)));
        Shuffle(pool);

        StringBuilder? rounds = FsLog.Enabled ? new StringBuilder() : null;
        int maxTeamSize = game?.MaxTeamSize ?? Balance.TournamentTeamSizeDefault, maxTeams = game?.MaxTeamNumberPerMatch ?? Balance.TournamentTeamsPerMatchDefault;
        int fighters = pool.Count;
        bool isFirstRound = true, isFought = true;
        while (isFought && pool.Count > 1)
        {
            DrawFormat(pool.Count, maxTeamSize, maxTeams, out int teams, out int teamSize);
            rounds?.Append(rounds.Length == 0 ? "" : ",").Append(teams).Append('x').Append(teamSize);
            isFought = FightRound(pool, culture, teams, teamSize, isFirstRound, out List<TournamentFighter> next);
            pool = next;
            isFirstRound = false;
        }
        TournamentArmor.Clear();
        RbmTournamentBridge.Clear();
        CharacterObject? winner = isFought && pool.Count == 1 ? pool[0].Character : null;
        if (rounds is not null)
            FsLog.Debug($"TOURN SIM {town.Name}: fighters={fighters} model={SimulationHitRcmPatches.DamageModelName} weapons={(isRbm ? "RBM" : "blunt")} "
                + $"armor={(TournamentArmor.IsShared ? "BTA" : "own")} rounds={rounds} winner={winner?.Name?.ToString() ?? "game"} hero={winner?.IsHero ?? false}");
        return winner;
    }

    private static bool FightRound(List<TournamentFighter> pool, CultureObject culture, int teams, int teamSize, bool isFirstRound, out List<TournamentFighter> next)
    {
        next = new List<TournamentFighter>(pool.Count);
        int size = teams * teamSize, start = 0;
        List<TournamentFighter> match = new(size);
        int[] members = new int[teams];
        for (; start + size <= pool.Count; start += size)
        {
            if (TournamentGear.DrawSets(culture, teamSize) is not { } sets) return false;
            match.Clear();
            for (int team = 0; team < teams; team++) members[team] = 0;
            for (int i = 0; i < size; i++)
            {
                TournamentFighter fighter = pool[start + i];
                // As TournamentMatch.AddParticipant: the team of the last round when it has room, else the first one that has.
                int team = !isFirstRound && fighter.Team < teams && members[fighter.Team] < teamSize ? fighter.Team : 0;
                while (members[team] >= teamSize) team++;
                fighter.Team = team;
                TournamentGear.Dress(fighter, sets[members[team] % sets.Length]);
                members[team]++;
                match.Add(fighter);
            }
            if (!TournamentMatchSimulation.Fight(match, teams, next)) return false;
        }
        for (; start < pool.Count; start++) next.Add(pool[start]); // odd number of fighters: the last one rests
        return true;
    }

    private static void DrawFormat(int fighters, int maxTeamSize, int maxTeams, out int teams, out int teamSize)
    {
        teams = 2;
        teamSize = 1;
        if ((fighters & (fighters - 1)) != 0) return; // the game always has 16; any other number that cannot be halved: duels
        int bits = Bits(fighters);
        int limit = MathF.Min(MathF.Min(Balance.TournamentTeamBitsLimit, bits), maxTeams);
        int teamBits = limit > 1 ? MBRandom.RandomInt(1, limit) : 1;
        int sizeBits = MathF.Min(bits - teamBits, Bits(maxTeamSize));
        teams = 1 << teamBits;
        int roll = 1 + MBRandom.RandomInt(1 << sizeBits);
        while (teamSize < roll) teamSize <<= 1;
    }

    private static int Bits(int number)
    {
        int bits = 0;
        while (number > 1)
        {
            number >>= 1;
            bits++;
        }
        return bits;
    }

    private static void Shuffle(List<TournamentFighter> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = MBRandom.RandomInt(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
