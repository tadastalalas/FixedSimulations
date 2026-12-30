using FixedSimulations.Core;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Naval;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace FixedSimulations.Models;

// FS-FEATURE: Same chance to be wounded instead of killed in every simulated battle | gate: always | Wrapper: the game gives battles with the player 30 % and all others 10 %
internal class FsCombatSimulationModel : CombatSimulationModel
{
    public override ExplainedNumber SimulateHit(CharacterObject strikerTroop, CharacterObject struckTroop, PartyBase strikerParty, PartyBase struckParty, float strikerAdvantage, MapEvent battle, BattleEnvironment battleEnvironment, float strikerSideMorale, float struckSideMorale) =>
        BaseModel.SimulateHit(strikerTroop, struckTroop, strikerParty, struckParty, strikerAdvantage, battle, battleEnvironment, strikerSideMorale, struckSideMorale);

    public override ExplainedNumber SimulateHit(Ship strikerShip, Ship struckShip, PartyBase strikerParty, PartyBase struckParty, SiegeEngineType siegeEngine, float strikerAdvantage, MapEvent battle, out int troopCasualties) =>
        BaseModel.SimulateHit(strikerShip, struckShip, strikerParty, struckParty, siegeEngine, strikerAdvantage, battle, out troopCasualties);

    public override (int defenderRounds, int attackerRounds) GetSimulationTicksForBattleRound(MapEvent mapEvent) =>
        BaseModel.GetSimulationTicksForBattleRound(mapEvent);

    public override int GetNumberOfEquipmentsBuilt(Settlement settlement) =>
        BaseModel.GetNumberOfEquipmentsBuilt(settlement);

    public override float GetMaximumSiegeEquipmentProgress(Settlement settlement) =>
        BaseModel.GetMaximumSiegeEquipmentProgress(settlement);

    public override float GetSettlementAdvantage(Settlement settlement) =>
        BaseModel.GetSettlementAdvantage(settlement);

    public override void GetBattleAdvantage(MapEvent mapEvent, out ExplainedNumber defenderAdvantage, out ExplainedNumber attackerAdvantage) =>
        BaseModel.GetBattleAdvantage(mapEvent, out defenderAdvantage, out attackerAdvantage);

    public override float GetShipSiegeEngineHitChance(Ship ship, SiegeEngineType siegeEngineType, BattleSideEnum shipSide) =>
        BaseModel.GetShipSiegeEngineHitChance(ship, siegeEngineType, shipSide);

    public override int GetPursuitRoundCount(MapEvent mapEvent) =>
        BaseModel.GetPursuitRoundCount(mapEvent);

    // A blunt hit never kills. Only MapEvent.SimulateSingleTroopHit asks for this.
    public override float GetBluntDamageChance(CharacterObject strikerTroop, CharacterObject strikedTroop, PartyBase strikerParty, PartyBase strikedParty, MapEvent mapEvent) =>
        Balance.SimulatedWoundChance;

    public override CampaignTime GetSimulationTickInterval(MapEvent mapEvent) =>
        BaseModel.GetSimulationTickInterval(mapEvent);

    public override int GetParticipatingTroopCount(MapEventSide mapEventSide) =>
        BaseModel.GetParticipatingTroopCount(mapEventSide);

    public override float GetShipCombatImportance(Ship ship) =>
        BaseModel.GetShipCombatImportance(ship);

    public override float GetShipCombatScore(Ship ship) =>
        BaseModel.GetShipCombatScore(ship);
}
