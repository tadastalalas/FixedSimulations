using System.Collections.Generic;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;
using FixedSimulations.Patches;
using FixedSimulations.Simulation;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Missions;

// FS-FEATURE: REAL battle calibration log (SUMMARY v=2 src=REAL, schema in Docs/CALIBRATION.md) | gate: setting:LoggingEnabled
// Records player map-event combat missions in the SIM log's vocabulary. Clock = battle time only (deployment
// reported separately). Every human is tagged when it enters: Roster = troop of a map-event party present at
// mission start, within that side's healthy start roster; Joined = party absent at start; Extra = anything else
// (no party origin, or beyond the start roster, e.g. mod-spawned units). Class tables, xtab and landmarks count
// Roster only; Joined/Extra are reported separately with their source.
internal sealed class RealBattleLog : MissionBehavior
{
    private const int Classes = TroopClassifier.ClassCount;
    private const float SnapshotInterval = 30f; // log cadence, seconds of battle time
    private const float WaveGapIntervals = 2f;  // batches closer than this many engine timer intervals form one wave

    private enum SpawnSource : byte { Roster, Joined, Extra }

    private readonly struct Tracked(int side, TroopClass cls, SpawnSource source, int tier)
    {
        internal readonly int Side = side;
        internal readonly TroopClass Class = cls;
        internal readonly SpawnSource Source = source;
        internal readonly int Tier = tier; // BattlePhases.TierBucket
    }

    public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;

    // Tags outlive the agent (a missile landing after its archer died still credits him); _removed blocks double removal.
    private readonly Dictionary<Agent, Tracked> _tags = new(1024);
    private readonly HashSet<Agent> _removed = [];
    private readonly Dictionary<CharacterObject, int>[] _budget = [new(), new()]; // healthy start roster not yet on the field
    private readonly HashSet<PartyBase>[] _startParties = [[], []];

    // Roster tables, index [side][class]: Defender = 0, Attacker = 1.
    private readonly int[][] _kills = [new int[Classes], new int[Classes]];
    private readonly int[][] _deaths = [new int[Classes], new int[Classes]]; // killed + wounded, as in SIM
    private readonly int[][] _wounded = [new int[Classes], new int[Classes]];
    private readonly int[][] _fled = [new int[Classes], new int[Classes]];
    private readonly int[][] _panicked = [new int[Classes], new int[Classes]];
    private readonly int[][] _shots = [new int[Classes], new int[Classes]];
    private readonly int[][] _builtSinceBatch = [new int[Classes], new int[Classes]];
    private readonly int[][] _alive = [new int[Classes], new int[Classes]];
    private readonly int[][] _lastKills = [new int[Classes], new int[Classes]];
    private readonly int[][] _lastDeaths = [new int[Classes], new int[Classes]];
    private readonly int[][] _lastFled = [new int[Classes], new int[Classes]];
    private readonly int[][] _lastShots = [new int[Classes], new int[Classes]];
    private readonly int[] _delta = new int[Classes];
    private readonly int[][] _xtab = [new int[BattlePhases.XtabSize], new int[BattlePhases.XtabSize]];
    private readonly int[] _x0 = new int[2];
    private readonly int[] _initial = new int[2];
    private readonly float[] _maxHp = [-1f, -1f]; // average max HP (Agent.HealthLimit) of Roster at the census
    private readonly int[] _fielded = new int[2];
    private readonly int[] _gone = new int[2];
    private readonly int[] _plan = [-1, -1];
    private readonly int[] _left = [-1, -1];
    private readonly int[] _postDown = new int[2];
    private readonly int[] _postFled = new int[2];
    private readonly int[] _friendlyKills = new int[2];
    private readonly int[] _aliveTotal = new int[2];
    private readonly float[] _firstPanic = [-1f, -1f];
    private readonly List<float> _downTimes = new(512); // battle time of each pre-result Roster down, ascending

    // Reinforcements: engine notifications (batches), grouped into waves by the engine timer.
    private readonly int[] _batches = new int[2];
    private readonly int[] _waves = new int[2];
    private readonly float[] _lastBatchAt = [-1f, -1f];
    private float _waveGap;

    // Joined/Extra humans per side.
    private readonly int[] _extra = new int[2];
    private readonly int[] _joined = new int[2];
    private readonly int[] _initialExtra = new int[2];
    private readonly int[] _extraDown = new int[2];
    private readonly int[] _extraFled = new int[2];
    private readonly int[] _extraKills = new int[2];       // kills made by this side's Joined/Extra
    private readonly int[] _rosterKillsExtra = new int[2]; // this side's Roster killing enemy Joined/Extra
    private readonly int[] _extraSinceBatch = new int[2];
    private readonly int[] _extraSinceSnapshot = new int[2];
    private readonly int[] _aliveExtra = new int[2];
    private readonly Dictionary<string, int>[] _extraSources = [new(), new()];
    private int _untracked;
    private int _untrackedMax;
    // Roster in the player's own team whose formation is not AI-controlled: holds position until ordered.
    private readonly int[] _playerCmd = new int[2];
    private readonly int[] _playerCmdMax = new int[2];
    private bool _commandLogged;

    // Siege engines.
    private readonly Dictionary<string, int> _engineKills = new();
    private readonly Dictionary<string, int> _engineShots = new();
    private readonly Dictionary<string, int> _otherKills = new();
    private readonly int[] _engineKillsSide = new int[2];
    private readonly int[] _lastEngineKillsSide = new int[2];
    private readonly int[] _shotsSide = new int[2];
    private readonly int[] _lastShotsSide = new int[2];
    private List<RangedSiegeWeapon>? _engines;
    private List<SiegeWeapon>? _movers;
    private List<int>? _engineStates;
    private List<string>? _engineKeys;
    private Dictionary<DestructableComponent, string>? _destructionLabels;
    private bool _siegeObjectsReady;

    private readonly string _description;
    private readonly string _key;
    private readonly string _type;
    private readonly string _terrain;
    private readonly string _playerSide;
    private readonly bool _isSiege;
    private readonly int _wallLevel;
    private readonly int _wallCount;
    private readonly int _breachedWalls;
    private DefaultBattleMissionAgentSpawnLogic? _spawnLogic;
    private string? _census;
    private bool _playerGeneral;
    private bool _playerSergeant;
    private int _playerKills;
    private float _deploy;
    private float _elapsed;
    private float _sinceSnapshot;
    private float _endAt = -1f;
    private float _firstKill = -1f;
    private float _firstMelee = -1f;

    internal RealBattleLog()
    {
        MapEvent? mapEvent = MapEvent.PlayerMapEvent;
        _isSiege = mapEvent?.IsSiegeAssault ?? false;
        if (_isSiege)
        {
            Settlement? settlement = mapEvent!.MapEventSettlement;
            _wallLevel = settlement?.Town?.GetWallLevel() ?? 1;
            MBReadOnlyList<float>? walls = settlement?.SettlementWallSectionHitPointsRatioList;
            _wallCount = walls?.Count ?? 0;
            for (int i = 0; i < _wallCount; i++) if (walls![i] <= 0f) _breachedWalls++;
        }
        _key = mapEvent is null ? "-" : BattleContext.Key(mapEvent);
        _type = mapEvent?.EventType.ToString() ?? "-";
        _terrain = mapEvent?.EventTerrainType.ToString() ?? "-";
        _playerSide = mapEvent?.PlayerSide.ToString() ?? "-";
        if (mapEvent is not null)
            for (int s = 0; s < 2; s++) FillStartRoster(mapEvent.GetMapEventSide((BattleSideEnum)s), s);
        _description = mapEvent is null
            ? "battle"
            : $"{mapEvent.EventType} atk={mapEvent.AttackerSide.LeaderParty?.Name}({_x0[1]}) def={mapEvent.DefenderSide.LeaderParty?.Name}({_x0[0]})";
        if (!FsLog.Enabled) return;
        FsLog.Debug($"REAL {_description}: start");
        if (mapEvent is null) return;
        FsLog.Debug($"  ctx {BattleContext.Line(mapEvent)}");
        FsLog.Debug($"  Defender {BattlePhases.RosterLine(mapEvent.DefenderSide, _isSiege)}");
        FsLog.Debug($"  Attacker {BattlePhases.RosterLine(mapEvent.AttackerSide, _isSiege)}");
    }

    // Start roster per side: the map-event parties and their healthy troops. Roster spawns draw this budget down.
    private void FillStartRoster(MapEventSide side, int s)
    {
        _x0[s] = side.TroopCount;
        MBReadOnlyList<MapEventParty> parties = side.Parties;
        for (int p = 0; p < parties.Count; p++)
        {
            PartyBase? party = parties[p].Party;
            TroopRoster? roster = party?.MemberRoster;
            if (party is null || roster is null) continue;
            _startParties[s].Add(party);
            for (int i = 0; i < roster.Count; i++)
            {
                CharacterObject? troop = roster.GetCharacterAtIndex(i);
                int healthy = roster.GetElementNumber(i) - roster.GetElementWoundedNumber(i);
                if (troop is null || healthy <= 0) continue;
                _budget[s].TryGetValue(troop, out int n);
                _budget[s][troop] = n + healthy;
            }
        }
    }

    public override void AfterStart()
    {
        base.AfterStart();
        _spawnLogic = Mission.GetMissionBehavior<DefaultBattleMissionAgentSpawnLogic>();
        if (_spawnLogic is not null) _spawnLogic.OnReinforcementsSpawned += OnBatch;
    }

    public override void OnDeploymentFinished()
    {
        base.OnDeploymentFinished();
        TakeCensus("deploy");
    }

    public override void OnMissionTick(float dt)
    {
        if (!FsLog.Enabled) return;
        if (Mission.Mode is MissionMode.Deployment or MissionMode.StartUp)
        {
            if (_census is null) _deploy += dt;
            return;
        }
        if (_census is null) TakeCensus("battle"); // no deployment phase in this mission
        if (!_commandLogged) LogCommand();
        _elapsed += dt;
        if (_isSiege && !_siegeObjectsReady) InitSiegeObjects();
        if (_movers is { Count: > 0 }) CheckArrivals();
        if (_engineStates is not null) CountShots();
        if (_endAt < 0f && Mission.MissionResult is not null)
        {
            _endAt = _elapsed;
            _sinceSnapshot = 0f;
            Snapshot(" mark=result");
            return;
        }
        _sinceSnapshot += dt;
        if (_sinceSnapshot < SnapshotInterval) return;
        _sinceSnapshot = 0f;
        Snapshot("");
    }

    private void Snapshot(string mark)
    {
        CountAlive();
        if (_aliveTotal[0] + _aliveTotal[1] + _aliveExtra[0] + _aliveExtra[1] == 0) return;
        UpdateLeft();
        string engines = _isSiege
            ? $" E atk[{EngineDelta(1)}] def[{EngineDelta(0)}] S atk[{ShotsDelta(1)}] def[{ShotsDelta(0)}]"
            : "";
        string untracked = _untracked > 0 ? $" untracked={_untracked}" : "";
        FsLog.Debug($"REAL t={(int)_elapsed}s A:{_aliveTotal[1]} D:{_aliveTotal[0]}"
                      + $" K atk[{DeltaTally(_kills, _lastKills, 1)}] def[{DeltaTally(_kills, _lastKills, 0)}]"
                      + $" D atk[{DeltaTally(_deaths, _lastDeaths, 1)}] def[{DeltaTally(_deaths, _lastDeaths, 0)}]"
                      + $" F atk[{DeltaTally(_fled, _lastFled, 1)}] def[{DeltaTally(_fled, _lastFled, 0)}]"
                      + $" Kr atk={KillDelta(1, 1)} def={KillDelta(0, 1)} Km atk={KillDelta(1, 0)} def={KillDelta(0, 0)}{engines}"
                      + $" C atk[{BattlePhases.Tally(_alive[1])}] def[{BattlePhases.Tally(_alive[0])}]"
                      + $" X atk={_aliveExtra[1]} def={_aliveExtra[0]} Xn atk={_extraSinceSnapshot[1]} def={_extraSinceSnapshot[0]} PC atk={_playerCmd[1]} def={_playerCmd[0]}"
                      + $" Sh atk[{DeltaTally(_shots, _lastShots, 1)}] def[{DeltaTally(_shots, _lastShots, 0)}]"
                      + $" Am atk[{BattlePhases.Tally(_ammo[1])}] def[{BattlePhases.Tally(_ammo[0])}] M atk={MoraleAvg(1):0} def={MoraleAvg(0):0}{untracked}{mark}");
        _extraSinceSnapshot[0] = 0;
        _extraSinceSnapshot[1] = 0;
        LogAi();
    }

    // Ground truth from the teams. An untagged human means some spawn path bypassed OnAgentBuild/OnAgentTeamChanged.
    // PC = Roster in the player's own team whose formation is not AI-controlled. Also collects ammo carried and AI morale.
    private void CountAlive()
    {
        _untracked = 0;
        for (int s = 0; s < 2; s++)
        {
            System.Array.Clear(_alive[s], 0, Classes);
            System.Array.Clear(_ammo[s], 0, Classes);
            _aliveTotal[s] = 0;
            _aliveExtra[s] = 0;
            _playerCmd[s] = 0;
            _moraleSum[s] = 0f;
            _moraleCount[s] = 0;
        }
        foreach (Team team in Mission.Teams)
        {
            if (SideOf(team) < 0) continue;
            bool playerTeam = team.IsPlayerTeam;
            for (int i = 0; i < team.ActiveAgents.Count; i++)
            {
                Agent agent = team.ActiveAgents[i];
                if (!agent.IsHuman) continue;
                if (!_tags.TryGetValue(agent, out Tracked t)) _untracked++;
                else if (t.Source != SpawnSource.Roster) _aliveExtra[t.Side]++;
                else
                {
                    _alive[t.Side][(int)t.Class]++;
                    _aliveTotal[t.Side]++;
                    _ammo[t.Side][(int)t.Class] += AmmoOf(agent);
                    if (agent.IsAIControlled)
                    {
                        _moraleSum[t.Side] += agent.GetMorale();
                        _moraleCount[t.Side]++;
                    }
                    if (playerTeam && !agent.IsMainAgent && agent.Formation is { IsAIControlled: false }) _playerCmd[t.Side]++;
                }
            }
        }
        if (_untracked > _untrackedMax) _untrackedMax = _untracked;
        for (int s = 0; s < 2; s++)
            if (_playerCmd[s] > _playerCmdMax[s]) _playerCmdMax[s] = _playerCmd[s];
    }

    // Initial deployment: Roster class × tier on the field, the engine's spawn plan and its actual spawn settings.
    private void TakeCensus(string label)
    {
        if (_census is not null) return;
        _census = label;
        _playerGeneral = Mission.PlayerTeam?.IsPlayerGeneral ?? false;
        _playerSergeant = Mission.PlayerTeam?.IsPlayerSergeant ?? false;
        int[][] counts = [new int[Classes], new int[Classes]];
        float[][] tierSums = [new float[Classes], new float[Classes]];
        int[][,] tiers = [new int[Classes, BattlePhases.TierBuckets], new int[Classes, BattlePhases.TierBuckets]];
        float[] hpSums = new float[2];
        // HP check (non-hero Roster): engine base, the SIM's D9 formula and the mission's value on the same agents.
        int[] hpCount = new int[2];
        float[] hpBase = new float[2];
        float[] hpFs = new float[2];
        float[] hpMission = new float[2];
        float[] gainMin = [float.MaxValue, float.MaxValue];
        float[] gainMax = [float.MinValue, float.MinValue];
        float[] hpModel = new float[2];
        Dictionary<PartyBase, float[]>[] partyGain = [new(), new()]; // per party: troops, mission − SIM, model − SIM
        AgentStatCalculateModel? statModel = MissionGameModels.Current?.AgentStatCalculateModel;
        foreach (Team team in Mission.Teams)
        {
            if (SideOf(team) < 0) continue;
            for (int i = 0; i < team.ActiveAgents.Count; i++)
            {
                Agent agent = team.ActiveAgents[i];
                if (!_tags.TryGetValue(agent, out Tracked t) || agent.Character is not CharacterObject c) continue;
                if (t.Source != SpawnSource.Roster)
                {
                    _initialExtra[t.Side]++;
                    continue;
                }
                int cls = (int)t.Class;
                counts[t.Side][cls]++;
                tierSums[t.Side][cls] += c.Tier;
                tiers[t.Side][cls, BattlePhases.TierBucket(c)]++;
                _initial[t.Side]++;
                hpSums[t.Side] += agent.HealthLimit;
                if (c.IsHero) continue;
                PartyBase? origin = agent.Origin?.BattleCombatant as PartyBase;
                int fs = SimulationHealthPatches.MissionMaxHitPoints(c, origin?.MobileParty, _isSiege);
                float model = statModel?.GetEffectiveMaxHealth(agent) ?? agent.HealthLimit;
                float gain = agent.HealthLimit - fs;
                hpCount[t.Side]++;
                hpBase[t.Side] += agent.BaseHealthLimit;
                hpFs[t.Side] += fs;
                hpMission[t.Side] += agent.HealthLimit;
                hpModel[t.Side] += model;
                if (origin is not null)
                {
                    if (!partyGain[t.Side].TryGetValue(origin, out float[]? g)) partyGain[t.Side][origin] = g = new float[3];
                    g[0]++;
                    g[1] += gain;
                    g[2] += model - fs;
                }
                if (gain < gainMin[t.Side]) gainMin[t.Side] = gain;
                if (gain > gainMax[t.Side]) gainMax[t.Side] = gain;
            }
        }
        for (int s = 0; s < 2; s++) _maxHp[s] = _initial[s] > 0 ? hpSums[s] / _initial[s] : -1f;
        string settings = "none";
        float interval = 0f;
        if (_spawnLogic is not null)
        {
            MissionSpawnSettings st = _spawnLogic.SpawnSettings;
            interval = st.GlobalReinforcementInterval;
            settings = $"size={_spawnLogic.BattleSize} init={st.InitialTroopsSpawnMethod} timing={st.ReinforcementTroopsTimingMethod} method={st.ReinforcementTroopsSpawnMethod}"
                       + $" interval={interval:0.0} wave={st.ReinforcementWavePercentage:0.00} maxWaves={st.MaximumReinforcementWaveCount}"
                       + $" batch={st.ReinforcementBatchPercentage:0.00} desired={st.DesiredReinforcementPercentage:0.00}"
                       + $" defBatch={st.DefenderReinforcementBatchPercentage:0.00} atkBatch={st.AttackerReinforcementBatchPercentage:0.00}"
                       + $" defAdv={st.DefenderAdvantageFactor:0.0000} maxSide={st.MaximumBattleSideRatio:0.00}";
        }
        _waveGap = WaveGapIntervals * MathF.Max(interval, 1f);
        for (int s = 0; s < 2; s++)
        {
            MissionSpawnPhase? phase = Phase(s);
            _plan[s] = phase?.TotalSpawnNumber ?? -1;
            _left[s] = phase?.RemainingSpawnNumber ?? -1;
            System.Array.Clear(_builtSinceBatch[s], 0, Classes);
            _extraSinceBatch[s] = 0;
            _extraSinceSnapshot[s] = 0;
        }
        if (!FsLog.Enabled) return;
        FsLog.Debug($"REAL initial({label}) atk[{BattlePhases.TierTally(counts[1], tierSums[1])}] def[{BattlePhases.TierTally(counts[0], tierSums[0])}]"
                      + $" atkInitial={_initial[1]} defInitial={_initial[0]} extra atk={_initialExtra[1]} def={_initialExtra[0]}"
                      + $" spawn atk(init={InitialSpawn(1)} plan={_plan[1]} left={_left[1]}) def(init={InitialSpawn(0)} plan={_plan[0]} left={_left[0]}) deploy={_deploy:0}s maxHp atk={_maxHp[1]:0.0} def={_maxHp[0]:0.0}");
        FsLog.Debug($"REAL initial tiers atk[{BattlePhases.TierHistogram(tiers[1])}] def[{BattlePhases.TierHistogram(tiers[0])}]");
        string Hp(int s) => hpCount[s] == 0 ? "n=0"
            : $"n={hpCount[s]} base={hpBase[s] / hpCount[s]:0.0} fs={hpFs[s] / hpCount[s]:0.0} model={hpModel[s] / hpCount[s]:0.0} mission={hpMission[s] / hpCount[s]:0.0} gain={gainMin[s]:0}..{gainMax[s]:0}";
        FsLog.Debug($"REAL hp check (non-hero Roster) atk({Hp(1)}) def({Hp(0)}) model={statModel?.GetType().FullName ?? "-"}");
        FsLog.Debug($"REAL hp gain by party (mission/model minus SIM, avg ≥ 1) atk[{PartyGains(partyGain[1])} ] def[{PartyGains(partyGain[0])} ]");
        FsLog.Debug($"REAL spawn {settings}");
        FsLog.Debug($"REAL {BattleContext.MissionPatchOwnersLine()}"); // after AfterStart: RBM AI patches its mission classes per mission
    }

    // F29 diagnostic: parties whose non-hero troops gain ≥ 1 HP on average over the SIM formula, as name:mission/model.
    private static string PartyGains(Dictionary<PartyBase, float[]> parties)
    {
        System.Text.StringBuilder sb = new();
        foreach (KeyValuePair<PartyBase, float[]> p in parties)
            if (p.Value[1] >= p.Value[0])
                sb.Append(' ').Append(p.Key.Name).Append(':').Append((p.Value[1] / p.Value[0]).ToString("+0;-0;0")).Append('/').Append((p.Value[2] / p.Value[0]).ToString("+0;-0;0"));
        return sb.ToString();
    }

    // Campaign battles use one spawn phase per side and never drop it, so these stay valid all mission.
    private MissionSpawnPhase? Phase(int side) => side == 1 ? _spawnLogic?.AttackerActivePhase : _spawnLogic?.DefenderActivePhase;

    private int InitialSpawn(int side) => Phase(side) is MissionSpawnPhase phase ? phase.InitialSpawnedNumber + phase.InitialSpawnNumber : -1;

    private void UpdateLeft()
    {
        for (int s = 0; s < 2; s++)
            if (Phase(s) is MissionSpawnPhase phase) _left[s] = phase.RemainingSpawnNumber;
    }

        // First battle tick: vanilla calls behaviors' OnDeploymentFinished in reverse order, so command state is read here.
    private void LogCommand()
    {
        _commandLogged = true;
        CountAlive();
        for (int s = 0; s < 2; s++)
        {
            System.Array.Copy(_ammo[s], _ammo0[s], Classes);
            _morale0[s] = MoraleAvg(s);
        }
        int[][] teams = [new int[3], new int[3]]; // per side: player's team, player's ally team, other AI
        foreach (Team team in Mission.Teams)
        {
            if (SideOf(team) < 0) continue;
            int kind = team.IsPlayerTeam ? 0 : team.IsPlayerAlly ? 1 : 2;
            for (int i = 0; i < team.ActiveAgents.Count; i++)
                if (_tags.TryGetValue(team.ActiveAgents[i], out Tracked t) && t.Source == SpawnSource.Roster) teams[t.Side][kind]++;
        }
        FsLog.Debug($"REAL command playerGeneral={_playerGeneral} playerSergeant={_playerSergeant} pc atk={_playerCmd[1]} def={_playerCmd[0]}"
                      + $" teams atk(player={teams[1][0]} ally={teams[1][1]} ai={teams[1][2]}) def(player={teams[0][0]} ally={teams[0][1]} ai={teams[0][2]})");
        FsLog.Debug($"REAL mission mods: {MissionMods()}");
        FsLog.Debug($"REAL start ammo atk[{BattlePhases.Tally(_ammo0[1])}] def[{BattlePhases.Tally(_ammo0[0])}] morale atk={_morale0[1]:0.0} def={_morale0[0]:0.0}");
        LogAi();
    }

    // Mission behaviors from non-vanilla assemblies: the mods running their own battle logic (spawning, morale, AI).
    private string MissionMods()
    {
        System.Text.StringBuilder sb = new();
        System.Reflection.Assembly own = typeof(RealBattleLog).Assembly;
        List<MissionBehavior> behaviors = Mission.MissionBehaviors;
        for (int i = 0; i < behaviors.Count; i++)
        {
            System.Type type = behaviors[i].GetType();
            string assembly = type.Assembly.GetName().Name ?? "?";
            if (type.Assembly == own || IsVanillaAssembly(assembly)) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(assembly).Append(':').Append(type.Name);
        }
        return sb.Length > 0 ? sb.ToString() : "-";
    }

    private static bool IsVanillaAssembly(string name) =>
        name.StartsWith("TaleWorlds", System.StringComparison.Ordinal) || name.StartsWith("SandBox", System.StringComparison.Ordinal)
        || name.StartsWith("StoryMode", System.StringComparison.Ordinal) || name.StartsWith("NavalDLC", System.StringComparison.Ordinal);

    // Team AI timeline: one line per team whenever its general, tactic or any formation's control, behavior or
    // movement order changed since the last check (first battle tick, then every snapshot). Counts don't trigger a line.
    private void LogAi()
    {
        foreach (Team team in Mission.Teams)
        {
            int s = SideOf(team);
            if (s < 0) continue;
            TacticComponent? tactic = team.TeamAI is { } teamAi && CurrentTactic is not null ? CurrentTactic(teamAi) : null;
            string tacticName = CurrentTactic is null ? "?" : tactic?.GetType().Name ?? "-";
            string general = team.IsPlayerTeam && team.IsPlayerGeneral ? "player" : team.GeneralAgent?.Name?.ToString().Replace(' ', '_') ?? "-";
            System.Text.StringBuilder key = new();
            System.Text.StringBuilder line = new();
            key.Append(general).Append(' ').Append(tacticName);
            MBList<Formation> formations = team.FormationsIncludingEmpty;
            for (int i = 0; i < formations.Count; i++)
            {
                Formation f = formations[i];
                if (f.CountOfUnits <= 0) continue;
                string state = $"{f.RepresentativeClass}:{(f.IsAIControlled ? "ai" : "pc")}:{f.AI?.ActiveBehavior?.GetType().Name ?? "-"}:{f.GetReadonlyMovementOrderReference().OrderType}";
                key.Append(' ').Append(state);
                if (line.Length > 0) line.Append(' ');
                line.Append(state).Append(':').Append(f.CountOfUnits);
            }
            string current = key.ToString();
            if (_aiState.TryGetValue(team, out string? last) && last == current) continue;
            _aiState[team] = current;
            string kind = team.IsPlayerTeam ? "player" : team.IsPlayerAlly ? "ally" : "ai";
            FsLog.Debug($"REAL ai t={(int)_elapsed}s {(s == 1 ? "atk" : "def")}/{kind} general={general} tactic={tacticName} [{line}]");
        }
    }

    // One engine notification per spawn batch; a wave split across engine timer ticks arrives as several batches.
    private void OnBatch(BattleSideEnum side, int number)
    {
        int s = SideOf(side);
        if (s < 0) return;
        if (_lastBatchAt[s] < 0f || _elapsed - _lastBatchAt[s] > _waveGap) _waves[s]++;
        _batches[s]++;
        _lastBatchAt[s] = _elapsed;
        UpdateLeft();
        if (FsLog.Enabled)
        {
            CountAlive();
            FsLog.Debug($"REAL reinf {side} wave={_waves[s]} batch={_batches[s]} +{number} [{BattlePhases.Tally(_builtSinceBatch[s])}]"
                          + $" built={BattlePhases.Sum(_builtSinceBatch[s])} extra={_extraSinceBatch[s]} alive={_aliveTotal[s]} left={_left[s]} t={(int)_elapsed}s");
        }
        System.Array.Clear(_builtSinceBatch[s], 0, Classes);
        _extraSinceBatch[s] = 0;
    }

    public override void OnAgentBuild(Agent agent, Banner banner)
    {
        if (agent is not null && agent.IsHuman) Track(agent, agent.Team);
    }

    // Mirrors BattleObserverMissionLogic: agents built in Team.Invalid enter the battle on team assignment.
    public override void OnAgentTeamChanged(Team prevTeam, Team newTeam, Agent agent)
    {
        if (prevTeam == Team.Invalid && agent is not null && agent.IsHuman) Track(agent, newTeam);
    }

    private void Track(Agent agent, Team? team)
    {
        int side = SideOf(team);
        if (side < 0 || agent.Character is not CharacterObject troop || _tags.ContainsKey(agent)) return;
        TroopClass cls = Classify(troop);
        SpawnSource source = SourceOf(agent, side, troop);
        int tier = BattlePhases.TierBucket(troop);
        _tags[agent] = new Tracked(side, cls, source, tier);
        if (source == SpawnSource.Roster)
        {
            _fielded[side]++;
            _fieldedTier[side][(int)cls, tier]++;
            _builtSinceBatch[side][(int)cls]++;
            return;
        }
        _extra[side]++;
        if (source == SpawnSource.Joined) _joined[side]++;
        _extraSinceBatch[side]++;
        _extraSinceSnapshot[side]++;
        PartyBase? party = agent.Origin?.BattleCombatant as PartyBase;
        string partyName = party?.Name?.ToString().Replace(' ', '_') ?? "-";
        string key = source == SpawnSource.Joined
            ? $"joined:{partyName}"
            : $"{agent.Origin?.GetType().Name ?? "noOrigin"}:{partyName}:{troop.StringId}";
        _extraSources[side].TryGetValue(key, out int n);
        _extraSources[side][key] = n + 1;
    }

    // Roster draws the side's start budget; a party unknown at mission start is Joined; no party origin or no budget left is Extra.
    private SpawnSource SourceOf(Agent agent, int side, CharacterObject troop)
    {
        if (agent.Origin?.BattleCombatant is not PartyBase party) return SpawnSource.Extra;
        if (!_startParties[side].Contains(party)) return SpawnSource.Joined;
        if (!_budget[side].TryGetValue(troop, out int left) || left <= 0) return SpawnSource.Extra;
        _budget[side][troop] = left - 1;
        return SpawnSource.Roster;
    }

    public override void OnAgentPanicked(Agent affectedAgent)
    {
        if (affectedAgent is null || !_tags.TryGetValue(affectedAgent, out Tracked t) || t.Source != SpawnSource.Roster) return;
        _panicked[t.Side][(int)t.Class]++;
        if (_firstPanic[t.Side] < 0f) _firstPanic[t.Side] = _elapsed;
    }

    public override void OnAgentShootMissile(Agent shooterAgent, EquipmentIndex weaponIndex, Vec3 position, Vec3 velocity, Mat3 orientation, bool hasRigidBody, int forcedMissileIndex)
    {
        if (shooterAgent is not null && _tags.TryGetValue(shooterAgent, out Tracked t) && t.Source == SpawnSource.Roster)
            _shots[t.Side][(int)t.Class]++;
    }

    // Hit ledger: every landed or blocked hit between Roster troops of opposite sides (siege engines excluded).
    public override void OnScoreHit(Agent affectedAgent, Agent affectorAgent, WeaponComponentData attackerWeapon, bool isBlocked, bool isSiegeEngineHit,
        in Blow blow, in AttackCollisionData collisionData, float damagedHp, float hitDistance, float shotDifficulty)
    {
        if (isSiegeEngineHit || affectedAgent is null || affectorAgent is null) return;
        if (affectorAgent is { IsMount: true, RiderAgent: { } rider }) affectorAgent = rider;
        if (!_tags.TryGetValue(affectorAgent, out Tracked striker) || striker.Source != SpawnSource.Roster) return;
        if (affectedAgent.IsMount)
        {
            // Horse share: landed hits on a mount whose rider is enemy Roster.
            if (!isBlocked && affectedAgent.RiderAgent is { } mounted && _tags.TryGetValue(mounted, out Tracked owner)
                && owner.Source == SpawnSource.Roster && owner.Side != striker.Side)
                _mountHits[owner.Side]++;
            return;
        }
        if (!_tags.TryGetValue(affectedAgent, out Tracked victim) || victim.Source != SpawnSource.Roster || victim.Side == striker.Side) return;
        int vs = victim.Side, m = blow.IsMissile ? 1 : 0, c = (int)victim.Class;
        if (isBlocked)
        {
            _hitsBlocked[vs][m][c]++;
            return;
        }
        _hitsLanded[vs][m][c]++;
        _hitsOn.TryGetValue(affectedAgent, out int taken);
        _hitsOn[affectedAgent] = taken + 1;
        _hitDamage[vs][m][c] += blow.InflictedDamage;
        _hitAbsorbed[vs][m][c] += blow.AbsorbedByArmor;
        if (blow.InflictedDamage >= Balance.HeavyHitFraction * affectedAgent.HealthLimit) _hitsHeavy[vs][m][c]++;
        int part = (int)blow.VictimBodyPart;
        if (part >= 0 && part < Parts) _zones[vs][part]++;
        if (affectedAgent.HasMount) _riderHits[vs]++;
    }

    public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
    {
        if (affectedAgent is null || !_tags.TryGetValue(affectedAgent, out Tracked victim) || !_removed.Add(affectedAgent)) return;
        int vs = victim.Side;
        bool roster = victim.Source == SpawnSource.Roster;
        if (agentState is not (AgentState.Killed or AgentState.Unconscious))
        {
            if (agentState == AgentState.Routed)
            {
                if (!roster) _extraFled[vs]++;
                else
                {
                    _fled[vs][(int)victim.Class]++;
                    if (_endAt >= 0f) _postFled[vs]++;
                }
            }
            else if (roster && !Mission.MissionEnded) _gone[vs]++; // mission teardown removes everyone; not a battle outcome
            return;
        }
        if (roster)
        {
            _deaths[vs][(int)victim.Class]++;
            _downTier[vs][(int)victim.Class, victim.Tier]++;
            if (agentState == AgentState.Unconscious) _wounded[vs][(int)victim.Class]++;
            _hitsOn.TryGetValue(affectedAgent, out int taken);
            _downHits[vs][taken < BattlePhases.DownHitBuckets - 1 ? taken : BattlePhases.DownHitBuckets - 1]++;
            if (_endAt >= 0f) _postDown[vs]++;
            else _downTimes.Add(_elapsed);
            if (_firstKill < 0f) _firstKill = _elapsed;
        }
        else _extraDown[vs]++;
        // Charge damage can come from the horse itself; credit its rider.
        if (affectorAgent is { IsMount: true, RiderAgent: { } rider }) affectorAgent = rider;
        if (affectorAgent is not null && affectorAgent.IsMainAgent) _playerKills++;
        RangedSiegeWeapon? engine = affectorAgent is null ? null : FindEngine(affectorAgent);
        if (engine is not null)
        {
            if (roster) CountEngineKill(engine.Side == BattleSideEnum.Attacker ? 1 : 0, engine.GetSiegeEngineType().StringId, vs);
            return;
        }
        if (IsSiegeAmmo((WeaponClass)blow.WeaponClass))
        {
            // Pilot died or left the machine after firing: bucket by the siege-only ammo class instead.
            int side = SideOf(affectorAgent?.Team);
            if (roster) CountEngineKill(side >= 0 ? side : 1 - vs, ((WeaponClass)blow.WeaponClass).ToString(), vs);
            return;
        }
        if (affectorAgent is null || affectorAgent == affectedAgent || !_tags.TryGetValue(affectorAgent, out Tracked killer))
        {
            // Burning ground, tower collapse, falls, loose horses: never misattribute to a troop class.
            string cause = (blow.WeaponRecordWeaponFlags & WeaponFlags.Burning) != 0 ? "burn" : "unattributed";
            if (roster) _otherKills[cause] = _otherKills.TryGetValue(cause, out int count) ? count + 1 : 1;
            return;
        }
        if (killer.Side == vs) _friendlyKills[vs]++;
        else if (killer.Source != SpawnSource.Roster) _extraKills[killer.Side]++;
        else if (!roster) _rosterKillsExtra[killer.Side]++;
        else
        {
            _killsByType[killer.Side][blow.IsMissile ? 1 : 0]++;
            _kills[killer.Side][(int)killer.Class]++;
            _xtab[killer.Side][BattlePhases.XtabIndex(blow.IsMissile, killer.Class, victim.Class)]++;
            if (!blow.IsMissile && _firstMelee < 0f) _firstMelee = _elapsed;
        }
    }

    // Deletions without a removal event (scripts, mods) take a Roster agent out as "gone"; teardown deletions are ignored.
    public override void OnAgentDeleted(Agent affectedAgent)
    {
        if (Mission.MissionEnded || affectedAgent is null || !_tags.TryGetValue(affectedAgent, out Tracked t) || !_removed.Add(affectedAgent)) return;
        if (t.Source == SpawnSource.Roster) _gone[t.Side]++;
    }

    private void CountEngineKill(int side, string type, int victimSide)
    {
        bool friendly = side == victimSide;
        string key = $"{(friendly ? "ff:" : "")}{(side == 1 ? "atk" : "def")}:{type}";
        _engineKills[key] = _engineKills.TryGetValue(key, out int count) ? count + 1 : 1;
        if (!friendly) _engineKillsSide[side]++;
    }

    internal static bool IsSiegeAmmo(WeaponClass weaponClass) =>
        weaponClass is WeaponClass.Boulder or WeaponClass.BallistaBoulder or WeaponClass.BallistaStone;

    // Mission objects spawn after behavior init, so the census runs lazily on the first battle tick.
    private void InitSiegeObjects()
    {
        _siegeObjectsReady = true;
        _engines = [];
        _movers = [];
        _destructionLabels = new Dictionary<DestructableComponent, string>();
        int defCat = 0, defBal = 0, atkCat = 0, atkBal = 0, treb = 0, towers = 0, rams = 0;
        for (int i = 0; i < Mission.ActiveMissionObjects.Count; i++)
        {
            if (Mission.ActiveMissionObjects[i] is not SiegeWeapon weapon || weapon.IsDeactivated) continue;
            SiegeEngineType type = weapon.GetSiegeEngineType();
            bool attacker = weapon.Side == BattleSideEnum.Attacker;
            if (weapon is SiegeTower) { towers++; _movers.Add(weapon); }
            else if (weapon is BatteringRam) { rams++; _movers.Add(weapon); }
            else if (weapon is RangedSiegeWeapon ranged)
            {
                _engines.Add(ranged);
                _engineStates ??= [];
                _engineKeys ??= [];
                _engineStates.Add((int)ranged.State);
                _engineKeys.Add($"{(attacker ? "atk" : "def")}:{type.StringId}");
                if (type == DefaultSiegeEngineTypes.Ballista || type == DefaultSiegeEngineTypes.FireBallista) { if (attacker) atkBal++; else defBal++; }
                else if (type == DefaultSiegeEngineTypes.Trebuchet || type == DefaultSiegeEngineTypes.FireTrebuchet) treb++;
                else if (attacker) atkCat++;
                else defCat++;
            }
            DestructableComponent? destruction = weapon.DestructionComponent;
            if (destruction is null || destruction.IsDestroyed) continue;
            _destructionLabels[destruction] = $"{(attacker ? "atk" : "def")} {type.StringId}";
            destruction.OnDestroyed += OnEngineDestroyed;
        }
        FsLog.Debug($"REAL siege engines: def(cat={defCat} bal={defBal}) atk(cat={atkCat} bal={atkBal} treb={treb}) towers={towers} ram={rams} wall=L{_wallLevel} breached={_breachedWalls}/{_wallCount}");
    }

    private void OnEngineDestroyed(DestructableComponent target, Agent attackerAgent, in MissionWeapon weapon, ScriptComponentBehavior attackerScriptComponentBehavior, int inflictedDamage)
    {
        if (_destructionLabels is null || !_destructionLabels.TryGetValue(target, out string? label)) return;
        _destructionLabels.Remove(target);
        target.OnDestroyed -= OnEngineDestroyed;
        FsLog.Debug($"REAL siege: {label} destroyed t={(int)_elapsed}s");
    }

    private void CheckArrivals()
    {
        for (int i = _movers!.Count - 1; i >= 0; i--)
        {
            bool arrived = _movers[i] switch
            {
                SiegeTower tower => tower.HasArrivedAtTarget,
                BatteringRam ram => ram.HasArrivedAtTarget,
                _ => true,
            };
            if (!arrived) continue;
            FsLog.Debug($"REAL siege: {(_movers[i] is SiegeTower ? "tower" : "ram")} arrives at wall t={(int)_elapsed}s");
            _movers.RemoveAt(i);
        }
    }

    // No mission callback exists for engine missiles (AddCustomMissile bypasses OnAgentShootMissile),
    // so shots are counted by watching the weapon state machine enter Shooting (spans the fire animation).
    private void CountShots()
    {
        for (int i = 0; i < _engines!.Count; i++)
        {
            int current = (int)_engines[i].State;
            if (current == (int)RangedSiegeWeapon.WeaponState.Shooting && _engineStates![i] != current)
            {
                string key = _engineKeys![i];
                _engineShots[key] = _engineShots.TryGetValue(key, out int count) ? count + 1 : 1;
                _shotsSide[key[0] == 'a' ? 1 : 0]++;
            }
            _engineStates![i] = current;
        }
    }

    private int EngineDelta(int side)
    {
        int delta = _engineKillsSide[side] - _lastEngineKillsSide[side];
        _lastEngineKillsSide[side] = _engineKillsSide[side];
        return delta;
    }

    private int ShotsDelta(int side)
    {
        int delta = _shotsSide[side] - _lastShotsSide[side];
        _lastShotsSide[side] = _shotsSide[side];
        return delta;
    }

    private string DeltaTally(int[][] current, int[][] last, int side)
    {
        for (int i = 0; i < Classes; i++)
        {
            _delta[i] = current[side][i] - last[side][i];
            last[side][i] = current[side][i];
        }
        return BattlePhases.Tally(_delta);
    }

        private int KillDelta(int side, int missile)
    {
        int delta = _killsByType[side][missile] - _lastKillsByType[side][missile];
        _lastKillsByType[side][missile] = _killsByType[side][missile];
        return delta;
    }

    private float MoraleAvg(int side) => _moraleCount[side] > 0 ? _moraleSum[side] / _moraleCount[side] : -1f;

    // Consumable ammo carried: arrows, bolts, javelins, throwing weapons, stones.
    private static int AmmoOf(Agent agent)
    {
        int total = 0;
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
        {
            MissionWeapon weapon = agent.Equipment[slot];
            if (!weapon.IsEmpty && weapon.IsAnyConsumable()) total += weapon.Amount;
        }
        return total;
    }

    private static int Sum2(int[][] ledger) => BattlePhases.Sum(ledger[0]) + BattlePhases.Sum(ledger[1]);

    private static float PerHit(float[][] sums, int[][] hits)
    {
        float total = 0f;
        for (int m = 0; m < 2; m++)
            for (int i = 0; i < Classes; i++) total += sums[m][i];
        return Ratio(total, Sum2(hits));
    }

    private static float Ratio(float num, float den) => den > 0f ? num / den : -1f;

    // "Inf:41.2 Archer:30.5": per-class average; classes without hits omitted.
    internal static string AvgTally(float[] sums, int[] counts)
    {
        System.Text.StringBuilder sb = new();
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(TroopClassifier.Name((TroopClass)i)).Append(':').Append((sums[i] / counts[i]).ToString("0.0"));
        }
        return sb.Length > 0 ? sb.ToString() : "-";
    }

    // Explicit names: CriticalBodyPartsBegin/End alias Head/ArmLeft, so enum ToString can print the alias.
    private static readonly string[] PartNames = ["Head", "Neck", "Chest", "Abdomen", "ShoulderLeft", "ShoulderRight", "ArmLeft", "ArmRight", "Legs"];

    private static string Zones(int[] hits)
    {
        System.Text.StringBuilder sb = new();
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == 0) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(i < PartNames.Length ? PartNames[i] : i.ToString()).Append(':').Append(hits[i]);
        }
        return sb.Length > 0 ? sb.ToString() : "-";
    }

    public override void OnRemoveBehavior()
    {
        base.OnRemoveBehavior();
        if (_spawnLogic is not null) _spawnLogic.OnReinforcementsSpawned -= OnBatch;
        if (_destructionLabels is not null)
        {
            foreach (DestructableComponent component in _destructionLabels.Keys) component.OnDestroyed -= OnEngineDestroyed;
            _destructionLabels.Clear();
        }
        if (!FsLog.Enabled) return;
        if (_census is null)
        {
            FsLog.Debug($"REAL {_description}: left before battle start (deploy={_deploy:0}s), no summary");
            return;
        }
        LogEnd();
    }

    private void LogEnd()
    {
        UpdateLeft();
        float dur = _endAt >= 0f ? _endAt : _elapsed;
        float tail = _endAt >= 0f ? _elapsed - _endAt : 0f;
        MissionResult? result = Mission.MissionResult;
        string winner = result?.BattleState switch
        {
            BattleState.AttackerVictory => "Attacker",
            BattleState.DefenderVictory => "Defender",
            _ => "None",
        };
        FsLog.Debug($"REAL {_description}: end dur={dur:0}s exit={_elapsed:0}s deploy={_deploy:0}s firstKill={_firstKill:0}s firstMelee={_firstMelee:0}s winner={winner}");
        for (int s = 0; s < 2; s++)
        {
            FsLog.Debug($"  {(BattleSideEnum)s} kills[{BattlePhases.Tally(_kills[s])}] deaths[{BattlePhases.Tally(_deaths[s])}] wounded[{BattlePhases.Tally(_wounded[s])}]"
                          + $" fled[{BattlePhases.Tally(_fled[s])}] panicked[{BattlePhases.Tally(_panicked[s])}] firstPanic={_firstPanic[s]:0}s ff={_friendlyKills[s]} gone={_gone[s]}"
                          + $" shots[{BattlePhases.Tally(_shots[s])}]");
            FsLog.Debug($"  {(BattleSideEnum)s} xtab[{BattlePhases.Xtab(_xtab[s])}]");
            FsLog.Debug($"  {(BattleSideEnum)s} hitsTaken r[{BattlePhases.Tally(_hitsLanded[s][1])}] m[{BattlePhases.Tally(_hitsLanded[s][0])}]"
                          + $" blocked r[{BattlePhases.Tally(_hitsBlocked[s][1])}] m[{BattlePhases.Tally(_hitsBlocked[s][0])}]"
                          + $" heavy r[{BattlePhases.Tally(_hitsHeavy[s][1])}] m[{BattlePhases.Tally(_hitsHeavy[s][0])}]");
            FsLog.Debug($"  {(BattleSideEnum)s} dmg/hit r[{AvgTally(_hitDamage[s][1], _hitsLanded[s][1])}] m[{AvgTally(_hitDamage[s][0], _hitsLanded[s][0])}]"
                          + $" abs/hit r[{AvgTally(_hitAbsorbed[s][1], _hitsLanded[s][1])}] m[{AvgTally(_hitAbsorbed[s][0], _hitsLanded[s][0])}]");
            FsLog.Debug($"  {(BattleSideEnum)s} zones[{Zones(_zones[s])}] horse rider={_riderHits[s]} mount={_mountHits[s]}");
            FsLog.Debug($"  {(BattleSideEnum)s} fielded tiers[{BattlePhases.TierHistogram(_fieldedTier[s])}] down tiers[{BattlePhases.TierHistogram(_downTier[s])}]");
            FsLog.Debug($"  {(BattleSideEnum)s} downHits[{BattlePhases.DownHitTally(_downHits[s])}]");
            if (_extra[s] + _extraKills[s] + _rosterKillsExtra[s] > 0)
                FsLog.Debug($"  {(BattleSideEnum)s} extra fielded={_extra[s]} joined={_joined[s]} initial={_initialExtra[s]} down={_extraDown[s]} fled={_extraFled[s]}"
                              + $" kills={_extraKills[s]} rosterKillsExtra={_rosterKillsExtra[s]} sources[{Join(_extraSources[s])}]");
        }
        if (_engineKills.Count > 0) FsLog.Debug($"  engine kills[{Join(_engineKills)}]");
        if (_engineShots.Count > 0) FsLog.Debug($"  engine shots[{Join(_engineShots)}]");
        if (_otherKills.Count > 0) FsLog.Debug($"  other kills[{Join(_otherKills)}]");
        int atkDown = BattlePhases.Sum(_deaths[1]), defDown = BattlePhases.Sum(_deaths[0]);
        int atkWnd = BattlePhases.Sum(_wounded[1]), defWnd = BattlePhases.Sum(_wounded[0]);
        int atkFled = BattlePhases.Sum(_fled[1]), defFled = BattlePhases.Sum(_fled[0]);
        string wall = _isSiege ? $" wall=L{_wallLevel} breached={_breachedWalls}/{_wallCount}" : "";
        FsLog.Debug($"SUMMARY v=2 src=REAL key={_key} type={_type} terrain={_terrain} playerSide={_playerSide}"
                      + $" atk0={_x0[1]} def0={_x0[0]} atkInitial={_initial[1]} defInitial={_initial[0]}"
                      + $" atkFielded={_fielded[1]} defFielded={_fielded[0]} atkUnfielded={_x0[1] - _fielded[1]} defUnfielded={_x0[0] - _fielded[0]}"
                      + $" atkPlan={_plan[1]} defPlan={_plan[0]} atkLeft={_left[1]} defLeft={_left[0]}"
                      + $" atkKilled={atkDown - atkWnd} defKilled={defDown - defWnd} atkWnd={atkWnd} defWnd={defWnd} atkFled={atkFled} defFled={defFled}"
                      + $" atkGone={_gone[1]} defGone={_gone[0]} atkAlive={_fielded[1] - atkDown - atkFled - _gone[1]} defAlive={_fielded[0] - defDown - defFled - _gone[0]}"
                      + $" atkPanicked={BattlePhases.Sum(_panicked[1])} defPanicked={BattlePhases.Sum(_panicked[0])}"
                      + $" atkWaves={_waves[1]} defWaves={_waves[0]} atkBatches={_batches[1]} defBatches={_batches[0]}"
                      + $" atkPostDown={_postDown[1]} defPostDown={_postDown[0]} atkPostFled={_postFled[1]} defPostFled={_postFled[0]}"
                      + $" atkExtra={_extra[1]} defExtra={_extra[0]} atkJoined={_joined[1]} defJoined={_joined[0]}"
                      + $" atkExtraDown={_extraDown[1]} defExtraDown={_extraDown[0]} atkExtraKills={_extraKills[1]} defExtraKills={_extraKills[0]}"
                      + $" atkRosterKillsExtra={_rosterKillsExtra[1]} defRosterKillsExtra={_rosterKillsExtra[0]}"
                      + $" atkHitsTaken={Sum2(_hitsLanded[1])} defHitsTaken={Sum2(_hitsLanded[0])} atkBlockedTaken={Sum2(_hitsBlocked[1])} defBlockedTaken={Sum2(_hitsBlocked[0])}"
                      + $" atkDmgPerHit={PerHit(_hitDamage[1], _hitsLanded[1]):0.0} defDmgPerHit={PerHit(_hitDamage[0], _hitsLanded[0]):0.0}"
                      + $" atkAbsPerHit={PerHit(_hitAbsorbed[1], _hitsLanded[1]):0.0} defAbsPerHit={PerHit(_hitAbsorbed[0], _hitsLanded[0]):0.0}"
                      + $" atkHitsPerDown={Ratio(Sum2(_hitsLanded[1]), atkDown):0.00} defHitsPerDown={Ratio(Sum2(_hitsLanded[0]), defDown):0.00}"
                      + $" atkHeavyShare={Ratio(Sum2(_hitsHeavy[1]), Sum2(_hitsLanded[1])):0.000} defHeavyShare={Ratio(Sum2(_hitsHeavy[0]), Sum2(_hitsLanded[0])):0.000}"
                      + $" atkHorseShare={Ratio(_mountHits[1], _mountHits[1] + _riderHits[1]):0.000} defHorseShare={Ratio(_mountHits[0], _mountHits[0] + _riderHits[0]):0.000}"
                      + $" atkKillsMissile={_killsByType[1][1]} defKillsMissile={_killsByType[0][1]} atkKillsMelee={_killsByType[1][0]} defKillsMelee={_killsByType[0][0]}"
                      + $" atkAmmo0={BattlePhases.Sum(_ammo0[1])} defAmmo0={BattlePhases.Sum(_ammo0[0])} atkAmmoEnd={BattlePhases.Sum(_ammo[1])} defAmmoEnd={BattlePhases.Sum(_ammo[0])}"
                      + $" atkShots={BattlePhases.Sum(_shots[1])} defShots={BattlePhases.Sum(_shots[0])} atkDownHits={BattlePhases.DownHitKey(_downHits[1])} defDownHits={BattlePhases.DownHitKey(_downHits[0])}"
                      + $" atkMorale0={_morale0[1]:0.0} defMorale0={_morale0[0]:0.0} atkMaxHp={_maxHp[1]:0.0} defMaxHp={_maxHp[0]:0.0}"
                      + $" winner={winner} resolved={result?.BattleResolved ?? false} enemyRetreated={result?.EnemyRetreated ?? false}"
                      + $" dur={dur:0} unit=s deploy={_deploy:0} tail={tail:0} firstKill={_firstKill:0} firstMelee={_firstMelee:0}"
                      + $" t25={Landmark(0.25f)} t50={Landmark(0.5f)} t75={Landmark(0.75f)}"
                      + $" playerKills={_playerKills} playerGeneral={_playerGeneral} playerSergeant={_playerSergeant} atkPlayerCmd={_playerCmdMax[1]} defPlayerCmd={_playerCmdMax[0]}"
                      + $" census={_census} audit={Audit()} siege={_isSiege}{wall}");
    }

    // Engine-spawned (plan − left) must equal tracked Roster per side, and every human on the field must carry a tag.
    private string Audit()
    {
        System.Text.StringBuilder sb = new();
        for (int s = 1; s >= 0; s--)
        {
            if (_plan[s] < 0 || _plan[s] - _left[s] == _fielded[s]) continue;
            if (sb.Length > 0) sb.Append(',');
            sb.Append(s == 1 ? "atk:" : "def:").Append(_plan[s] - _left[s]).Append('/').Append(_fielded[s]);
        }
        if (_untrackedMax > 0) sb.Append(sb.Length > 0 ? "," : "").Append("untracked:").Append(_untrackedMax);
        return sb.Length > 0 ? sb.ToString() : "ok";
    }

    // Battle time by which this fraction of all pre-result Roster downs (both sides) had fallen.
    private string Landmark(float fraction)
    {
        int n = _downTimes.Count;
        return n == 0 ? "-1" : _downTimes[MBMath.ClampInt(MathF.Ceiling(fraction * n) - 1, 0, n - 1)].ToString("0");
    }

    private static string Join(Dictionary<string, int> tallies)
    {
        System.Text.StringBuilder sb = new();
        foreach (KeyValuePair<string, int> pair in tallies)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(pair.Key).Append(':').Append(pair.Value);
        }
        return sb.ToString();
    }

    private static int SideOf(Team? team) => team is null ? -1 : SideOf(team.Side);

    private static int SideOf(BattleSideEnum side) => side switch
    {
        BattleSideEnum.Attacker => 1,
        BattleSideEnum.Defender => 0,
        _ => -1,
    };

    private TroopClass Classify(CharacterObject character)
    {
        TroopClass cls = TroopClassifier.Get(character).Class;
        return _isSiege ? TroopClassifier.SiegeClass(cls) : cls;
    }

    private RangedSiegeWeapon? FindEngine(Agent affector)
    {
        if (_engines is null)
        {
            _engines = [];
            for (int i = 0; i < Mission.ActiveMissionObjects.Count; i++)
                if (Mission.ActiveMissionObjects[i] is RangedSiegeWeapon weapon) _engines.Add(weapon);
        }
        for (int i = 0; i < _engines.Count; i++)
            if (_engines[i].PilotAgent == affector) return _engines[i];
        return null;
    }

    private readonly Dictionary<Team, string> _aiState = new();

    // Step 2 hit ledger, Roster vs Roster on humans, index [victimSide][missile 0/1][victimClass].
    private const int Parts = (int)BoneBodyPartType.NumOfBodyPartTypes;
    private readonly int[][][] _hitsLanded = NewLedger();
    private readonly int[][][] _hitsBlocked = NewLedger();
    private readonly int[][][] _hitsHeavy = NewLedger(); // landed hits ≥ HeavyHitFraction × victim max HP
    private readonly float[][][] _hitDamage = NewFloatLedger();
    private readonly float[][][] _hitAbsorbed = NewFloatLedger();
    private readonly int[][] _zones = [new int[Parts], new int[Parts]]; // landed hits per body part, per victim side
    private readonly int[] _riderHits = new int[2];                      // landed hits on mounted Roster humans
    private readonly int[] _mountHits = new int[2];                      // landed hits on mounts carrying a Roster rider
    private readonly int[][,] _fieldedTier = [new int[Classes, BattlePhases.TierBuckets], new int[Classes, BattlePhases.TierBuckets]];
    private readonly int[][,] _downTier = [new int[Classes, BattlePhases.TierBuckets], new int[Classes, BattlePhases.TierBuckets]];
    private readonly int[][] _killsByType = [new int[2], new int[2]];   // [killerSide][missile 0/1], Roster vs Roster
    private readonly int[][] _lastKillsByType = [new int[2], new int[2]];
    private readonly int[][] _ammo = [new int[Classes], new int[Classes]]; // consumable ammo carried by alive Roster
    private readonly int[][] _ammo0 = [new int[Classes], new int[Classes]];
    private readonly float[] _moraleSum = new float[2];
    private readonly int[] _moraleCount = new int[2];
    private readonly float[] _morale0 = [-1f, -1f];
    private readonly Dictionary<Agent, int> _hitsOn = new(1024); // landed enemy-Roster hits taken per Roster human
    private readonly int[][] _downHits = [new int[BattlePhases.DownHitBuckets], new int[BattlePhases.DownHitBuckets]]; // [side][hits taken before going down]

    private static int[][][] NewLedger() => [[new int[Classes], new int[Classes]], [new int[Classes], new int[Classes]]];
    private static float[][][] NewFloatLedger() => [[new float[Classes], new float[Classes]], [new float[Classes], new float[Classes]]];

    // TeamAIComponent.CurrentTactic is protected; null if the field is renamed (tactic then logged as "?").
    private static readonly HarmonyLib.AccessTools.FieldRef<TeamAIComponent, TacticComponent>? CurrentTactic =
        HarmonyLib.AccessTools.Field(typeof(TeamAIComponent), "_currentTactic") is { } field
            ? HarmonyLib.AccessTools.FieldRefAccess<TeamAIComponent, TacticComponent>(field)
            : null;
}
