using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;

namespace FixedSimulations;

// FS-FEATURE: SIM max HP includes Perk Fixes and Rebalance's surgeon Minister of Health | gate: Minister of Health in the surgeon role (Perk Fixes loaded)
// Its MinisterOfHealthSurgeonHitpointsPatch (GetEffectiveMaxHealth postfix) adds SurgeonBonus − Bonus(leader) to non-hero
// troops; we call those two methods. Re-verify names on Perk Fixes updates.
internal static class PerkFixesBridge
{
    private const string PatchType = "PerkFixesAndRebalance.MinisterOfHealthSurgeonHitpointsPatch";
    private static bool _resolved;
    private static Func<MobileParty, PerkObject, int>? _surgeonBonus;
    private static Func<bool, int, PerkObject, int>? _bonus;

    // HP the mission adds on top of vanilla's formula for a non-hero troop of this party; 0 without Perk Fixes.
    internal static int HealthDelta(MobileParty party, Hero leader)
    {
        PerkObject? perk = DefaultPerks.Medicine.MinisterOfHealth;
        if (perk is null || perk.PrimaryRole != PartyRole.Surgeon || !Resolve()) return 0;
        return _surgeonBonus!(party, perk) - _bonus!(leader.GetPerkValue(perk), leader.GetSkillValue(DefaultSkills.Medicine), perk);
    }

    private static bool Resolve()
    {
        if (_resolved) return _surgeonBonus is not null;
        _resolved = true;
        Type? type = AccessTools.TypeByName(PatchType);
        MethodInfo? surgeon = type is null ? null : AccessTools.Method(type, "SurgeonBonus", [typeof(MobileParty), typeof(PerkObject)]);
        MethodInfo? bonus = type is null ? null : AccessTools.Method(type, "Bonus", [typeof(bool), typeof(int), typeof(PerkObject)]);
        try // mod-interop boundary: a changed signature must not break the simulation
        {
            if (surgeon is not null && bonus is not null)
            {
                _bonus = AccessTools.MethodDelegate<Func<bool, int, PerkObject, int>>(bonus);
                _surgeonBonus = AccessTools.MethodDelegate<Func<MobileParty, PerkObject, int>>(surgeon);
            }
        }
        catch (ArgumentException)
        {
            _bonus = null;
            _surgeonBonus = null;
        }
        DebugLog.Always(_surgeonBonus is null
            ? "Perk Fixes: Minister of Health is a surgeon perk but its HP patch was not found; SIM max HP keeps the leader's bonus."
            : "Perk Fixes: SIM max HP uses the surgeon's Minister of Health, as its mission patch does.");
        return _surgeonBonus is not null;
    }
}