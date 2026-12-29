using System;
using FixedSimulations.Core;
using FixedSimulations.Data;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Simulation;

internal static class EngagedCapHelper
{
    internal static bool IsCapEnabledFor(MapEvent mapEvent)
    {
        if (!ModSettings.Enabled) return false;
        if (mapEvent.IsHideoutBattle) return ModSettings.CapHideout;
        if (mapEvent.IsSiegeAssault) return ModSettings.CapSiege;
        if (mapEvent.IsSallyOut) return ModSettings.CapSallyOut;
        if (mapEvent.IsRaid) return ModSettings.CapRaid;
        if (mapEvent.IsNavalMapEvent) return ModSettings.CapNaval;
        return ModSettings.CapField;
    }

    // Real-mission rules (DefaultBattleMissionAgentSpawnLogic, BattleSizeAllocating):
    // proportional split clamped to 75% max per side, weaker side's slack goes to the stronger.
    internal static int ComputeCapShare(MapEventSide side, int allocatedCount)
    {
        MapEvent mapEvent = side.MapEvent;
        if (mapEvent.IsHideoutBattle)
            return side.MissionSide == BattleSideEnum.Attacker
                ? Math.Min(allocatedCount, GetHideoutAttackerCap(side))
                : allocatedCount;

        int cap = GetTotalCap(mapEvent);
        int myCount = side.TroopCount;
        int otherCount = side.OtherSide.TroopCount;
        int share = UseEqualSplit
            ? cap - Math.Min(otherCount, cap / 2)
            : ComputeVanillaShare(myCount, otherCount, cap);
        return Math.Min(allocatedCount, Math.Max(share, 1));
    }

    // TODO-FS: REAL F1: under RBM AI, field battles split by RBM's FieldShare (square-root share, smaller side whole when ≤ size/2; docs/CALIBRATION.md "Mission spawn split"); 50/50 is right only for siege assaults.
    private static bool UseEqualSplit => ModSettings.SplitMode switch
    {
        TroopSplitRule.VanillaProportional => false,
        TroopSplitRule.Equal => true,
        _ => Globals.IsRbmLoaded,
    };

    private static int ComputeVanillaShare(int myCount, int otherCount, int cap)
    {
        int total = myCount + otherCount;
        if (total <= cap || total == 0) return myCount;
        bool amWeaker = myCount < otherCount;
        int weakCount = amWeaker ? myCount : otherCount;
        float weakRatio = TaleWorlds.Library.MathF.Max((float)weakCount / total, Balance.MinWeakerSideShare);
        int weakShare = Math.Min(TaleWorlds.Library.MathF.Ceiling(weakRatio * cap), weakCount);
        return amWeaker ? weakShare : Math.Min(cap - weakShare, myCount);
    }

    private static int GetTotalCap(MapEvent mapEvent)
    {
        int manual = ModSettings.ManualTotalCap;
        if (manual > 0) return manual;
        if (mapEvent.IsSiegeAssault) return BannerlordConfig.GetRealBattleSizeForSiege();
        // Vanilla sally-out missions are small (150-400); RBM-style setups equalize and enlarge them.
        if (mapEvent.IsSallyOut) return UseEqualSplit ? BannerlordConfig.GetRealBattleSize() : BannerlordConfig.GetRealBattleSizeForSallyOut();
        if (mapEvent.IsNavalMapEvent) return BannerlordConfig.GetRealBattleSizeForNaval();
        return BannerlordConfig.GetRealBattleSize();
    }

    private static int GetHideoutAttackerCap(MapEventSide side)
    {
        MobileParty? party = side.LeaderParty?.MobileParty;
        return party is null ? Balance.HideoutAttackersFallback : Campaign.Current.Models.BanditDensityModel.GetMaximumTroopCountForHideoutMission(party, isAssault: false);
    }
}
