using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Simulation;
using HarmonyLib;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;

namespace FixedSimulations.Patches;

// FS-FEATURE: HP memory: troops keep their damage for the whole battle and go down at their mission max HP | gate: always | Prefix: rewrites the damage argument so vanilla's down test uses HP memory
// D8 (Docs/SIM_MODEL.md): vanilla downs a troop with chance damage ÷ max HP per strike, which pins damage per down at max HP
// (F24: SIM 98–103, REAL 148–220). Non-heroes accumulate damage; heroes keep vanilla's hit points. AI battles rebuild troop
// descriptors every sim session, so survivors' damage is carried by (party, troop) into the next session.
[HarmonyPatch]
internal static class SimulationHealthPatches
{
    // The strike's real damage, before DamagePrefix rewrites the argument; read by the hit-ledger postfix.
    internal static int StrikeDamage;

    // Prefix, not Postfix: the down decision is made inside the original. With the argument set to max HP (down) or 0
    // (stays up), vanilla's own test RandomInt(max HP) < damage gives the HP-memory result; survival chance, casualty
    // bookkeeping and observers stay vanilla.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MapEventSide), "ApplySimulationDamageToSelectedTroop")]
    private static void DamagePrefix(MapEventSide __instance, ref int damage,
        CharacterObject? ____selectedSimulationTroop, UniqueTroopDescriptor ____selectedSimulationTroopDescriptor)
    {
        if (SimulationPhasePatches.StrikeBlocked) damage = 0; // blocked missile: no damage even after Mettle's floor of 1
        StrikeDamage = damage;
        if (damage <= 0 || __instance is null || ____selectedSimulationTroop is null || ____selectedSimulationTroop.IsHero) return;
        SimulationHealth health = HealthOf(__instance);
        health.Taken.TryGetValue(____selectedSimulationTroopDescriptor, out int taken);
        taken += damage;
        int maxHp = MaxHpOf(__instance, ____selectedSimulationTroop, __instance.GetAllocatedTroopParty(____selectedSimulationTroopDescriptor));
        if (taken >= maxHp)
        {
            health.Taken.Remove(____selectedSimulationTroopDescriptor);
            // Vanilla's test rolls against the base max HP, and a learned max HP can be lower: at least the base makes it a sure down.
            damage = System.Math.Max(maxHp, ____selectedSimulationTroop.MaxHitPoints());
            return;
        }
        health.Taken[____selectedSimulationTroopDescriptor] = taken;
        damage = 0;
    }

    // Prefix: EndSimulation clears the allocations of AI sessions, so survivors' damage is read before it runs.
    // A repeated call finds the allocations already cleared and keeps what the first call carried.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MapEventSide), nameof(MapEventSide.EndSimulation))]
    private static void EndSessionPrefix(MapEventSide __instance, Dictionary<UniqueTroopDescriptor, MapEventParty>? ____allocatedTroops)
    {
        if (__instance is null || ____allocatedTroops is not { Count: > 0 } || !Globals.Health.TryGetValue(__instance, out SimulationHealth? health)) return;
        health.Carried.Clear();
        foreach (KeyValuePair<UniqueTroopDescriptor, int> entry in health.Taken)
        {
            if (!____allocatedTroops.TryGetValue(entry.Key, out MapEventParty? party) || party.GetTroopState(entry.Key) != RosterTroopState.Active) continue;
            (PartyBase, CharacterObject) key = (party.Party, party.GetTroop(entry.Key));
            if (!health.Carried.TryGetValue(key, out List<int>? stored))
            {
                stored = [];
                health.Carried[key] = stored;
            }
            stored.Add(entry.Value);
        }
    }

    // Low priority: runs after the troop cap has benched the reserve, so carried damage goes to engaged troops first.
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Low)]
    [HarmonyPatch(typeof(MapEventSide), nameof(MapEventSide.MakeReadyForSimulation))]
    private static void NewSessionPostfix(MapEventSide __instance, List<UniqueTroopDescriptor>? ____simulationTroopList)
    {
        if (__instance is null || !Globals.Health.TryGetValue(__instance, out SimulationHealth? health) || health.Carried.Count == 0) return;
        if (!KeptAllocations(__instance, health.Taken))
        {
            health.Taken.Clear();
            if (____simulationTroopList is not null) Hand(__instance, health, ____simulationTroopList);
            if (Globals.Reserves.TryGetValue(__instance, out SimulationReserve? reserve)) Hand(__instance, health, reserve.Troops);
        }
        health.Carried.Clear();
    }

    // A side with a troop-limited party keeps its allocations, and their damage, between sessions. Descriptors come from a
    // global seed counter (Game.NextUniqueTroopSeed), so a rebuilt session never reuses an old one.
    private static bool KeptAllocations(MapEventSide side, Dictionary<UniqueTroopDescriptor, int> taken)
    {
        Dictionary<UniqueTroopDescriptor, int>.KeyCollection.Enumerator keys = taken.Keys.GetEnumerator();
        return keys.MoveNext() && side.GetAllocatedTroop(keys.Current) is not null;
    }

    private static void Hand(MapEventSide side, SimulationHealth health, List<UniqueTroopDescriptor> troops)
    {
        for (int i = 0; i < troops.Count && health.Carried.Count > 0; i++)
        {
            UniqueTroopDescriptor descriptor = troops[i];
            CharacterObject? troop = side.GetAllocatedTroop(descriptor);
            PartyBase? party = side.GetAllocatedTroopParty(descriptor);
            if (troop is null || party is null || !health.Carried.TryGetValue((party, troop), out List<int>? stored)) continue;
            health.Taken[descriptor] = stored[stored.Count - 1];
            stored.RemoveAt(stored.Count - 1);
            if (stored.Count == 0) health.Carried.Remove((party, troop));
        }
    }

    // Mission max HP × the learned factor, cached per side for the battle (the party leader's perks don't change mid-battle).
    internal static int MaxHpOf(MapEventSide side, CharacterObject troop, PartyBase? party)
    {
        if (party is null || troop.IsHero) return troop.MaxHitPoints();
        SimulationHealth health = HealthOf(side);
        (PartyBase, CharacterObject) key = (party, troop);
        if (health.MaxHp.TryGetValue(key, out int maxHp)) return maxHp;
        maxHp = System.Math.Max((int)(MissionMaxHitPoints(troop, party.MobileParty, side.MapEvent?.IsSiegeAssault ?? false) * BattleLearning.TroopHealth), 1);
        health.MaxHp[key] = maxHp;
        return maxHp;
    }

    private static SimulationHealth HealthOf(MapEventSide side)
    {
        if (Globals.Health.TryGetValue(side, out SimulationHealth? health)) return health;
        health = new SimulationHealth();
        Globals.Health[side] = health;
        return health;
    }

    // D9: a troop's max HP in missions is its own plus its party leader's hit-point perks, the list
    // SandboxAgentStatCalculateModel.GetEffectiveMaxHealth applies to non-hero agents (vanilla 1.5.7; re-verify on updates).
    internal static int MissionMaxHitPoints(CharacterObject troop, MobileParty? party, bool siegeAssault)
    {
        CharacterObject? leader = party?.LeaderHero?.CharacterObject;
        if (party is null || leader is null) return troop.MaxHitPoints();
        ExplainedNumber hp = new(troop.MaxHitPoints());
        BattleEnvironment environment = party.CurrentBattleEnvironment; // perks that work only on land or at sea
        PerkHelper.AddPerkBonusForParty(DefaultPerks.TwoHanded.ThickHides, party, false, ref hp, environment);
        PerkHelper.AddPerkBonusForParty(DefaultPerks.Polearm.HardyFrontline, party, true, ref hp, environment);
        if (troop.IsRanged) PerkHelper.AddPerkBonusForParty(DefaultPerks.Crossbow.PickedShots, party, false, ref hp, environment);
        if (!troop.IsMounted || siegeAssault) // on foot; siege assaults have no horses
        {
            PerkHelper.AddPerkBonusForParty(DefaultPerks.Athletics.WellBuilt, party, false, ref hp, environment);
            PerkHelper.AddPerkBonusForParty(DefaultPerks.Polearm.HardKnock, party, false, ref hp, environment);
            if (troop.IsInfantry) PerkHelper.AddPerkBonusForParty(DefaultPerks.OneHanded.UnwaveringDefense, party, false, ref hp, environment);
        }
        PerkHelper.AddEpicPerkBonusForCharacter(DefaultPerks.Medicine.MinisterOfHealth, leader, DefaultSkills.Medicine, true, ref hp,
            Campaign.Current.Models.CharacterDevelopmentModel.MaxSkillRequiredForEpicPerkBonus, -1, environment);
        // Perk Fixes' GetEffectiveMaxHealth postfix swaps the leader's Minister of Health for the surgeon's (0 without it).
        return (int)(hp.ResultNumber + PerkFixesBridge.HealthDelta(party, party.LeaderHero));
    }
}
