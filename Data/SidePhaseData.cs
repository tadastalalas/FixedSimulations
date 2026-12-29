using System.Collections.Generic;
using FixedSimulations.Simulation;
using TaleWorlds.Core;

namespace FixedSimulations.Data;

// Troops and ammunition of one side in the battle phases.
internal sealed class SidePhaseData
{
    internal float ArcherStrikes;
    internal float HaStrikes;
    internal float JavStrikes;
    internal readonly int[] Counts = new int[TroopClassifier.ClassCount];
    internal readonly int[] Kills = new int[TroopClassifier.ClassCount];
    internal readonly int[] Deaths = new int[TroopClassifier.ClassCount];
    internal readonly HashSet<UniqueTroopDescriptor> ApproachingWave = [];
    internal int WaveRoundsLeft;

    internal int MissileCount => Counts[(int)TroopClass.FootArcher] + Counts[(int)TroopClass.JavelinInfantry]
        + Counts[(int)TroopClass.HorseArcher] + Counts[(int)TroopClass.JavelinCavalry];
    internal int FrontLineCount => Counts[(int)TroopClass.MeleeInfantry] + Counts[(int)TroopClass.SpearInfantry]
        + Counts[(int)TroopClass.JavelinInfantry] + Counts[(int)TroopClass.MeleeCavalry];
    internal int Total
    {
        get
        {
            int total = 0;
            for (int i = 0; i < Counts.Length; i++) total += Counts[i];
            return total;
        }
    }
}
