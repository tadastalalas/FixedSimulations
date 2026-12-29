using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;

namespace FixedSimulations;

internal static class Globals
{
    internal const string HarmonyId = "FixedSimulations";

    // Benched troops per map event side. Cleared on session end / battle finish.
    internal static readonly Dictionary<MapEventSide, SimulationReserve> Reserves = new();
    
    // Per-side simulated battle morale. Lives for the whole map event (across AI sim sessions); cleared on FinishBattle.
    internal static readonly Dictionary<MapEventSide, SimulationMorale> Morale = new();
    
    // Per-side HP memory (D8): damage taken by non-hero troops. Lives for the whole map event (carried across AI sim sessions); cleared on FinishBattle.
    internal static readonly Dictionary<MapEventSide, SimulationHealth> Health = new();

    // True while sampling vanilla GetSideMorale for state init, so our override postfix steps aside.
    internal static bool BypassMoraleOverride;
    
    // MapEvent.BattleObserver is internal; cached open delegate keeps hot paths reflection-free.
    internal static readonly Func<MapEvent, IBattleObserver?> GetBattleObserver =
        HarmonyLib.AccessTools.MethodDelegate<Func<MapEvent, IBattleObserver?>>(
            HarmonyLib.AccessTools.PropertyGetter(typeof(MapEvent), "BattleObserver"));
    
    // Per-event battle phase state (approach/contact/melee, ammo pools, class tallies).
    internal static readonly Dictionary<MapEvent, PhaseState> Phases = new();
    
    // Victim side while siege artillery applies damage outside strike context; lets the wound postfix count it.
    internal static MapEventSide? ArtilleryVictim;

    // Engaged-troop list is private; cached FieldRef keeps per-round recounts reflection-free.
    internal static readonly HarmonyLib.AccessTools.FieldRef<MapEventSide, List<UniqueTroopDescriptor>> SimulationTroopList =
        HarmonyLib.AccessTools.FieldRefAccess<MapEventSide, List<UniqueTroopDescriptor>>("_simulationTroopList");
    
    internal delegate bool SimDamageDelegate(MapEventSide side, int damage, DamageTypes damageType, PartyBase strikerParty);

    // ApplySimulationDamageToSelectedTroop is internal; artillery kills route through it so
    // hero survival, observer notifications and morale shock stay consistent.
    internal static readonly SimDamageDelegate ApplySimulationDamage =
        HarmonyLib.AccessTools.MethodDelegate<SimDamageDelegate>(
            HarmonyLib.AccessTools.Method(typeof(MapEventSide), "ApplySimulationDamageToSelectedTroop"));
    
    private static bool? _rbmLoaded;

    internal static bool IsRbmLoaded
    {
        get
        {
            if (_rbmLoaded is null)
            {
                _rbmLoaded = false;
                System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    if (string.Equals(assemblies[i].GetName().Name, "RBM", StringComparison.OrdinalIgnoreCase))
                    {
                        _rbmLoaded = true;
                        break;
                    }
                }
            }
            return _rbmLoaded.Value;
        }
    }
}

internal sealed class SimulationReserve
{
    internal int CapShare;
    // Ordered worst-to-best: pop from the end to reinforce highest-priority troops first.
    internal readonly List<UniqueTroopDescriptor> Troops = [];
}

internal sealed class SimulationMorale
{
    internal float Base;
    internal float Current;
}

internal sealed class SimulationHealth
{
    // Damage taken per allocated troop; removed when the troop goes down.
    internal readonly Dictionary<UniqueTroopDescriptor, int> Taken = new(256);
    // AI battles rebuild troop descriptors each sim session: survivors' damage by (party, troop) until the next session hands it out.
    internal readonly Dictionary<(PartyBase Party, CharacterObject Troop), List<int>> Carried = new();
    // Mission max HP per (party, troop), cached for the battle (D9).
    internal readonly Dictionary<(PartyBase Party, CharacterObject Troop), int> MaxHp = new();
}