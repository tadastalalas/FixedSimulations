using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;
using FixedSimulations.Patches;
using FixedSimulations.Simulation;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Missions;

// FS-FEATURE: counts the hits between AI troops in the player's real battles for Simulation\BattleLearning.cs | gate: setting:LearnFromBattles
// Only counting during the battle; the damage model is asked once per troop pair after it. The predictions come from the raw damage tables and
// the raw max HP, never from learned values: what was learned must not feed itself.
internal sealed class BattleRecorder : MissionBehavior
{
    private readonly string _battle;
    private readonly bool _isSiege;
    private readonly BattleTally _tally = new();
    private readonly Dictionary<(CharacterObject Striker, CharacterObject Struck), PairHits> _pairs = new();
    private readonly Dictionary<(PartyBase Party, CharacterObject Troop), int> _maxHp = new();
    private readonly Dictionary<(CharacterObject?, CharacterObject, CharacterObject, StrikeKind), float> _bonuses = new();
    private DamageModel _model;
    private bool _started;

    public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;

    internal BattleRecorder(MapEvent mapEvent)
    {
        _isSiege = mapEvent.IsSiegeAssault;
        // The walls and the lord's hall are two battles of one map event.
        _battle = _isSiege ? $"{BattleContext.Key(mapEvent)}:{mapEvent.MapEventSettlement?.CurrentSiegeState}" : BattleContext.Key(mapEvent);
    }

    // The first tick, not AfterStart: every mod has made its patches for this mission by then.
    public override void OnMissionTick(float dt)
    {
        if (_started) return;
        _started = true;
        _model = SimulationHitRcmPatches.ActiveModel;
        BattleLearning.UseSetup(CombatSetup.Describe(_model), _model);
    }

    public override void OnScoreHit(Agent affectedAgent, Agent affectorAgent, WeaponComponentData attackerWeapon, bool isBlocked, bool isSiegeEngineHit,
        in Blow blow, in AttackCollisionData collisionData, float damagedHp, float hitDistance, float shotDifficulty)
    {
        // Horse charges, kicks and shield bashes are not the weapon hits a simulated battle is made of.
        if (isSiegeEngineHit || collisionData.IsHorseCharge || collisionData.IsAlternativeAttack || collisionData.IsFallDamage) return;
        if (TroopOf(affectorAgent) is not { } striker || TroopOf(affectedAgent) is not { } struck || !affectedAgent.IsEnemyOf(affectorAgent)) return;
        if (affectedAgent.Origin.BattleCombatant is not PartyBase struckParty || affectorAgent.Origin.BattleCombatant is not PartyBase) return;
        if (blow.IsMissile)
        {
            if (attackerWeapon is null || RealBattleLog.IsSiegeAmmo(attackerWeapon.WeaponClass)) return; // left the siege engine after the shot
            CountShield(struck, isBlocked);
        }
        // Simulated cavalry gets its speed from the charge bonus, so riders would count twice.
        if (isBlocked || (!blow.IsMissile && affectorAgent.HasMount)) return;

        // The difficulty lowers the damage the player's own troops take. Simulated hits get the same factor from the game later on.
        float difficulty = Mission.GetDamageMultiplierOfCombatDifficulty(affectedAgent, affectorAgent);
        if (difficulty <= 0f) return;

        // Simulated hits get the bonuses of their own captains and banners, so the ones of this battle come out of the real hits.
        float damage = blow.InflictedDamage / difficulty;
        if (ModSettings.CaptainBonuses)
        {
            float bonus = StrikeBonuses.RealDamageFactor(_bonuses, affectorAgent, affectedAgent, striker, struck, blow.IsMissile, damage);
            if (bonus <= 0f) return;
            damage /= bonus;
        }

        (CharacterObject, CharacterObject) key = (striker, struck);
        if (!_pairs.TryGetValue(key, out PairHits? pair)) _pairs[key] = pair = new PairHits();
        if (blow.IsMissile)
        {
            pair.MissileHits++;
            pair.MissileDamage += damage;
        }
        else
        {
            pair.MeleeHits++;
            pair.MeleeDamage += damage;
        }
        CountHealth(affectedAgent, struck, struckParty);
    }

    public override void OnRemoveBehavior()
    {
        base.OnRemoveBehavior();
        // No result = the player left or loaded a save in the middle: that battle never happened.
        if (!_started || !ModSettings.LearnFromBattles || Mission.MissionResult is not { BattleResolved: true }) return;
        Predict();
        // A bridge to a combat mod failed on the way: the predictions do not belong to one model.
        if (SimulationHitRcmPatches.ActiveModel == _model) BattleLearning.Learn(_battle, _tally);
    }

    // AI-controlled troops only: no heroes, no player, no horses.
    private static CharacterObject? TroopOf(Agent? agent) =>
        agent is { IsHuman: true, IsMainAgent: false, IsPlayerControlled: false, Origin: not null } && agent.Character is CharacterObject { IsHero: false } troop ? troop : null;

    // The same groups as BattlePhases.IsMissileBlocked.
    private void CountShield(CharacterObject struck, bool blocked)
    {
        TroopProfile profile = TroopClassifier.Get(struck);
        if (!profile.HasShield) return;
        if (TroopClassifier.IsCavalryClass(_isSiege ? TroopClassifier.SiegeClass(profile.Class) : profile.Class))
        {
            _tally.MountedMissiles++;
            if (blocked) _tally.MountedBlocked++;
        }
        else
        {
            _tally.FootMissiles++;
            if (blocked) _tally.FootBlocked++;
        }
    }

    private void CountHealth(Agent agent, CharacterObject troop, PartyBase party)
    {
        (PartyBase, CharacterObject) key = (party, troop);
        if (!_maxHp.TryGetValue(key, out int predicted)) _maxHp[key] = predicted = SimulationHealthPatches.MissionMaxHitPoints(troop, party.MobileParty, _isSiege);
        _tally.HealthReal += agent.HealthLimit;
        _tally.HealthPredicted += predicted;
        _tally.HealthHits++;
    }

    // The model knows one weapon per striker. Hits with the other kind (archers in melee) have nothing to be compared with.
    private void Predict()
    {
        foreach (KeyValuePair<(CharacterObject Striker, CharacterObject Struck), PairHits> entry in _pairs)
        {
            if (SimulationHitRcmPatches.ZoneTableFor(entry.Key.Striker, entry.Key.Struck) is not { } table || table.Model != _model) continue;
            PairHits pair = entry.Value;
            if (table.IsMissile)
            {
                _tally.MissileReal += pair.MissileDamage;
                _tally.MissilePredicted += (double)table.RiderMean * pair.MissileHits;
                _tally.MissileHits += pair.MissileHits;
            }
            else
            {
                _tally.MeleeReal += pair.MeleeDamage;
                _tally.MeleePredicted += (double)table.RiderMean * pair.MeleeHits;
                _tally.MeleeHits += pair.MeleeHits;
            }
        }
    }
}
