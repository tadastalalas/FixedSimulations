using System;
using System.Collections.Generic;
using System.Reflection;
using FixedSimulations.Core;
using FixedSimulations.Diagnostics;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.Core;

namespace FixedSimulations.Compat;

// FS-FEATURE: Simulated tournaments are fought with the sharp weapons of RBM Tournament | gate: RBM loaded and its Tournament module on
// The rule of TournamentFightMissionControllerPatch.PrepareForMatch (RBM 4.8.6) for its main tournament (tier 5), the only one lords
// join there: axes and maces, two-handed weapons or swinging polearms, shields of the town's culture, a noble bow with piercing arrows.
// Lances, throwing weapons and crossbows stay blunt.
internal static class RbmTournamentBridge
{
    private const ItemObject.ItemTiers MainTournamentTier = ItemObject.ItemTiers.Tier5;
    private const string BowId = "noble_bow";
    private const string ArrowsId = "piercing_arrows";
    private static readonly List<ItemObject> OneHanded = [];
    private static readonly List<ItemObject> TwoHanded = [];
    private static readonly List<ItemObject> Shields = [];
    private static bool _resolved;
    private static FieldInfo? _enabled;

    internal static bool IsActive
    {
        get
        {
            if (!_resolved) Resolve();
            return _enabled is not null && (bool)_enabled.GetValue(null);
        }
    }

    private static void Resolve()
    {
        _resolved = true;
        // RBM is optional and not referenced at build time.
#pragma warning disable BHA0003
        Type? config = AccessTools.TypeByName("RBMConfig.RBMConfig");
#pragma warning restore BHA0003
        if (config is null) return;
        FieldInfo? field = AccessTools.Field(config, "rbmTournamentEnabled");
        if (field is not null && field.IsStatic && field.FieldType == typeof(bool)) _enabled = field;
        else FsLog.Warn("RBM Tournament: its switch was not found, simulated tournaments use blunt weapons.");
    }

    // Once per tournament: the weapons this town can hand out.
    internal static void CollectWeapons(CultureObject culture)
    {
        Clear();
        foreach (ItemObject item in Items.All)
        {
            if (item.IsCraftedByPlayer || item.Culture != culture || item.Tier != MainTournamentTier) continue;
            switch (item.Type)
            {
                case ItemObject.ItemTypeEnum.Shield:
                    Shields.Add(item);
                    break;
                case ItemObject.ItemTypeEnum.OneHandedWeapon when item.PrimaryWeapon?.WeaponClass is WeaponClass.OneHandedAxe or WeaponClass.Mace:
                    OneHanded.Add(item);
                    break;
                case ItemObject.ItemTypeEnum.TwoHandedWeapon:
                case ItemObject.ItemTypeEnum.Polearm when item.PrimaryWeapon?.SwingDamage > 0:
                    TwoHanded.Add(item);
                    break;
            }
        }
    }

    internal static void Clear()
    {
        OneHanded.Clear();
        TwoHanded.Clear();
        Shields.Clear();
    }

    // Once per match: every team gets the same weapons.
    internal static void Arm(Equipment[] sets, int teamSize)
    {
        ItemObject? oneHanded = Pick(OneHanded), twoHanded = Pick(TwoHanded), shield = Pick(Shields);
        ItemObject? bow = Game.Current.ObjectManager.GetObject<ItemObject>(BowId), arrows = Game.Current.ObjectManager.GetObject<ItemObject>(ArrowsId);
        bool noShields = teamSize <= Balance.RbmNoShieldTeamSize && MBRandom.RandomFloat >= Balance.RbmNoShieldChance;
        for (int i = 0; i < sets.Length; i++)
        {
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
            {
                ItemObject? item = sets[i][slot].Item;
                if (item is null) continue;
                if (item.Type == ItemObject.ItemTypeEnum.Shield && noShields)
                {
                    sets[i][slot] = EquipmentElement.Invalid;
                    continue;
                }
                ItemObject? sharp = item.Type switch
                {
                    ItemObject.ItemTypeEnum.OneHandedWeapon => oneHanded,
                    ItemObject.ItemTypeEnum.TwoHandedWeapon => twoHanded,
                    ItemObject.ItemTypeEnum.Shield => shield,
                    ItemObject.ItemTypeEnum.Bow => bow,
                    ItemObject.ItemTypeEnum.Arrows => arrows,
                    _ => null,
                };
                if (sharp is not null) sets[i][slot] = new EquipmentElement(sharp);
            }
        }
    }

    private static ItemObject? Pick(List<ItemObject> items) => items.Count == 0 ? null : items[MBRandom.RandomInt(items.Count)];
}
