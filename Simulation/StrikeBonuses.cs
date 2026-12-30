using System.Collections.Generic;
using FixedSimulations.Core;
using FixedSimulations.Data;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Simulation;

// Puts captains, war banners and the perks of heroes into a strike: its damage, then the morale both sides lose or win when it brings somebody down.
// As in the game, the banner is added to the perks and not multiplied.
internal static class StrikeBonuses
{
    // The strike that is being simulated; the casualty patch asks for its morale right after it.
    private static CharacterObject? _striker;
    private static CharacterObject? _struck;
    private static FormationLead? _strikerLead;
    private static FormationLead? _struckLead;
    private static StrikeKind _kind;
    private static bool _infantryMelee;

    // After every strike: artillery and routs have no captain.
    internal static void Clear()
    {
        _striker = null;
        _struck = null;
        _strikerLead = null;
        _struckLead = null;
    }

    internal static float DamageFactor(PartyBase? strikerParty, PartyBase? struckParty, CharacterObject striker, CharacterObject struck,
        bool missile, BattleEnvironment environment, float damage)
    {
        Clear();
        if (strikerParty?.MapEventSide is not { } strikerSide || struckParty?.MapEventSide is not { } struckSide) return 1f;
        if (!Globals.Leaders.TryGetValue(strikerSide, out SideLeaders? strikerLeaders) || !Globals.Leaders.TryGetValue(struckSide, out SideLeaders? struckLeaders)) return 1f;

        FormationKind strikerFormation = BattleCaptains.KindOf(striker, strikerLeaders.OnFoot);
        FormationKind struckFormation = BattleCaptains.KindOf(struck, struckLeaders.OnFoot);
        bool struckMounted = struckFormation >= FormationKind.Cavalry;
        _striker = striker;
        _struck = struck;
        _strikerLead = strikerLeaders.Formations[(int)strikerFormation];
        _struckLead = struckLeaders.Formations[(int)struckFormation];
        _infantryMelee = !missile && strikerFormation == FormationKind.Infantry;
        _kind = Kind(missile, strikerFormation >= FormationKind.Cavalry, struckMounted, environment);

        float dealt = PerkDamage.Factor(strikerLeaders.Factors, _strikerLead.CaptainOf(striker), striker, struck, _kind, damage);
        if (_strikerLead.Banner is { } strikerBanner) dealt += strikerBanner.Dealt(missile, struckMounted) * _strikerLead.BannerShare;
        float taken = PerkDamage.Factor(struckLeaders.Factors, _struckLead.CaptainOf(struck), struck, striker, _kind | StrikeKind.Taken, damage);
        if (_struckLead.Banner is { } struckBanner) taken += struckBanner.Taken(missile) * _struckLead.BannerShare;
        return MathF.Max(dealt, 0f) * MathF.Max(taken, 0f);
    }

    // The same bonuses in a real battle, with the captain and the banner the formations have at this moment (Missions\BattleRecorder.cs).
    internal static float RealDamageFactor(Dictionary<(CharacterObject?, CharacterObject, CharacterObject, StrikeKind), float> cache,
        Agent strikerAgent, Agent struckAgent, CharacterObject striker, CharacterObject struck, bool missile, float damage)
    {
        StrikeKind kind = Kind(missile, strikerAgent.HasMount, struckAgent.HasMount, BattleEnvironment.Land);
        float dealt = PerkDamage.Factor(cache, CaptainOf(strikerAgent), striker, struck, kind, damage) + (BannerOf(strikerAgent)?.Dealt(missile, struckAgent.HasMount) ?? 0f);
        float taken = PerkDamage.Factor(cache, CaptainOf(struckAgent), struck, striker, kind | StrikeKind.Taken, damage) + (BannerOf(struckAgent)?.Taken(missile) ?? 0f);
        return MathF.Max(dealt, 0f) * MathF.Max(taken, 0f);
    }

    // Morale loss of the struck side, as SandboxBattleMoraleModel. Formations count as lines, the game's normal order: Tight Formations never counts.
    internal static float ShockFactor()
    {
        if (_striker is null || _struck is null || _strikerLead is null || _struckLead is null) return 1f;
        ExplainedNumber shock = new(1f);
        BattleEnvironment environment = (_kind & StrikeKind.Naval) != 0 ? BattleEnvironment.Naval : BattleEnvironment.Land;
        if (_strikerLead.CaptainOf(_striker) is { } captain)
        {
            bool mounted = (_kind & StrikeKind.StrikerMounted) != 0;
            if ((_kind & StrikeKind.Missile) == 0)
            {
                if (mounted) PerkHelper.AddPerkBonusFromCaptain(DefaultPerks.Riding.ThunderousCharge, captain, ref shock, environment);
            }
            else
            {
                if (_striker.Equipment.HasWeaponOfClass(WeaponClass.Crossbow)) PerkHelper.AddPerkBonusFromCaptain(DefaultPerks.Crossbow.Terror, captain, ref shock, environment);
                if (mounted) PerkHelper.AddPerkBonusFromCaptain(DefaultPerks.Riding.AnnoyingBuzz, captain, ref shock, environment);
            }
            PerkHelper.AddPerkBonusFromCaptain(DefaultPerks.Leadership.HeroicLeader, captain, ref shock, environment);
        }
        if (_struckLead.CaptainOf(_struck) is { } struckCaptain)
        {
            PerkHelper.AddPerkBonusFromCaptain(DefaultPerks.Tactics.LooseFormations, struckCaptain, ref shock, environment);
            PerkHelper.AddPerkBonusFromCaptain(DefaultPerks.Polearm.StandardBearer, struckCaptain, ref shock, environment);
        }
        float banner = _struckLead.Banner is { } struckBanner ? struckBanner.MoraleShock * _struckLead.BannerShare : 0f;
        return MathF.Max(shock.ResultNumber + banner, 0f);
    }

    // Morale gain of the killer's side.
    internal static float GainFactor() =>
        _infantryMelee && _strikerLead?.Banner is { } banner ? 1f + banner.MoraleGain * _strikerLead.BannerShare : 1f;

    private static StrikeKind Kind(bool missile, bool strikerMounted, bool struckMounted, BattleEnvironment environment) =>
        (missile ? StrikeKind.Missile : StrikeKind.None)
        | (strikerMounted ? StrikeKind.StrikerMounted : StrikeKind.None)
        | (struckMounted ? StrikeKind.StruckMounted : StrikeKind.None)
        | (environment == BattleEnvironment.Naval ? StrikeKind.Naval : StrikeKind.None);

    private static CharacterObject? CaptainOf(Agent agent) =>
        agent.Formation?.Captain is { } captain && captain != agent ? captain.Character as CharacterObject : null;

    private static BannerBonus? BannerOf(Agent agent) =>
        WarBanners.Bonus(MissionGameModels.Current?.BattleBannerBearersModel?.GetActiveBanner(agent.Formation));
}
