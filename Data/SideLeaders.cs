using System.Collections.Generic;
using TaleWorlds.CampaignSystem;

namespace FixedSimulations.Data;

// Captains and banners of one side of a simulated battle. Lives for the whole map event.
internal sealed class SideLeaders
{
    internal readonly FormationLead[] Formations = [new(), new(), new(), new()]; // FormationKind
    internal bool OnFoot;             // siege assaults, hideouts and ships: nobody rides
    internal int Parties;             // on the side when the captains were chosen
    internal bool IsAssigned;         // the captains of the start were chosen
    internal CharacterObject? General; // set while he leads his bodyguard instead of a formation

    // The next round chooses again.
    internal void Reset()
    {
        IsAssigned = false;
        General = null;
        for (int i = 0; i < Formations.Length; i++) Formations[i] = new FormationLead();
    }

    // Damage factors by captain, own troop, other troop and kind of strike. One battle only: heroes learn perks and change weapons in between.
    internal readonly Dictionary<(CharacterObject? Captain, CharacterObject Own, CharacterObject Other, StrikeKind Kind), float> Factors = new();
}
