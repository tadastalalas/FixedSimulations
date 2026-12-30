using System;
using System.Reflection;
using FixedSimulations.Diagnostics;
using TaleWorlds.CampaignSystem;

namespace FixedSimulations.Compat;

// FS-FEATURE: Damage of heroes from their attributes, as with the mod Skill Mastery Redux | gate: that mod loaded and its options on
// Asked once per hero, opponent and battle (SideLeaders.Factors), so the slow call does not matter.
internal static class SkillMasteryBridge
{
    private const string ModuleId = "SkillMasteryRedux";
    private const string RulesType = "SkillMasteryRedux.Core.AttributeBonusRules";
    private const string BonusType = "SkillMasteryRedux.Core.AttributeBonus";
    private static bool _resolved;
    private static MethodInfo? _value;
    private static object? _meleeDamage;
    private static object? _rangedDamage;

    // 0.15 = 15 % more damage. The mod raises the blow before armor, here the hit after it: a little less than in a real battle.
    internal static float DamageBonus(Hero hero, bool missile)
    {
        Resolve();
        if (_value is null) return 0f;
        try // mod-interop boundary: another mod's code must not break the simulation
        {
            return _value.Invoke(null, [missile ? _rangedDamage : _meleeDamage, hero]) is float value && value > 0f ? value : 0f;
        }
        catch (TargetInvocationException e)
        {
            _value = null;
            FsLog.Warn($"Skill Mastery Redux: its damage bonus failed and is not used. {e.InnerException?.GetType().Name}: {e.InnerException?.Message}");
            return 0f;
        }
    }

    private static void Resolve()
    {
        if (_resolved) return;
        _resolved = true;
        Type? rules = OptionalMod.FindType(ModuleId, RulesType);
        if (rules is null || OptionalMod.FindType(ModuleId, BonusType) is not { IsEnum: true } bonus) return;
        if (!Enum.IsDefined(bonus, "MeleeDamage") || !Enum.IsDefined(bonus, "RangedDamage"))
        {
            FsLog.Warn("Skill Mastery Redux: its damage bonuses were not found and are not used.");
            return;
        }
        _meleeDamage = Enum.Parse(bonus, "MeleeDamage");
        _rangedDamage = Enum.Parse(bonus, "RangedDamage");
        MethodInfo? value = OptionalMod.FindMethod(rules, "Value", bonus, typeof(Hero));
        if (value is { IsStatic: true } && value.ReturnType == typeof(float)) _value = value;
    }
}
