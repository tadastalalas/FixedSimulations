using System;
using System.Reflection;
using FixedSimulations.Diagnostics;
using HarmonyLib;
using TaleWorlds.ModuleManager;

namespace FixedSimulations.Compat;

// Finds the members of a mod that may be missing. A WARN line says so when the mod is there but looks different.
internal static class OptionalMod
{
    // Without a module id a missing type is no reason for a warning.
    internal static Type? FindType(string? moduleId, string typeName)
    {
        // Optional mods are not referenced at build time.
#pragma warning disable BHA0003
        Type? type = AccessTools.TypeByName(typeName);
#pragma warning restore BHA0003
        if (type is null && moduleId is not null && ModuleHelper.IsModuleActive(moduleId)) FsLog.Warn($"{moduleId}: {typeName} was not found, its rules are not used.");
        return type;
    }

    // A switch of the mod's settings class, read live. Never on when it is missing.
    internal static Func<bool> Switch(Type? settings, string name)
    {
        if (settings is null) return Off;
        if (AccessTools.PropertyGetter(settings, name) is { } getter && getter.ReturnType == typeof(bool)) return AccessTools.MethodDelegate<Func<bool>>(getter);
        FsLog.Warn($"{settings.FullName}.{name} was not found, its rule is not used.");
        return Off;
    }

    internal static MethodInfo? FindMethod(Type? type, string name, params Type[] parameters)
    {
        if (type is null) return null;
        MethodInfo? method = AccessTools.Method(type, name, parameters);
        if (method is null) FsLog.Warn($"{type.FullName}.{name} was not found, its rule is not used.");
        return method;
    }

    private static bool Off() => false;
}
