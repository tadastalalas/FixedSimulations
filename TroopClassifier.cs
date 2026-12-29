using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace FixedSimulations;

internal enum TroopClass { MeleeInfantry, SpearInfantry, JavelinInfantry, FootArcher, MeleeCavalry, JavelinCavalry, HorseArcher }

internal readonly struct TroopProfile(TroopClass cls, int ammo, bool hasShield)
{
    internal readonly TroopClass Class = cls;
    internal readonly int Ammo = ammo;
    internal readonly bool HasShield = hasShield;
}

// Equipment-based classification, independent of RCM/RBM. Cached per CharacterObject.
internal static class TroopClassifier
{
    internal const int ClassCount = 7;

    private static readonly Dictionary<CharacterObject, TroopProfile> Cache = new();

    internal static TroopProfile Get(CharacterObject troop)
    {
        if (Cache.TryGetValue(troop, out TroopProfile cached)) return cached;
        TroopProfile built = Build(troop);
        Cache[troop] = built;
        return built;
    }

    internal static bool IsMissileClass(TroopClass c) =>
        c is TroopClass.FootArcher or TroopClass.JavelinInfantry or TroopClass.HorseArcher or TroopClass.JavelinCavalry;

    internal static bool IsCavalryClass(TroopClass c) =>
        c is TroopClass.MeleeCavalry or TroopClass.JavelinCavalry or TroopClass.HorseArcher;

    // No horses inside siege assaults: mounted classes fight as their foot equivalents.
    internal static TroopClass SiegeClass(TroopClass c) => c switch
    {
        TroopClass.HorseArcher => TroopClass.FootArcher,
        TroopClass.JavelinCavalry => TroopClass.JavelinInfantry,
        TroopClass.MeleeCavalry => TroopClass.MeleeInfantry,
        _ => c,
    };

    internal static string Name(TroopClass c) => c switch
    {
        TroopClass.MeleeInfantry => "Inf",
        TroopClass.SpearInfantry => "Spear",
        TroopClass.JavelinInfantry => "JavInf",
        TroopClass.FootArcher => "Archer",
        TroopClass.MeleeCavalry => "Cav",
        TroopClass.JavelinCavalry => "JavCav",
        TroopClass.HorseArcher => "HA",
        _ => "?",
    };

    internal static void Clear() => Cache.Clear();

        private static TroopProfile Build(CharacterObject troop)
    {
        Equipment equipment = troop.Equipment;
        WeaponComponentData? launcher = null;
        bool hasThrown = false, hasPolearm = false, hasShield = false;
        int thrownAmmo = 0;
        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
        {
            WeaponComponentData? data = equipment[slot].Item?.WeaponComponent?.PrimaryWeapon;
            if (data is null) continue;
            if (data.IsShield) { hasShield = true; continue; }
            if (data.WeaponClass is WeaponClass.Javelin or WeaponClass.ThrowingAxe or WeaponClass.ThrowingKnife)
            {
                hasThrown = true;
                thrownAmmo += data.MaxDataValue;
                continue;
            }
            if (data.IsRangedWeapon && !data.IsAmmo) { launcher ??= data; continue; }
            if (data.IsPolearm) hasPolearm = true;
        }
        int launcherAmmo = 0;
        if (launcher is not null)
        {
            // Ammo stacks are matched by the launcher's AmmoClass; flag-based detection misses
            // sling stones, whose items carry thrown-weapon usage flags.
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot <= EquipmentIndex.Weapon3; slot++)
            {
                WeaponComponentData? data = equipment[slot].Item?.WeaponComponent?.PrimaryWeapon;
                if (data is not null && data.WeaponClass == launcher.AmmoClass) launcherAmmo += data.MaxDataValue;
            }
        }
        bool mounted = troop.IsMounted;
        TroopClass cls =
            mounted && launcher is not null ? TroopClass.HorseArcher
            : mounted && hasThrown ? TroopClass.JavelinCavalry
            : mounted ? TroopClass.MeleeCavalry
            : launcher is not null ? TroopClass.FootArcher
            : hasThrown ? TroopClass.JavelinInfantry
            : hasPolearm ? TroopClass.SpearInfantry
            : TroopClass.MeleeInfantry;
        return new TroopProfile(cls, launcher is not null ? launcherAmmo : thrownAmmo, hasShield);
    }
}