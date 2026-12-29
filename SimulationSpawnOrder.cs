using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;

namespace FixedSimulations;

internal static class SimulationSpawnOrder
{
    private static bool _resolved;
    private static PropertyInfo? _instanceProp;
    private static PropertyInfo? _enabledProp;
    private static PropertyInfo? _aiModeProp;
    private static PropertyInfo? _selectedValueProp;

    // Mirrors mission spawn order: priority heroes, priority troops, heroes, then troops
    // by prioritization mode. Engaged troops are taken from the front, benched from the back.
    internal static void Sort(List<UniqueTroopDescriptor> simulationTroops,
        Dictionary<UniqueTroopDescriptor, MapEventParty> allocatedTroops,
        FlattenedTroopRoster? priorTroops)
    {
        UnitSpawnPrioritizations playerMode = Game.Current?.UnitSpawnPrioritization ?? UnitSpawnPrioritizations.HighLevel;
        UnitSpawnPrioritizations aiMode = GetAiPrioritization(playerMode);

        Dictionary<CharacterObject, int>? priorityCounts = null;
        if (priorTroops is not null)
        {
            priorityCounts = new Dictionary<CharacterObject, int>();
            foreach (FlattenedTroopRosterElement element in priorTroops)
            {
                priorityCounts.TryGetValue(element.Troop, out int already);
                priorityCounts[element.Troop] = already + 1;
            }
        }

        int count = simulationTroops.Count;
        (int bucket, int modeKey, int party, int index, UniqueTroopDescriptor descriptor)[] keyed =
            new (int, int, int, int, UniqueTroopDescriptor)[count];
        float[] rank = new float[count];
        Dictionary<MapEventParty, int> partyIds = [];
        List<int[]> classCounters = [];
        List<int> plainCounts = [];
        List<UnitSpawnPrioritizations> partyModes = [];
        int[] formationOf = new int[count];
        bool anyHomogeneous = false;

        for (int i = 0; i < count; i++)
        {
            UniqueTroopDescriptor descriptor = simulationTroops[i];
            CharacterObject? troop = allocatedTroops.TryGetValue(descriptor, out MapEventParty? party)
                ? party.GetTroop(descriptor)
                : null;
            if (troop is null)
            {
                keyed[i] = (3, 0, int.MaxValue, i, descriptor);
                continue;
            }
            bool isPriority = false;
            if (priorityCounts is not null && priorityCounts.TryGetValue(troop, out int remaining) && remaining > 0)
            {
                priorityCounts[troop] = remaining - 1;
                isPriority = true;
            }
            int bucket = isPriority ? (troop.IsHero ? 0 : 1) : (troop.IsHero ? 2 : 3);
            if (!partyIds.TryGetValue(party!, out int partyId))
            {
                partyIds[party] = partyId = partyIds.Count;
                classCounters.Add(new int[16]);
                plainCounts.Add(0);
                partyModes.Add(party.Party == PartyBase.MainParty ? playerMode : aiMode);
            }
            UnitSpawnPrioritizations mode = partyModes[partyId];
            int formation = (int)troop.GetFormationClass() & 15;
            formationOf[i] = formation;
            int modeKey = mode switch
            {
                UnitSpawnPrioritizations.HighLevel => -troop.Level,
                UnitSpawnPrioritizations.LowLevel => troop.Level,
                UnitSpawnPrioritizations.Homogeneous => classCounters[partyId][formation]++,
                _ => i,
            };
            if (bucket == 3) plainCounts[partyId]++;
            anyHomogeneous |= mode == UnitSpawnPrioritizations.Homogeneous;
            keyed[i] = (bucket, modeKey, partyId, i, descriptor);
        }

        // Vanilla Homogeneous: key * list.Count / array[formationClass] — each class's counter is scaled to
        // the party size so classes interleave at roster share, not one-for-one (REAL atk archers 98/520).
        if (anyHomogeneous)
            for (int i = 0; i < count; i++)
            {
                int p = keyed[i].party;
                if (keyed[i].bucket != 3 || p == int.MaxValue || partyModes[p] != UnitSpawnPrioritizations.Homogeneous) continue;
                keyed[i].modeKey = keyed[i].modeKey * plainCounts[p] / classCounters[p][formationOf[i]];
            }

        // Vanilla mission order (DefaultTroopSupplierProbabilityModel + MapEventSide.MakeReady): each party
        // ranks its own men, the side list sorts by normalized in-party rank, so every party fields its
        // top share instead of the side's global elites.
        Array.Sort(keyed, (a, b) => a.party != b.party ? a.party.CompareTo(b.party)
            : a.bucket != b.bucket ? a.bucket - b.bucket
            : a.modeKey != b.modeKey ? a.modeKey - b.modeKey : b.index - a.index); // vanilla: stable OrderBy then descending sort ⇒ later roster entry wins ties
        for (int start = 0; start < count;)
        {
            int end = start + 1;
            while (end < count && keyed[end].party == keyed[start].party && keyed[end].bucket == keyed[start].bucket) end++;
            for (int i = start; i < end; i++) rank[keyed[i].index] = (float)(i - start + 1) / (end - start);
            start = end;
        }
        Array.Sort(keyed, (a, b) => a.bucket != b.bucket ? a.bucket - b.bucket
            : rank[a.index] != rank[b.index] ? rank[a.index].CompareTo(rank[b.index]) : b.index - a.index);
        for (int i = 0; i < count; i++)
            simulationTroops[i] = keyed[i].descriptor;
    }

    private static UnitSpawnPrioritizations GetAiPrioritization(UnitSpawnPrioritizations fallback)
    {
        ResolveExternalMod();
        object? settings = _instanceProp?.GetValue(null);
        if (settings is null || _enabledProp?.GetValue(settings) is not true)
            return fallback;
        object? dropdown = _aiModeProp?.GetValue(settings);
        string? selected = dropdown is null ? null : _selectedValueProp?.GetValue(dropdown) as string;
        return selected switch
        {
            "Default" => UnitSpawnPrioritizations.Default,
            "Low Level" => UnitSpawnPrioritizations.LowLevel,
            "Homogeneous" => UnitSpawnPrioritizations.Homogeneous,
            _ => UnitSpawnPrioritizations.HighLevel,
        };
    }

    private static void ResolveExternalMod()
    {
        if (_resolved) return;
        _resolved = true;
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            string? name = assemblies[i].GetName().Name;
            if (name is null || name.IndexOf("UnitSpawnPrioritization", StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            foreach (Type type in AccessTools.GetTypesFromAssembly(assemblies[i]))
            {
                if (type.Name != "MCMSettings") continue;
                _instanceProp = type.GetProperty("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                _enabledProp = type.GetProperty("EnableAISpawnPrioritization");
                _aiModeProp = type.GetProperty("AIMode");
                _selectedValueProp = _aiModeProp?.PropertyType.GetProperty("SelectedValue");
                return;
            }
        }
    }
}