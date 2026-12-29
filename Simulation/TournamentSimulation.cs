using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations.Simulation;

// Heats of 4 (top 2 advance) down to a final duel. Each heat draws a weapon set; a fighter's weight is
// (rate he KOs the field) / (rate the field KOs him), hits resolved through armor and health.
internal static class TournamentSimulation
{
    private enum WeaponSet { OneHanded, TwoHanded, Polearm, Mounted }

    private struct Fighter
    {
        internal CharacterObject Character;
        internal float OneHanded, TwoHanded, Polearm, Athletics, Riding;
        internal float Hp, Through, PerkMult;
    }

    private static List<Fighter> _pool = [];
    private static List<Fighter> _next = [];
    private static readonly float[] _comp = new float[Balance.TournamentHeatSize];
    private static readonly float[] _dmg = new float[Balance.TournamentHeatSize];
    private static readonly float[] _weight = new float[Balance.TournamentHeatSize];

    internal static CharacterObject? Simulate(MBList<CharacterObject> participants)
    {
        float exp = ModSettings.TournamentDecisiveness;
        float troopMul = ModSettings.TournamentTroopStrength * Balance.PercentToShare;

        _pool.Clear();
        for (int i = 0; i < participants.Count; i++)
            if (participants[i] is CharacterObject c) _pool.Add(Build(c, troopMul));
        if (_pool.Count == 0) return null;
        Shuffle(_pool);

        while (_pool.Count > 1)
        {
            _next.Clear();
            for (int start = 0; start < _pool.Count; start += Balance.TournamentHeatSize)
            {
                int size = MathF.Min(Balance.TournamentHeatSize, _pool.Count - start);
                RunHeat(start, size, size <= 2 ? 1 : size / 2, exp);
            }
            (_pool, _next) = (_next, _pool);
        }
        return _pool[0].Character;
    }

    private static Fighter Build(CharacterObject c, float troopMul) => new()
    {
        Character = c,
        OneHanded = c.GetSkillValue(DefaultSkills.OneHanded),
        TwoHanded = c.GetSkillValue(DefaultSkills.TwoHanded),
        Polearm = c.GetSkillValue(DefaultSkills.Polearm),
        Athletics = c.GetSkillValue(DefaultSkills.Athletics),
        Riding = c.GetSkillValue(DefaultSkills.Riding),
        Hp = MathF.Max(c.MaxHitPoints(), 1),
        Through = TournamentArmor.BluntThrough(c),
        PerkMult = c.IsHero ? 1f : troopMul,
    };

    private static void RunHeat(int start, int size, int advance, float exp)
    {
        WeaponSet set = DrawSet();
        for (int i = 0; i < size; i++)
        {
            Fighter f = _pool[start + i];
            float weapon = set switch
            {
                WeaponSet.OneHanded => f.OneHanded,
                WeaponSet.TwoHanded => f.TwoHanded,
                WeaponSet.Polearm => f.Polearm,
                _ => Balance.MountedPolearmShare * f.Polearm + Balance.MountedOneHandedShare * f.OneHanded,
            };
            float footwork = set == WeaponSet.Mounted ? f.Riding : f.Athletics;
            _comp[i] = MathF.Max((weapon + Balance.FootworkShare * footwork) / Balance.TournamentSkillCap, Balance.MinCompetence); // block/parry/timing
            _dmg[i] = SkillDamage(set, weapon) * f.PerkMult;          // swing speed/damage
        }

        float total = 0f;
        for (int i = 0; i < size; i++)
        {
            Fighter me = _pool[start + i];
            float dealt = 0f, taken = 0f;
            for (int j = 0; j < size; j++)
            {
                if (j == i) continue;
                Fighter foe = _pool[start + j];
                float land = _comp[i] / (_comp[i] + _comp[j]);
                dealt += land * _dmg[i] * foe.Through / foe.Hp;
                taken += (1f - land) * _dmg[j] * me.Through / me.Hp;
            }
            total += _weight[i] = MathF.Pow(dealt / MathF.Max(taken, Balance.MinDamageTaken), exp);
        }

        for (int k = 0; k < advance; k++)
        {
            float roll = MBRandom.RandomFloat * total;
            int pick = 0;
            for (int i = 0; i < size; i++)
            {
                if (_weight[i] <= 0f) continue;
                pick = i;
                roll -= _weight[i];
                if (roll <= 0f) break;
            }
            _next.Add(_pool[start + pick]);
            total -= _weight[pick];
            _weight[pick] = 0f;
        }
    }

    private static WeaponSet DrawSet()
    {
        float r = MBRandom.RandomFloat;
        return r < Balance.OneHandedDraw ? WeaponSet.OneHanded : r < Balance.TwoHandedDraw ? WeaponSet.TwoHanded : r < Balance.PolearmDraw ? WeaponSet.Polearm : WeaponSet.Mounted;
    }

    private static void Shuffle(List<Fighter> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = MBRandom.RandomInt(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private static string TypeName(WeaponSet set) => set switch
    {
        WeaponSet.OneHanded => "Mace",
        WeaponSet.TwoHanded => "TwoHandedMace",
        WeaponSet.Polearm => "TwoHandedPolearm",
        _ => "OneHandedPolearm",
    };

    // Skill → per-hit damage, normalised to 1.0 at RefSkill. Uses the active mod's own skill curve.
    private static float SkillDamage(WeaponSet set, float skill)
    {
        if (RcmBridge.IsActive)
            return RcmBridge.SkillScalingOn ? RcmSkill(skill) / RcmSkill(Balance.PracticeSkill) : Linear(skill);
        if (!RbmBridge.IsCombatActive) return Linear(skill);
        string type = TypeName(set);
        float at = RbmBridge.SkillMagnitude(Balance.PracticeMagnitude, type, DamageTypes.Blunt, (int)skill, StrikeType.Swing, Balance.PracticeWeight);
        float reference = RbmBridge.SkillMagnitude(Balance.PracticeMagnitude, type, DamageTypes.Blunt, Balance.PracticeSkill, StrikeType.Swing, Balance.PracticeWeight);
        return reference > 0f ? at / reference : 1f;
    }

    private static float Linear(float skill) => Balance.UnskilledDamage + Balance.SkilledDamageGain * skill / Balance.TournamentSkillCap;

    private static float RcmSkill(float skill) =>
        RcmBridge.MinSkillMult + (RcmBridge.MaxSkillMult - RcmBridge.MinSkillMult) * MBMath.ClampFloat(skill / RcmBridge.SkillReference, 0f, 1f);
}
