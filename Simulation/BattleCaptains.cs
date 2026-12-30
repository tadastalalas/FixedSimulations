using System.Collections.Generic;
using System.Text;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace FixedSimulations.Simulation;

// FS-FEATURE: Captains and war banners of the formations in simulated battles | gate: setting:CaptainBonuses
// Who leads which troops, as the game decides it at the start of a real battle (GeneralsAndCaptainsAssignmentLogic). The same rule for every side:
// the player's side gets its captains as an AI side would. With Battle Boosts and Banner Effects Actually Work their rules count.
// Looked at once per round: a captain who falls helps his men until the round ends.
internal static class BattleCaptains
{
    // Refilled for every side; fields only to avoid allocations.
    private static readonly List<HeroInBattle> Heroes = [];
    private static readonly Dictionary<PartyBase, int> MenPerParty = new();
    private static readonly int[] Men = new int[4];

    internal static FormationKind KindOf(CharacterObject troop, bool onFoot)
    {
        TroopClass cls = TroopClassifier.Get(troop).Class;
        return (onFoot ? TroopClassifier.SiegeClass(cls) : cls) switch
        {
            TroopClass.FootArcher => FormationKind.Archers,
            TroopClass.MeleeCavalry or TroopClass.JavelinCavalry => FormationKind.Cavalry,
            TroopClass.HorseArcher => FormationKind.HorseArchers,
            _ => FormationKind.Infantry,
        };
    }

    internal static void BeginRound(MapEvent mapEvent)
    {
        if (!ModSettings.CaptainBonuses)
        {
            Remove(mapEvent);
            return;
        }
        BeginRound(mapEvent, mapEvent.DefenderSide);
        BeginRound(mapEvent, mapEvent.AttackerSide);
    }

    internal static void Remove(MapEvent mapEvent)
    {
        Globals.Leaders.Remove(mapEvent.AttackerSide);
        Globals.Leaders.Remove(mapEvent.DefenderSide);
    }

    private static void BeginRound(MapEvent mapEvent, MapEventSide side)
    {
        if (!Globals.Leaders.TryGetValue(side, out SideLeaders? leaders))
            Globals.Leaders[side] = leaders = new SideLeaders { OnFoot = mapEvent.IsSiegeAssault || mapEvent.IsHideoutBattle || mapEvent.IsNavalMapEvent };
        if (!HasFormations(mapEvent))
        {
            if (leaders.IsAssigned) leaders.Reset(); // from the walls into the lord's hall
            return;
        }
        if (Globals.SimulationTroopList(side) is not { } engaged) return;
        // A party joined or left: a real battle would start with new captains, too.
        if (leaders.IsAssigned && leaders.Parties != side.Parties.Count) leaders.Reset();

        EncounterModel model = Campaign.Current.Models.EncounterModel;
        Count(side, leaders, engaged, model);
        bool changed = CheckCaptains(leaders);
        if (!leaders.IsAssigned && engaged.Count > 0)
        {
            leaders.IsAssigned = true;
            leaders.Parties = side.Parties.Count;
            Assign(mapEvent, side, leaders, engaged.Count, model);
            changed = true;
        }
        if (BattleBoostsBridge.ReplacesCaptains) changed |= ReplaceCaptains(leaders);
        if (BannerEffectsBridge.LordsRaiseBanners) changed |= RaiseBanners(side, leaders, engaged);
        if (changed && BattleContext.ShouldLog(mapEvent)) FsLog.Debug($"  LEAD {side.MissionSide} {Describe(leaders)}");
        Heroes.Clear();
        MenPerParty.Clear();
    }

    // Hideouts, the lord's hall and ships have no captains of formations.
    private static bool HasFormations(MapEvent mapEvent) =>
        !mapEvent.IsHideoutBattle && !mapEvent.IsNavalMapEvent
        && !(mapEvent.IsSiegeAssault && mapEvent.MapEventSettlement?.CurrentSiegeState == Settlement.SiegeState.InTheLordsHall);

    private static void Count(MapEventSide side, SideLeaders leaders, List<UniqueTroopDescriptor> engaged, EncounterModel model)
    {
        Heroes.Clear();
        for (int i = 0; i < Men.Length; i++) Men[i] = 0;
        for (int i = 0; i < engaged.Count; i++)
        {
            if (side.GetAllocatedTroop(engaged[i]) is not { } troop) continue;
            FormationKind kind = KindOf(troop, leaders.OnFoot);
            Men[(int)kind]++;
            if (!troop.IsHero) continue;
            float score = leaders.IsAssigned ? 0f : model.GetCharacterSergeantScore(troop.HeroObject);
            Heroes.Add(new HeroInBattle(troop, side.GetAllocatedTroopParty(engaged[i]), kind, score));
        }
        for (int i = 0; i < Men.Length; i++) leaders.Formations[i].Men = Men[i];
    }

    private static bool IsFighting(CharacterObject hero)
    {
        for (int i = 0; i < Heroes.Count; i++)
            if (Heroes[i].Character == hero) return true;
        return false;
    }

    private static bool CheckCaptains(SideLeaders leaders)
    {
        bool changed = false;
        if (leaders.General is { } general && IsDown(general)) leaders.General = null;
        for (int i = 0; i < leaders.Formations.Length; i++)
        {
            FormationLead lead = leaders.Formations[i];
            if (lead.Captain is null) continue;
            lead.IsCaptainFighting = IsFighting(lead.Captain);
            if (lead.IsCaptainFighting || !IsDown(lead.Captain)) continue;
            lead.Captain = null;
            changed = true;
        }
        return changed;
    }

    private static bool IsDown(CharacterObject hero) => hero.HeroObject is not { IsAlive: true, IsWounded: false };

    // The game's choice at the start of a battle: the general first, then by rank, each the biggest formation without a captain that rides or walks as he does.
    private static void Assign(MapEvent mapEvent, MapEventSide side, SideLeaders leaders, int engaged, EncounterModel model)
    {
        if (Heroes.Count == 0) return;
        CharacterObject general = FindGeneral(mapEvent, side, model);
        // The general of a bigger field army only leads a few bodyguards.
        if (!leaders.OnFoot && engaged >= Balance.GeneralTeamSize && RidersOrWalkers(KindOf(general, false)) >= Balance.BodyguardCandidates) leaders.General = general;
        else Lead(leaders, general, KindOf(general, leaders.OnFoot));

        Heroes.Sort(ByScore);
        for (int i = 0; i < Heroes.Count; i++)
            if (Heroes[i].Character != general) Lead(leaders, Heroes[i].Character, Heroes[i].Formation);
    }

    private static int ByScore(HeroInBattle a, HeroInBattle b) => b.Score.CompareTo(a.Score);

    private static int RidersOrWalkers(FormationKind kind) =>
        kind >= FormationKind.Cavalry
            ? Men[(int)FormationKind.Cavalry] + Men[(int)FormationKind.HorseArchers]
            : Men[(int)FormationKind.Infantry] + Men[(int)FormationKind.Archers];

    private static CharacterObject FindGeneral(MapEvent mapEvent, MapEventSide side, EncounterModel model)
    {
        Hero? leader = BattleBoostsBridge.PicksLeadingHero ? model.GetLeaderOfMapEvent(mapEvent, side.MissionSide) : side.LeaderParty?.LeaderHero;
        if (leader?.CharacterObject is { } character && IsFighting(character)) return character;
        CharacterObject strongest = Heroes[0].Character;
        for (int i = 1; i < Heroes.Count; i++)
            if (Heroes[i].Character.GetPower() > strongest.GetPower()) strongest = Heroes[i].Character;
        return strongest;
    }

    private static void Lead(SideLeaders leaders, CharacterObject hero, FormationKind own)
    {
        FormationLead? best = null;
        for (int i = 0; i < leaders.Formations.Length; i++)
        {
            FormationLead lead = leaders.Formations[i];
            if (lead.Captain is not null || lead.Men == 0 || i >= (int)FormationKind.Cavalry != own >= FormationKind.Cavalry) continue;
            if (best is null || lead.Men > best.Men) best = lead;
        }
        if (best is null) return;
        best.Captain = hero;
        best.IsCaptainFighting = true;
        if (WarBanners.Of(hero) is { } banner) SetBanner(best, hero, banner); // his banner comes with him
    }

    // Battle Boosts: every few seconds, so also for a captain who fell. A troop as captain has no perks and is left out.
    private static bool ReplaceCaptains(SideLeaders leaders)
    {
        bool changed = false;
        for (int i = 0; i < leaders.Formations.Length; i++)
        {
            FormationLead lead = leaders.Formations[i];
            if (lead.Men < Balance.MinCaptainFormation || (lead.Captain is not null && lead.IsCaptainFighting)) continue;
            for (int h = 0; h < Heroes.Count; h++)
            {
                if ((int)Heroes[h].Formation != i || Heroes[h].Character == leaders.General || LeadsAnother(leaders, Heroes[h].Character)) continue;
                lead.Captain = Heroes[h].Character;
                lead.IsCaptainFighting = true;
                changed = true;
                break;
            }
        }
        return changed;
    }

    private static bool LeadsAnother(SideLeaders leaders, CharacterObject hero)
    {
        for (int i = 0; i < leaders.Formations.Length; i++)
            if (leaders.Formations[i].Captain == hero) return true;
        return false;
    }

    // Banner Effects Actually Work: a formation without a banner raises the one of the lord with the most men in it. One banner per lord;
    // several lords of one party: the better banner.
    private static bool RaiseBanners(MapEventSide side, SideLeaders leaders, List<UniqueTroopDescriptor> engaged)
    {
        bool changed = false;
        for (int i = 0; i < leaders.Formations.Length; i++)
        {
            FormationLead lead = leaders.Formations[i];
            FormationKind kind = (FormationKind)i;
            if (lead.Banner is not null || lead.Men < Balance.MinBannerFormation || !AnySpareBanner(leaders, kind)) continue;
            CountMenPerParty(side, leaders, engaged, kind);
            CharacterObject? owner = null;
            BannerComponent? ownerBanner = null;
            int mostMen = 0;
            for (int h = 0; h < Heroes.Count; h++)
            {
                if (Heroes[h].Party is not { } party || !MenPerParty.TryGetValue(party, out int men) || SpareBanner(leaders, Heroes[h].Character, kind) is not { } banner) continue;
                if (men < mostMen || (men == mostMen && ownerBanner is not null && banner.BannerLevel <= ownerBanner.BannerLevel)) continue;
                owner = Heroes[h].Character;
                ownerBanner = banner;
                mostMen = men;
            }
            if (owner is null || ownerBanner is null) continue;
            SetBanner(lead, owner, ownerBanner);
            changed = true;
        }
        return changed;
    }

    private static bool AnySpareBanner(SideLeaders leaders, FormationKind kind)
    {
        for (int h = 0; h < Heroes.Count; h++)
            if (SpareBanner(leaders, Heroes[h].Character, kind) is not null) return true;
        return false;
    }

    private static BannerComponent? SpareBanner(SideLeaders leaders, CharacterObject hero, FormationKind kind)
    {
        if (WarBanners.Of(hero) is not { BannerEffect: not null } banner || !WarBanners.IsUseful(banner, kind)) return null;
        for (int i = 0; i < leaders.Formations.Length; i++)
            if (leaders.Formations[i].BannerOwner == hero) return null;
        return banner;
    }

    private static void CountMenPerParty(MapEventSide side, SideLeaders leaders, List<UniqueTroopDescriptor> engaged, FormationKind kind)
    {
        MenPerParty.Clear();
        for (int i = 0; i < engaged.Count; i++)
        {
            if (side.GetAllocatedTroop(engaged[i]) is not { IsHero: false } troop || KindOf(troop, leaders.OnFoot) != kind
                || side.GetAllocatedTroopParty(engaged[i]) is not { } party) continue;
            MenPerParty.TryGetValue(party, out int men);
            MenPerParty[party] = men + 1;
        }
    }

    // Banners fall and are picked up again: their bonus counts for the share of the battle in which somebody carries them (TUNING #18).
    private static void SetBanner(FormationLead lead, CharacterObject owner, BannerComponent banner)
    {
        lead.BannerOwner = owner;
        lead.Banner = WarBanners.Bonus(banner);
        lead.BannerShare = BannerEffectsBridge.LordsRaiseBanners ? Balance.BannerCarriedShareWithMod : Balance.BannerCarriedShare;
    }

    private static string Describe(SideLeaders leaders)
    {
        StringBuilder text = new();
        text.Append("general=").Append(leaders.General?.Name?.ToString() ?? "-");
        for (int i = 0; i < leaders.Formations.Length; i++)
        {
            FormationLead lead = leaders.Formations[i];
            text.Append(' ').Append((FormationKind)i).Append('[').Append(lead.Men).Append(" captain=").Append(lead.Captain?.Name?.ToString() ?? "-");
            BannerComponent? banner = lead.Banner is null ? null : WarBanners.Of(lead.BannerOwner);
            text.Append(" banner=").Append(banner is null ? "-" : $"{lead.BannerOwner!.Name}:{banner.BannerEffect.StringId} L{banner.BannerLevel} x{lead.BannerShare:0.00}").Append(']');
        }
        return text.ToString();
    }
}
