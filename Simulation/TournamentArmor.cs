using System;
using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace FixedSimulations.Simulation;

// What the fighters of a simulated tournament wear: their own battle armor, as DefaultTournamentModel.GetParticipantArmor gives it in a
// tournament, or with Balanced Tournament Armor the armor of a soldier of the town's (or their own) culture.
internal static class TournamentArmor
{
    private static readonly Dictionary<BasicCultureObject, List<Equipment>> Shared = new();
    private static bool _isShared, _ownCulture;
    private static int _tier;

    internal static bool IsShared => _isShared;

    // Once per tournament, before the first ArmorOf.
    internal static void Prepare()
    {
        Shared.Clear();
        _isShared = BalancedTournamentArmorBridge.TryRead(out _tier, out _ownCulture);
    }

    internal static void Clear() => Shared.Clear();

    internal static Equipment ArmorOf(CharacterObject fighter, CultureObject town)
    {
        if (_isShared)
        {
            List<Equipment> sets = SharedSets(_ownCulture ? fighter.Culture : town);
            if (sets.Count > 0) return sets[MBRandom.RandomInt(sets.Count)];
        }
        return fighter.RandomBattleEquipment ?? fighter.Equipment;
    }

    // BalancedTournamentArmorModel.GetParticipantArmor (1.2.1), drawn once per tournament instead of once per fighter.
    private static List<Equipment> SharedSets(CultureObject culture)
    {
        if (Shared.TryGetValue(culture, out List<Equipment>? sets)) return sets;
        sets = [];
        float weakest = float.MaxValue;
        foreach (CharacterObject soldier in CharacterObject.All)
        {
            if (soldier.Culture != culture || soldier.Tier != _tier || !soldier.IsSoldier || soldier.HiddenInEncyclopedia || soldier.IsFemale
                || soldier.StringId.IndexOf("tutorial", StringComparison.Ordinal) >= 0 || soldier.StringId.IndexOf("conspiracy", StringComparison.Ordinal) >= 0
                || soldier.RandomBattleEquipment is not { } set) continue;
            sets.Add(set);
            weakest = Math.Min(weakest, ArmorSum(set));
        }
        for (int i = sets.Count - 1; i >= 0; i--)
            if (ArmorSum(sets[i]) >= weakest * Balance.SharedArmorMaxRatio) sets.RemoveAt(i);
        Shared[culture] = sets;
        return sets;
    }

    private static float ArmorSum(Equipment e) => e.GetHeadArmorSum() + e.GetHumanBodyArmorSum() + e.GetLegArmorSum() + e.GetArmArmorSum();
}
