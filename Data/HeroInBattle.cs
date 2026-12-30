using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;

namespace FixedSimulations.Data;

// A hero among the engaged troops of a side.
internal readonly struct HeroInBattle(CharacterObject character, PartyBase? party, FormationKind formation, float score)
{
    internal readonly CharacterObject Character = character;
    internal readonly PartyBase? Party = party;
    internal readonly FormationKind Formation = formation;
    internal readonly float Score = score; // rank among the candidates for a captain
}
