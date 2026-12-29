using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;

namespace FixedSimulations.Data;

// HP memory of one side in a simulated battle (D8).
internal sealed class SimulationHealth
{
    // Damage taken per allocated troop; removed when the troop goes down.
    internal readonly Dictionary<UniqueTroopDescriptor, int> Taken = new(256);
    // AI battles rebuild troop descriptors each sim session: survivors' damage by (party, troop) until the next session hands it out.
    internal readonly Dictionary<(PartyBase Party, CharacterObject Troop), List<int>> Carried = new();
    // Mission max HP per (party, troop), cached for the battle (D9).
    internal readonly Dictionary<(PartyBase Party, CharacterObject Troop), int> MaxHp = new();
}
