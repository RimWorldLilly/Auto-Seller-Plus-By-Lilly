using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using RWASFilterLib;
using RWAutoSell;
using RWASWidgets;
using UnityEngine;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Configurable fallback value for Auto Seller's shared settlement settings.
/// A value already stored in a save is still loaded normally by Auto Seller.
/// </summary>
public sealed class AutoSellerPlusSettings : ModSettings
{
    public bool DefaultShareSettlementSettings;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(
            ref DefaultShareSettlementSettings,
            "DefaultShareSettlementSettings",
            false);
    }

    public void Draw(Rect inRect)
    {
        const float checkboxHeight = 30f;
        Widgets.CheckboxLabeled(
            new Rect(0f, 0f, inRect.width, checkboxHeight),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettings").ToString(),
            ref DefaultShareSettlementSettings);

        Text.Font = GameFont.Tiny;
        Widgets.Label(
            new Rect(28f, checkboxHeight + 2f, inRect.width - 35f, 44f),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettingsDesc"));
        Text.Font = GameFont.Small;
    }
}

internal static class AutoSellerPlusWindowAccess
{
    private static readonly HashSet<int> reportedMapCompFallbackTiles = new();

    internal static readonly FieldInfo ColonyField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "Colony")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "Colony");

    internal static readonly FieldInfo RuleTypeBarField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "RuleTypeBar")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "RuleTypeBar");

    internal static readonly FieldInfo MainListField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "MainList")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "MainList");

    internal static readonly FieldInfo WaitInitField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "waitinit")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "waitinit");

    internal static ASTabBar.TabItemHandler CreateHandler(
        MainTabWindow_AutoSell instance,
        string methodName)
    {
        MethodInfo method = AccessTools.Method(typeof(MainTabWindow_AutoSell), methodName)
            ?? throw new MissingMethodException(typeof(MainTabWindow_AutoSell).FullName, methodName);

        return (ASTabBar.TabItemHandler)Delegate.CreateDelegate(
            typeof(ASTabBar.TabItemHandler),
            instance,
            method);
    }

    internal static List<Type> GetRuleTypes(Map map)
    {
        List<Type> ruleTypes =
            ASLibMod.GetSingleton?.GetBaseRules?.Distinct().ToList()
            ?? new List<Type>();

        // ASMapComp owns Auto Seller's normal settlement trading rules. Keep it
        // available even if a changed mod list caused the shared rule registry
        // to omit its type.
        if (map.GetComponent<ASMapComp>() != null &&
            !ruleTypes.Contains(typeof(ASMapComp)))
        {
            ruleTypes.Add(typeof(ASMapComp));
            if (reportedMapCompFallbackTiles.Add(map.Tile.tileId))
            {
                Log.Warning(
                    $"[Auto Seller Plus] Restored the built-in ASMapComp rule tab for settlement tile {map.Tile}; " +
                    "it was missing from Auto Seller's registered rule types.");
            }
        }

        return ruleTypes;
    }

    internal static Map? GetSelectedMap(MainTabWindow_AutoSell instance)
    {
        if (ColonyField.GetValue(instance) is not ASTabBar colonyBar ||
            colonyBar.CurrentIndex == -1)
        {
            return null;
        }

        return Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
    }


    private static Type? FindTypeByName(string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type? match = assembly.GetTypes().FirstOrDefault(type => type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
            catch (ReflectionTypeLoadException exception)
            {
                Type? match = exception.Types
                    .FirstOrDefault(type => type != null && type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
        }

        return null;
    }

    internal static Window? CreateImportWindow(IRuleComp ruleComp)
    {
        Type? dialogType = FindTypeByName("ASDialog_Import");

        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog type was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 &&
                       parameters[0].ParameterType.IsInstanceOfType(ruleComp);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog constructor was not found.");
            return null;
        }

        return constructor.Invoke(new object[] { ruleComp }) as Window;
    }

    internal static Texture2D? GetChainTexture()
    {
        Type? texturesType = FindTypeByName("ASTextures");
        FieldInfo? chainField = texturesType?.GetField(
            "Chain",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (chainField == null)
        {
            return null;
        }

        object? owner = chainField.IsStatic ? null : Activator.CreateInstance(texturesType!);
        return chainField.GetValue(owner) as Texture2D;
    }

    internal const int FallbackRuleTabValue = int.MaxValue;

    internal static ASTabBar CreateFallbackRuleTypeBar()
    {
        ASTabBar bar = new(new[]
        {
            new ASTab("RWAutoSell.TabTrading".Translate().ToString(), FallbackRuleTabValue, string.Empty)
        });
        bar.ForceSelectedByValue(FallbackRuleTabValue);
        return bar;
    }

    internal static Window? CreateSettlementSettingsWindow(Map map)
    {
        Type? dialogType = FindTypeByName("ASDialog_Behaviour");
        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog type ASDialog_Behaviour was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(map);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog constructor accepting Map was not found.");
            return null;
        }

        try
        {
            return constructor.Invoke(new object[] { map }) as Window;
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Could not open fallback settlement settings: {exception}");
            return null;
        }
    }

    internal static void RequestRuleTabRebuild(MainTabWindow_AutoSell instance)
    {
        try
        {
            MethodInfo? refresh = AccessTools.Method(typeof(MainTabWindow_AutoSell), "RefreshCurrent");
            refresh?.Invoke(instance, null);
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Manual rule-tab reinitialization failed: {exception}");
        }
    }

    internal static void ShowNoRulesMessage(Rect inRect)
    {
        Widgets.Label(
            new Rect(inRect.x + 20f, inRect.y + 20f, Math.Max(0f, inRect.width - 40f), 42f),
            Translator.Translate("AutoSellerPlus_NoAvailableRulesForSettlement"));
    }
}

/// <summary>
/// Rebuilds the Auto Seller tabs from the maps and rule components that actually
/// exist in the loaded world. This avoids null component dereferences and
/// duplicate-priority failures after the active mod list has changed.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "InitDia")]
internal static class AutoSellerPlusSafeAutoSellInitializationPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        if (!ASLibMod.Initialised)
        {
            return true;
        }

        try
        {
            var colonyTabs = new List<ASTab>();
            PlanetTile selectedTile = -1;
            Map? currentMap = Find.CurrentMap;

            foreach (MapParent mapParent in Find.WorldObjects.MapParents)
            {
                if (!mapParent.HasMap ||
                    (mapParent.Faction != null && !mapParent.Faction.IsPlayer))
                {
                    continue;
                }

                Map? map = mapParent.Map;
                if (map == null)
                {
                    continue;
                }

                colonyTabs.Add(new ASTab(
                    mapParent.LabelCap,
                    map.Tile,
                    map.Tile.tileId,
                    string.Empty));

                if (currentMap == map || selectedTile == -1)
                {
                    selectedTile = map.Tile;
                }
            }

            ASTabBar colonyBar = new(colonyTabs.ToArray());
            ASTabBar ruleTypeBar = new(Array.Empty<ASTab>());

            AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            colonyBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "RefreshCurrent");

            if (selectedTile != -1)
            {
                colonyBar.ForceSelectedByTile(selectedTile);
                AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
            }
            else
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            }

            return false;
        }
        catch (Exception exception)
        {
            Log.Error($"Auto Seller Plus could not rebuild the Auto Sell window after loading: {exception}");

            AutoSellerPlusWindowAccess.ColonyField.SetValue(
                __instance,
                new ASTabBar(Array.Empty<ASTab>()));
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);
            return false;
        }
    }
}

/// <summary>
/// Rebuild rule tabs for the selected settlement only. Components available on
/// another map must not create tabs that point to missing components here.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "RefreshCurrent")]
internal static class AutoSellerPlusSettlementRuleTabsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                colonyBar.CurrentIndex == -1)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                Log.Warning(
                    $"[Auto Seller Plus] No loaded map found for selected settlement tile {colonyBar.CurrentTile}; keeping fallback UI.");
                return false;
            }

            List<Type> baseRules = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            var ruleTabs = new List<(int Priority, int OriginalIndex, ASTab Tab)>();

            for (int index = 0; index < baseRules.Count; index++)
            {
                Type ruleType = baseRules[index];
                try
                {
                    if (map.GetComponent(ruleType) is not IRuleComp ruleComp)
                    {
                        continue;
                    }

                    ruleTabs.Add((
                        ruleComp.Priority,
                        index,
                        new ASTab(ruleComp.TabName, index, string.Empty)));
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        $"[Auto Seller Plus] Skipped rule component '{ruleType.FullName}' on settlement tile {map.Tile}: {exception}");
                }
            }

            var orderedTabs = ruleTabs
                .OrderBy(entry => entry.Priority)
                .ThenBy(entry => entry.OriginalIndex)
                .ToArray();

            ASTabBar ruleTypeBar = orderedTabs.Length > 0
                ? new ASTabBar(orderedTabs.Select(entry => entry.Tab).ToArray())
                : AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();

            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);

            if (orderedTabs.Length > 0)
            {
                ruleTypeBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "ChangeList");
                ruleTypeBar.ForceSelectedByValue(orderedTabs[0].OriginalIndex);
            }
            else
            {
                Log.Warning(
                    $"[Auto Seller Plus] No usable rule components for settlement tile {map.Tile}. " +
                    $"Registered types: {baseRules.Count} ({string.Join(", ", baseRules.Select(type => type.FullName))}); " +
                    $"ASMapComp present: {map.GetComponent<ASMapComp>() != null}. " +
                    "Fallback tab, toolbar, and empty list area will remain available.");
            }

            Log.Message(
                $"[Auto Seller Plus] Rebuilt Auto Seller rule tabs for settlement tile {map.Tile}: " +
                $"{orderedTabs.Length}/{baseRules.Count} available components. " +
                $"Types: {string.Join(", ", orderedTabs.Select(entry => entry.Tab.Label))}.");
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Error($"[Auto Seller Plus] Rule-tab rebuild failed; fallback UI retained: {exception}");
        }

        return false;
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using RWASFilterLib;
using RWAutoSell;
using RWASWidgets;
using UnityEngine;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Configurable fallback value for Auto Seller's shared settlement settings.
/// A value already stored in a save is still loaded normally by Auto Seller.
/// </summary>
public sealed class AutoSellerPlusSettings : ModSettings
{
    public bool DefaultShareSettlementSettings;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(
            ref DefaultShareSettlementSettings,
            "DefaultShareSettlementSettings",
            false);
    }

    public void Draw(Rect inRect)
    {
        const float checkboxHeight = 30f;
        Widgets.CheckboxLabeled(
            new Rect(0f, 0f, inRect.width, checkboxHeight),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettings").ToString(),
            ref DefaultShareSettlementSettings);

        Text.Font = GameFont.Tiny;
        Widgets.Label(
            new Rect(28f, checkboxHeight + 2f, inRect.width - 35f, 44f),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettingsDesc"));
        Text.Font = GameFont.Small;
    }
}

internal static class AutoSellerPlusWindowAccess
{
    private static readonly HashSet<int> reportedMapCompFallbackTiles = new();

    internal static readonly FieldInfo ColonyField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "Colony")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "Colony");

    internal static readonly FieldInfo RuleTypeBarField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "RuleTypeBar")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "RuleTypeBar");

    internal static readonly FieldInfo MainListField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "MainList")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "MainList");

    internal static readonly FieldInfo WaitInitField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "waitinit")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "waitinit");

    internal static ASTabBar.TabItemHandler CreateHandler(
        MainTabWindow_AutoSell instance,
        string methodName)
    {
        MethodInfo method = AccessTools.Method(typeof(MainTabWindow_AutoSell), methodName)
            ?? throw new MissingMethodException(typeof(MainTabWindow_AutoSell).FullName, methodName);

        return (ASTabBar.TabItemHandler)Delegate.CreateDelegate(
            typeof(ASTabBar.TabItemHandler),
            instance,
            method);
    }

    internal static List<Type> GetRuleTypes(Map map)
    {
        List<Type> ruleTypes =
            ASLibMod.GetSingleton?.GetBaseRules?.Distinct().ToList()
            ?? new List<Type>();

        // ASMapComp owns Auto Seller's normal settlement trading rules. Keep it
        // available even if a changed mod list caused the shared rule registry
        // to omit its type.
        if (map.GetComponent<ASMapComp>() != null &&
            !ruleTypes.Contains(typeof(ASMapComp)))
        {
            ruleTypes.Add(typeof(ASMapComp));
            if (reportedMapCompFallbackTiles.Add(map.Tile.tileId))
            {
                Log.Warning(
                    $"[Auto Seller Plus] Restored the built-in ASMapComp rule tab for settlement tile {map.Tile}; " +
                    "it was missing from Auto Seller's registered rule types.");
            }
        }

        return ruleTypes;
    }

    internal static Map? GetSelectedMap(MainTabWindow_AutoSell instance)
    {
        if (ColonyField.GetValue(instance) is not ASTabBar colonyBar ||
            colonyBar.CurrentIndex == -1)
        {
            return null;
        }

        return Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
    }


    private static Type? FindTypeByName(string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type? match = assembly.GetTypes().FirstOrDefault(type => type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
            catch (ReflectionTypeLoadException exception)
            {
                Type? match = exception.Types
                    .FirstOrDefault(type => type != null && type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
        }

        return null;
    }

    internal static Window? CreateImportWindow(IRuleComp ruleComp)
    {
        Type? dialogType = FindTypeByName("ASDialog_Import");

        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog type was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 &&
                       parameters[0].ParameterType.IsInstanceOfType(ruleComp);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog constructor was not found.");
            return null;
        }

        return constructor.Invoke(new object[] { ruleComp }) as Window;
    }

    internal static Texture2D? GetChainTexture()
    {
        Type? texturesType = FindTypeByName("ASTextures");
        FieldInfo? chainField = texturesType?.GetField(
            "Chain",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (chainField == null)
        {
            return null;
        }

        object? owner = chainField.IsStatic ? null : Activator.CreateInstance(texturesType!);
        return chainField.GetValue(owner) as Texture2D;
    }

    internal const int FallbackRuleTabValue = int.MaxValue;

    internal static ASTabBar CreateFallbackRuleTypeBar()
    {
        ASTabBar bar = new(new[]
        {
            new ASTab("RWAutoSell.TabTrading".Translate().ToString(), FallbackRuleTabValue, string.Empty)
        });
        bar.ForceSelectedByValue(FallbackRuleTabValue);
        return bar;
    }

    internal static Window? CreateSettlementSettingsWindow(Map map)
    {
        Type? dialogType = FindTypeByName("ASDialog_Behaviour");
        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog type ASDialog_Behaviour was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(map);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog constructor accepting Map was not found.");
            return null;
        }

        try
        {
            return constructor.Invoke(new object[] { map }) as Window;
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Could not open fallback settlement settings: {exception}");
            return null;
        }
    }

    internal static void RequestRuleTabRebuild(MainTabWindow_AutoSell instance)
    {
        try
        {
            MethodInfo? refresh = AccessTools.Method(typeof(MainTabWindow_AutoSell), "RefreshCurrent");
            refresh?.Invoke(instance, null);
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Manual rule-tab reinitialization failed: {exception}");
        }
    }

    internal static void ShowNoRulesMessage(Rect inRect)
    {
        Widgets.Label(
            new Rect(inRect.x + 20f, inRect.y + 20f, Math.Max(0f, inRect.width - 40f), 42f),
            Translator.Translate("AutoSellerPlus_NoAvailableRulesForSettlement"));
    }
}

/// <summary>
/// Rebuilds the Auto Seller tabs from the maps and rule components that actually
/// exist in the loaded world. This avoids null component dereferences and
/// duplicate-priority failures after the active mod list has changed.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "InitDia")]
internal static class AutoSellerPlusSafeAutoSellInitializationPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        if (!ASLibMod.Initialised)
        {
            return true;
        }

        try
        {
            var colonyTabs = new List<ASTab>();
            PlanetTile selectedTile = -1;
            Map? currentMap = Find.CurrentMap;

            foreach (MapParent mapParent in Find.WorldObjects.MapParents)
            {
                if (!mapParent.HasMap ||
                    (mapParent.Faction != null && !mapParent.Faction.IsPlayer))
                {
                    continue;
                }

                Map? map = mapParent.Map;
                if (map == null)
                {
                    continue;
                }

                colonyTabs.Add(new ASTab(
                    mapParent.LabelCap,
                    map.Tile,
                    map.Tile.tileId,
                    string.Empty));

                if (currentMap == map || selectedTile == -1)
                {
                    selectedTile = map.Tile;
                }
            }

            ASTabBar colonyBar = new(colonyTabs.ToArray());
            ASTabBar ruleTypeBar = new(Array.Empty<ASTab>());

            AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            colonyBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "RefreshCurrent");

            if (selectedTile != -1)
            {
                colonyBar.ForceSelectedByTile(selectedTile);
                AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
            }
            else
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            }

            return false;
        }
        catch (Exception exception)
        {
            Log.Error($"Auto Seller Plus could not rebuild the Auto Sell window after loading: {exception}");

            AutoSellerPlusWindowAccess.ColonyField.SetValue(
                __instance,
                new ASTabBar(Array.Empty<ASTab>()));
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);
            return false;
        }
    }
}

/// <summary>
/// Rebuild rule tabs for the selected settlement only. Components available on
/// another map must not create tabs that point to missing components here.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "RefreshCurrent")]
internal static class AutoSellerPlusSettlementRuleTabsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                colonyBar.CurrentIndex == -1)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                Log.Warning(
                    $"[Auto Seller Plus] No loaded map found for selected settlement tile {colonyBar.CurrentTile}; keeping fallback UI.");
                return false;
            }

            List<Type> baseRules = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            var ruleTabs = new List<(int Priority, int OriginalIndex, ASTab Tab)>();

            for (int index = 0; index < baseRules.Count; index++)
            {
                Type ruleType = baseRules[index];
                try
                {
                    if (map.GetComponent(ruleType) is not IRuleComp ruleComp)
                    {
                        continue;
                    }

                    ruleTabs.Add((
                        ruleComp.Priority,
                        index,
                        new ASTab(ruleComp.TabName, index, string.Empty)));
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        $"[Auto Seller Plus] Skipped rule component '{ruleType.FullName}' on settlement tile {map.Tile}: {exception}");
                }
            }

            var orderedTabs = ruleTabs
                .OrderBy(entry => entry.Priority)
                .ThenBy(entry => entry.OriginalIndex)
                .ToArray();

            ASTabBar ruleTypeBar = orderedTabs.Length > 0
                ? new ASTabBar(orderedTabs.Select(entry => entry.Tab).ToArray())
                : AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();

            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);

            if (orderedTabs.Length > 0)
            {
                ruleTypeBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "ChangeList");
                ruleTypeBar.ForceSelectedByValue(orderedTabs[0].OriginalIndex);
            }
            else
            {
                Log.Warning(
                    $"[Auto Seller Plus] No usable rule components for settlement tile {map.Tile}. " +
                    $"Registered types: {baseRules.Count} ({string.Join(", ", baseRules.Select(type => type.FullName))}); " +
                    $"ASMapComp present: {map.GetComponent<ASMapComp>() != null}. " +
                    "Fallback tab, toolbar, and empty list area will remain available.");
            }

            Log.Message(
                $"[Auto Seller Plus] Rebuilt Auto Seller rule tabs for settlement tile {map.Tile}: " +
                $"{orderedTabs.Length}/{baseRules.Count} available components. " +
                $"Types: {string.Join(", ", orderedTabs.Select(entry => entry.Tab.Label))}.");
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Error($"[Auto Seller Plus] Rule-tab rebuild failed; fallback UI retained: {exception}");
        }

        return false;
    }
}

}

/// <summary>
/// A rule component can be absent on one settlement after mod-list changes.
/// Do not pass a null component into ASMainTabList.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "ChangeList")]
internal static class AutoSellerPlusSafeChangeListPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is not ASTabBar ruleBar)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            int ruleIndex = ruleBar.CurrentIndex;
            if (colonyBar.CurrentIndex == -1 || ruleIndex < 0)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            List<Type> ruleTypes = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            if (ruleIndex >= ruleTypes.Count)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            IRuleComp? comp = map.GetComponent(ruleTypes[ruleIndex]) as IRuleComp;
            AutoSellerPlusWindowAccess.MainListField.SetValue(
                __instance,
                comp == null ? null : new ASMainTabList(comp, map));
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Warning($"Auto Seller Plus could not select the current settlement's rule list: {exception}");
        }

        return false;
    }
}

/// <summary>
/// Draw Auto Seller's action/options buttons using the same settlement-specific
/// rule-type lookup as the repaired tab list. This also supports the fallback
/// ASMapComp tab when the rule registry omitted it after a mod-list change.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), nameof(MainTabWindow_AutoSell.TopButtonBar))]
internal static class AutoSellerPlusSafeTopButtonBarPatch
{
    [HarmonyPrefix]
    private static bool Prefix(
        MainTabWindow_AutoSell __instance,
        Rect inRect,
        ref float __result)
    {
        Rect createRect = new(
            inRect.x + 10f,
            inRect.y,
            MainTabWindow_AutoSell.ButtonSize.x,
            MainTabWindow_AutoSell.ButtonSize.y);

        Text.Font = GameFont.Small;
        GUI.color = Color.white;

        Map? map = AutoSellerPlusWindowAccess.GetSelectedMap(__instance);
        int selectedRuleValue =
            AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is ASTabBar ruleBar
                ? ruleBar.CurrentIndex
                : AutoSellerPlusWindowAccess.FallbackRuleTabValue;

        IRuleComp? ruleComp = null;
        if (map != null && selectedRuleValue != AutoSellerPlusWindowAccess.FallbackRuleTabValue)
        {
            List<Type> ruleTypes = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            if (selectedRuleValue >= 0 && selectedRuleValue < ruleTypes.Count)
            {
                ruleComp = map.GetComponent(ruleTypes[selectedRuleValue]) as IRuleComp;
            }
        }

        if (ruleComp != null && map != null)
        {
            Rect chainRect = new(
                inRect.x + 10f,
                createRect.yMax + 10f,
                30f,
                30f);
            Rect additionalRect = new(
                createRect.xMax + 10f,
                createRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);

            if (Widgets.ButtonText(
                    createRect,
                    "RWAutoSell.CreateRuleShort".Translate(),
                    true, true, true, null))
            {
                ASLibMod.SetActive<IRuleComp>(ruleComp);
                Find.WindowStack.Add(new ASRuleNodesDialog(map, ruleComp, false));
            }

            if (ruleComp.AdditonalName != string.Empty &&
                Widgets.ButtonText(additionalRect, ruleComp.AdditonalName, true, true, true, null))
            {
                Window? additionalWindow = ruleComp.AdditionalWindow();
                if (additionalWindow != null)
                {
                    Find.WindowStack.Add(additionalWindow);
                }
            }

            Rect optionRect = new(
                inRect.xMax - MainTabWindow_AutoSell.ButtonSize.x,
                inRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);
            Rect importRect = new(
                optionRect.x - MainTabWindow_AutoSell.ButtonSize.x - 10f,
                inRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);

            if (ruleComp.OptionName != string.Empty &&
                Widgets.ButtonText(optionRect, ruleComp.OptionName, true, true, true, null))
            {
                Window? optionsWindow = ruleComp.OptionsWindow();
                if (optionsWindow != null)
                {
                    Find.WindowStack.Add(optionsWindow);
                }
            }

            if (Widgets.ButtonText(
                    importRect,
                    "RWAutoSell.Import".Translate(),
                    true, true, true, null))
            {
                Window? importWindow = AutoSellerPlusWindowAccess.CreateImportWindow(ruleComp);
                if (importWindow != null)
                {
                    Find.WindowStack.Add(importWindow);
                }
            }

            Texture2D? chainTexture = AutoSellerPlusWindowAccess.GetChainTexture();
            if (ruleComp.ChainsAllowed &&
                chainTexture != null &&
                Widgets.ButtonImage(chainRect, chainTexture, true, null))
            {
                Find.WindowStack.Add(new ASRuleNodesDialog(map, ruleComp, true));
            }

            __result = ruleComp.ChainsAllowed ? chainRect.yMax : createRect.yMax;
            return false;
        }

        // The selected settlement has no usable IRuleComp. Keep the whole
        // toolbar visible, but disable actions that would otherwise mutate
        // nonexistent rule data. The settlement behaviour window remains
        // independently accessible through reflection.
        float buttonWidth = MainTabWindow_AutoSell.ButtonSize.x;
        float buttonHeight = MainTabWindow_AutoSell.ButtonSize.y;
        Rect saveRect = new(createRect.xMax + 8f, inRect.y, 118f, buttonHeight);
        Rect loadRect = new(saveRect.xMax + 8f, inRect.y, 118f, buttonHeight);
        Rect optionRectFallback = new(
            inRect.xMax - buttonWidth,
            inRect.y,
            buttonWidth,
            buttonHeight);
        Rect importRectFallback = new(
            optionRectFallback.x - buttonWidth - 8f,
            inRect.y,
            buttonWidth,
            buttonHeight);

        bool previousEnabled = GUI.enabled;
        GUI.enabled = false;
        Widgets.ButtonText(createRect, "RWAutoSell.CreateRuleShort".Translate());
        Widgets.ButtonText(saveRect, Translator.Translate("AutoSellerPlus_SaveRules"));
        Widgets.ButtonText(loadRect, Translator.Translate("AutoSellerPlus_LoadRules"));
        Widgets.ButtonText(importRectFallback, "RWAutoSell.Import".Translate());
        GUI.enabled = previousEnabled;

        if (Widgets.ButtonText(
                optionRectFallback,
                "RWAutoSell.TradeBehaviour".Translate()))
        {
            if (map != null)
            {
                Window? settingsWindow = AutoSellerPlusWindowAccess.CreateSettlementSettingsWindow(map);
                if (settingsWindow != null)
                {
                    Find.WindowStack.Add(settingsWindow);
                }
                else
                {
                    Messages.Message(
                        Translator.Translate("AutoSellerPlus_SettingsUnavailable").ToString(),
                        MessageTypeDefOf.RejectInput);
                }
            }
        }

        Rect rebuildRect = new(inRect.x + 10f, inRect.y + buttonHeight + 6f, 150f, 30f);
        if (Widgets.ButtonText(rebuildRect, Translator.Translate("AutoSellerPlus_RebuildRules")))
        {
            AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
        }

        __result = rebuildRect.yMax;
        return false;
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using RWASFilterLib;
using RWAutoSell;
using RWASWidgets;
using UnityEngine;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Configurable fallback value for Auto Seller's shared settlement settings.
/// A value already stored in a save is still loaded normally by Auto Seller.
/// </summary>
public sealed class AutoSellerPlusSettings : ModSettings
{
    public bool DefaultShareSettlementSettings;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(
            ref DefaultShareSettlementSettings,
            "DefaultShareSettlementSettings",
            false);
    }

    public void Draw(Rect inRect)
    {
        const float checkboxHeight = 30f;
        Widgets.CheckboxLabeled(
            new Rect(0f, 0f, inRect.width, checkboxHeight),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettings").ToString(),
            ref DefaultShareSettlementSettings);

        Text.Font = GameFont.Tiny;
        Widgets.Label(
            new Rect(28f, checkboxHeight + 2f, inRect.width - 35f, 44f),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettingsDesc"));
        Text.Font = GameFont.Small;
    }
}

internal static class AutoSellerPlusWindowAccess
{
    private static readonly HashSet<int> reportedMapCompFallbackTiles = new();

    internal static readonly FieldInfo ColonyField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "Colony")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "Colony");

    internal static readonly FieldInfo RuleTypeBarField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "RuleTypeBar")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "RuleTypeBar");

    internal static readonly FieldInfo MainListField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "MainList")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "MainList");

    internal static readonly FieldInfo WaitInitField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "waitinit")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "waitinit");

    internal static ASTabBar.TabItemHandler CreateHandler(
        MainTabWindow_AutoSell instance,
        string methodName)
    {
        MethodInfo method = AccessTools.Method(typeof(MainTabWindow_AutoSell), methodName)
            ?? throw new MissingMethodException(typeof(MainTabWindow_AutoSell).FullName, methodName);

        return (ASTabBar.TabItemHandler)Delegate.CreateDelegate(
            typeof(ASTabBar.TabItemHandler),
            instance,
            method);
    }

    internal static List<Type> GetRuleTypes(Map map)
    {
        List<Type> ruleTypes =
            ASLibMod.GetSingleton?.GetBaseRules?.Distinct().ToList()
            ?? new List<Type>();

        // ASMapComp owns Auto Seller's normal settlement trading rules. Keep it
        // available even if a changed mod list caused the shared rule registry
        // to omit its type.
        if (map.GetComponent<ASMapComp>() != null &&
            !ruleTypes.Contains(typeof(ASMapComp)))
        {
            ruleTypes.Add(typeof(ASMapComp));
            if (reportedMapCompFallbackTiles.Add(map.Tile.tileId))
            {
                Log.Warning(
                    $"[Auto Seller Plus] Restored the built-in ASMapComp rule tab for settlement tile {map.Tile}; " +
                    "it was missing from Auto Seller's registered rule types.");
            }
        }

        return ruleTypes;
    }

    internal static Map? GetSelectedMap(MainTabWindow_AutoSell instance)
    {
        if (ColonyField.GetValue(instance) is not ASTabBar colonyBar ||
            colonyBar.CurrentIndex == -1)
        {
            return null;
        }

        return Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
    }


    private static Type? FindTypeByName(string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type? match = assembly.GetTypes().FirstOrDefault(type => type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
            catch (ReflectionTypeLoadException exception)
            {
                Type? match = exception.Types
                    .FirstOrDefault(type => type != null && type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
        }

        return null;
    }

    internal static Window? CreateImportWindow(IRuleComp ruleComp)
    {
        Type? dialogType = FindTypeByName("ASDialog_Import");

        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog type was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 &&
                       parameters[0].ParameterType.IsInstanceOfType(ruleComp);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog constructor was not found.");
            return null;
        }

        return constructor.Invoke(new object[] { ruleComp }) as Window;
    }

    internal static Texture2D? GetChainTexture()
    {
        Type? texturesType = FindTypeByName("ASTextures");
        FieldInfo? chainField = texturesType?.GetField(
            "Chain",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (chainField == null)
        {
            return null;
        }

        object? owner = chainField.IsStatic ? null : Activator.CreateInstance(texturesType!);
        return chainField.GetValue(owner) as Texture2D;
    }

    internal const int FallbackRuleTabValue = int.MaxValue;

    internal static ASTabBar CreateFallbackRuleTypeBar()
    {
        ASTabBar bar = new(new[]
        {
            new ASTab("RWAutoSell.TabTrading".Translate().ToString(), FallbackRuleTabValue, string.Empty)
        });
        bar.ForceSelectedByValue(FallbackRuleTabValue);
        return bar;
    }

    internal static Window? CreateSettlementSettingsWindow(Map map)
    {
        Type? dialogType = FindTypeByName("ASDialog_Behaviour");
        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog type ASDialog_Behaviour was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(map);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog constructor accepting Map was not found.");
            return null;
        }

        try
        {
            return constructor.Invoke(new object[] { map }) as Window;
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Could not open fallback settlement settings: {exception}");
            return null;
        }
    }

    internal static void RequestRuleTabRebuild(MainTabWindow_AutoSell instance)
    {
        try
        {
            MethodInfo? refresh = AccessTools.Method(typeof(MainTabWindow_AutoSell), "RefreshCurrent");
            refresh?.Invoke(instance, null);
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Manual rule-tab reinitialization failed: {exception}");
        }
    }

    internal static void ShowNoRulesMessage(Rect inRect)
    {
        Widgets.Label(
            new Rect(inRect.x + 20f, inRect.y + 20f, Math.Max(0f, inRect.width - 40f), 42f),
            Translator.Translate("AutoSellerPlus_NoAvailableRulesForSettlement"));
    }
}

/// <summary>
/// Rebuilds the Auto Seller tabs from the maps and rule components that actually
/// exist in the loaded world. This avoids null component dereferences and
/// duplicate-priority failures after the active mod list has changed.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "InitDia")]
internal static class AutoSellerPlusSafeAutoSellInitializationPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        if (!ASLibMod.Initialised)
        {
            return true;
        }

        try
        {
            var colonyTabs = new List<ASTab>();
            PlanetTile selectedTile = -1;
            Map? currentMap = Find.CurrentMap;

            foreach (MapParent mapParent in Find.WorldObjects.MapParents)
            {
                if (!mapParent.HasMap ||
                    (mapParent.Faction != null && !mapParent.Faction.IsPlayer))
                {
                    continue;
                }

                Map? map = mapParent.Map;
                if (map == null)
                {
                    continue;
                }

                colonyTabs.Add(new ASTab(
                    mapParent.LabelCap,
                    map.Tile,
                    map.Tile.tileId,
                    string.Empty));

                if (currentMap == map || selectedTile == -1)
                {
                    selectedTile = map.Tile;
                }
            }

            ASTabBar colonyBar = new(colonyTabs.ToArray());
            ASTabBar ruleTypeBar = new(Array.Empty<ASTab>());

            AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            colonyBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "RefreshCurrent");

            if (selectedTile != -1)
            {
                colonyBar.ForceSelectedByTile(selectedTile);
                AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
            }
            else
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            }

            return false;
        }
        catch (Exception exception)
        {
            Log.Error($"Auto Seller Plus could not rebuild the Auto Sell window after loading: {exception}");

            AutoSellerPlusWindowAccess.ColonyField.SetValue(
                __instance,
                new ASTabBar(Array.Empty<ASTab>()));
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);
            return false;
        }
    }
}

/// <summary>
/// Rebuild rule tabs for the selected settlement only. Components available on
/// another map must not create tabs that point to missing components here.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "RefreshCurrent")]
internal static class AutoSellerPlusSettlementRuleTabsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                colonyBar.CurrentIndex == -1)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                Log.Warning(
                    $"[Auto Seller Plus] No loaded map found for selected settlement tile {colonyBar.CurrentTile}; keeping fallback UI.");
                return false;
            }

            List<Type> baseRules = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            var ruleTabs = new List<(int Priority, int OriginalIndex, ASTab Tab)>();

            for (int index = 0; index < baseRules.Count; index++)
            {
                Type ruleType = baseRules[index];
                try
                {
                    if (map.GetComponent(ruleType) is not IRuleComp ruleComp)
                    {
                        continue;
                    }

                    ruleTabs.Add((
                        ruleComp.Priority,
                        index,
                        new ASTab(ruleComp.TabName, index, string.Empty)));
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        $"[Auto Seller Plus] Skipped rule component '{ruleType.FullName}' on settlement tile {map.Tile}: {exception}");
                }
            }

            var orderedTabs = ruleTabs
                .OrderBy(entry => entry.Priority)
                .ThenBy(entry => entry.OriginalIndex)
                .ToArray();

            ASTabBar ruleTypeBar = orderedTabs.Length > 0
                ? new ASTabBar(orderedTabs.Select(entry => entry.Tab).ToArray())
                : AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();

            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);

            if (orderedTabs.Length > 0)
            {
                ruleTypeBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "ChangeList");
                ruleTypeBar.ForceSelectedByValue(orderedTabs[0].OriginalIndex);
            }
            else
            {
                Log.Warning(
                    $"[Auto Seller Plus] No usable rule components for settlement tile {map.Tile}. " +
                    $"Registered types: {baseRules.Count} ({string.Join(", ", baseRules.Select(type => type.FullName))}); " +
                    $"ASMapComp present: {map.GetComponent<ASMapComp>() != null}. " +
                    "Fallback tab, toolbar, and empty list area will remain available.");
            }

            Log.Message(
                $"[Auto Seller Plus] Rebuilt Auto Seller rule tabs for settlement tile {map.Tile}: " +
                $"{orderedTabs.Length}/{baseRules.Count} available components. " +
                $"Types: {string.Join(", ", orderedTabs.Select(entry => entry.Tab.Label))}.");
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Error($"[Auto Seller Plus] Rule-tab rebuild failed; fallback UI retained: {exception}");
        }

        return false;
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using RWASFilterLib;
using RWAutoSell;
using RWASWidgets;
using UnityEngine;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Configurable fallback value for Auto Seller's shared settlement settings.
/// A value already stored in a save is still loaded normally by Auto Seller.
/// </summary>
public sealed class AutoSellerPlusSettings : ModSettings
{
    public bool DefaultShareSettlementSettings;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(
            ref DefaultShareSettlementSettings,
            "DefaultShareSettlementSettings",
            false);
    }

    public void Draw(Rect inRect)
    {
        const float checkboxHeight = 30f;
        Widgets.CheckboxLabeled(
            new Rect(0f, 0f, inRect.width, checkboxHeight),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettings").ToString(),
            ref DefaultShareSettlementSettings);

        Text.Font = GameFont.Tiny;
        Widgets.Label(
            new Rect(28f, checkboxHeight + 2f, inRect.width - 35f, 44f),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettingsDesc"));
        Text.Font = GameFont.Small;
    }
}

internal static class AutoSellerPlusWindowAccess
{
    private static readonly HashSet<int> reportedMapCompFallbackTiles = new();

    internal static readonly FieldInfo ColonyField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "Colony")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "Colony");

    internal static readonly FieldInfo RuleTypeBarField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "RuleTypeBar")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "RuleTypeBar");

    internal static readonly FieldInfo MainListField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "MainList")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "MainList");

    internal static readonly FieldInfo WaitInitField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "waitinit")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "waitinit");

    internal static ASTabBar.TabItemHandler CreateHandler(
        MainTabWindow_AutoSell instance,
        string methodName)
    {
        MethodInfo method = AccessTools.Method(typeof(MainTabWindow_AutoSell), methodName)
            ?? throw new MissingMethodException(typeof(MainTabWindow_AutoSell).FullName, methodName);

        return (ASTabBar.TabItemHandler)Delegate.CreateDelegate(
            typeof(ASTabBar.TabItemHandler),
            instance,
            method);
    }

    internal static List<Type> GetRuleTypes(Map map)
    {
        List<Type> ruleTypes =
            ASLibMod.GetSingleton?.GetBaseRules?.Distinct().ToList()
            ?? new List<Type>();

        // ASMapComp owns Auto Seller's normal settlement trading rules. Keep it
        // available even if a changed mod list caused the shared rule registry
        // to omit its type.
        if (map.GetComponent<ASMapComp>() != null &&
            !ruleTypes.Contains(typeof(ASMapComp)))
        {
            ruleTypes.Add(typeof(ASMapComp));
            if (reportedMapCompFallbackTiles.Add(map.Tile.tileId))
            {
                Log.Warning(
                    $"[Auto Seller Plus] Restored the built-in ASMapComp rule tab for settlement tile {map.Tile}; " +
                    "it was missing from Auto Seller's registered rule types.");
            }
        }

        return ruleTypes;
    }

    internal static Map? GetSelectedMap(MainTabWindow_AutoSell instance)
    {
        if (ColonyField.GetValue(instance) is not ASTabBar colonyBar ||
            colonyBar.CurrentIndex == -1)
        {
            return null;
        }

        return Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
    }


    private static Type? FindTypeByName(string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type? match = assembly.GetTypes().FirstOrDefault(type => type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
            catch (ReflectionTypeLoadException exception)
            {
                Type? match = exception.Types
                    .FirstOrDefault(type => type != null && type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
        }

        return null;
    }

    internal static Window? CreateImportWindow(IRuleComp ruleComp)
    {
        Type? dialogType = FindTypeByName("ASDialog_Import");

        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog type was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 &&
                       parameters[0].ParameterType.IsInstanceOfType(ruleComp);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog constructor was not found.");
            return null;
        }

        return constructor.Invoke(new object[] { ruleComp }) as Window;
    }

    internal static Texture2D? GetChainTexture()
    {
        Type? texturesType = FindTypeByName("ASTextures");
        FieldInfo? chainField = texturesType?.GetField(
            "Chain",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (chainField == null)
        {
            return null;
        }

        object? owner = chainField.IsStatic ? null : Activator.CreateInstance(texturesType!);
        return chainField.GetValue(owner) as Texture2D;
    }

    internal const int FallbackRuleTabValue = int.MaxValue;

    internal static ASTabBar CreateFallbackRuleTypeBar()
    {
        ASTabBar bar = new(new[]
        {
            new ASTab("RWAutoSell.TabTrading".Translate().ToString(), FallbackRuleTabValue, string.Empty)
        });
        bar.ForceSelectedByValue(FallbackRuleTabValue);
        return bar;
    }

    internal static Window? CreateSettlementSettingsWindow(Map map)
    {
        Type? dialogType = FindTypeByName("ASDialog_Behaviour");
        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog type ASDialog_Behaviour was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(map);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog constructor accepting Map was not found.");
            return null;
        }

        try
        {
            return constructor.Invoke(new object[] { map }) as Window;
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Could not open fallback settlement settings: {exception}");
            return null;
        }
    }

    internal static void RequestRuleTabRebuild(MainTabWindow_AutoSell instance)
    {
        try
        {
            MethodInfo? refresh = AccessTools.Method(typeof(MainTabWindow_AutoSell), "RefreshCurrent");
            refresh?.Invoke(instance, null);
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Manual rule-tab reinitialization failed: {exception}");
        }
    }

    internal static void ShowNoRulesMessage(Rect inRect)
    {
        Widgets.Label(
            new Rect(inRect.x + 20f, inRect.y + 20f, Math.Max(0f, inRect.width - 40f), 42f),
            Translator.Translate("AutoSellerPlus_NoAvailableRulesForSettlement"));
    }
}

/// <summary>
/// Rebuilds the Auto Seller tabs from the maps and rule components that actually
/// exist in the loaded world. This avoids null component dereferences and
/// duplicate-priority failures after the active mod list has changed.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "InitDia")]
internal static class AutoSellerPlusSafeAutoSellInitializationPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        if (!ASLibMod.Initialised)
        {
            return true;
        }

        try
        {
            var colonyTabs = new List<ASTab>();
            PlanetTile selectedTile = -1;
            Map? currentMap = Find.CurrentMap;

            foreach (MapParent mapParent in Find.WorldObjects.MapParents)
            {
                if (!mapParent.HasMap ||
                    (mapParent.Faction != null && !mapParent.Faction.IsPlayer))
                {
                    continue;
                }

                Map? map = mapParent.Map;
                if (map == null)
                {
                    continue;
                }

                colonyTabs.Add(new ASTab(
                    mapParent.LabelCap,
                    map.Tile,
                    map.Tile.tileId,
                    string.Empty));

                if (currentMap == map || selectedTile == -1)
                {
                    selectedTile = map.Tile;
                }
            }

            ASTabBar colonyBar = new(colonyTabs.ToArray());
            ASTabBar ruleTypeBar = new(Array.Empty<ASTab>());

            AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            colonyBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "RefreshCurrent");

            if (selectedTile != -1)
            {
                colonyBar.ForceSelectedByTile(selectedTile);
                AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
            }
            else
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            }

            return false;
        }
        catch (Exception exception)
        {
            Log.Error($"Auto Seller Plus could not rebuild the Auto Sell window after loading: {exception}");

            AutoSellerPlusWindowAccess.ColonyField.SetValue(
                __instance,
                new ASTabBar(Array.Empty<ASTab>()));
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);
            return false;
        }
    }
}

/// <summary>
/// Rebuild rule tabs for the selected settlement only. Components available on
/// another map must not create tabs that point to missing components here.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "RefreshCurrent")]
internal static class AutoSellerPlusSettlementRuleTabsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                colonyBar.CurrentIndex == -1)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                Log.Warning(
                    $"[Auto Seller Plus] No loaded map found for selected settlement tile {colonyBar.CurrentTile}; keeping fallback UI.");
                return false;
            }

            List<Type> baseRules = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            var ruleTabs = new List<(int Priority, int OriginalIndex, ASTab Tab)>();

            for (int index = 0; index < baseRules.Count; index++)
            {
                Type ruleType = baseRules[index];
                try
                {
                    if (map.GetComponent(ruleType) is not IRuleComp ruleComp)
                    {
                        continue;
                    }

                    ruleTabs.Add((
                        ruleComp.Priority,
                        index,
                        new ASTab(ruleComp.TabName, index, string.Empty)));
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        $"[Auto Seller Plus] Skipped rule component '{ruleType.FullName}' on settlement tile {map.Tile}: {exception}");
                }
            }

            var orderedTabs = ruleTabs
                .OrderBy(entry => entry.Priority)
                .ThenBy(entry => entry.OriginalIndex)
                .ToArray();

            ASTabBar ruleTypeBar = orderedTabs.Length > 0
                ? new ASTabBar(orderedTabs.Select(entry => entry.Tab).ToArray())
                : AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();

            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);

            if (orderedTabs.Length > 0)
            {
                ruleTypeBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "ChangeList");
                ruleTypeBar.ForceSelectedByValue(orderedTabs[0].OriginalIndex);
            }
            else
            {
                Log.Warning(
                    $"[Auto Seller Plus] No usable rule components for settlement tile {map.Tile}. " +
                    $"Registered types: {baseRules.Count} ({string.Join(", ", baseRules.Select(type => type.FullName))}); " +
                    $"ASMapComp present: {map.GetComponent<ASMapComp>() != null}. " +
                    "Fallback tab, toolbar, and empty list area will remain available.");
            }

            Log.Message(
                $"[Auto Seller Plus] Rebuilt Auto Seller rule tabs for settlement tile {map.Tile}: " +
                $"{orderedTabs.Length}/{baseRules.Count} available components. " +
                $"Types: {string.Join(", ", orderedTabs.Select(entry => entry.Tab.Label))}.");
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Error($"[Auto Seller Plus] Rule-tab rebuild failed; fallback UI retained: {exception}");
        }

        return false;
    }
}

}

/// <summary>
/// A rule component can be absent on one settlement after mod-list changes.
/// Do not pass a null component into ASMainTabList.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "ChangeList")]
internal static class AutoSellerPlusSafeChangeListPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is not ASTabBar ruleBar)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            int ruleIndex = ruleBar.CurrentIndex;
            if (colonyBar.CurrentIndex == -1 || ruleIndex < 0)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            List<Type> ruleTypes = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            if (ruleIndex >= ruleTypes.Count)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            IRuleComp? comp = map.GetComponent(ruleTypes[ruleIndex]) as IRuleComp;
            AutoSellerPlusWindowAccess.MainListField.SetValue(
                __instance,
                comp == null ? null : new ASMainTabList(comp, map));
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Warning($"Auto Seller Plus could not select the current settlement's rule list: {exception}");
        }

        return false;
    }
}

/// <summary>
/// Draw Auto Seller's action/options buttons using the same settlement-specific
/// rule-type lookup as the repaired tab list. This also supports the fallback
/// ASMapComp tab when the rule registry omitted it after a mod-list change.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), nameof(MainTabWindow_AutoSell.TopButtonBar))]
internal static class AutoSellerPlusSafeTopButtonBarPatch
{
    [HarmonyPrefix]
    private static bool Prefix(
        MainTabWindow_AutoSell __instance,
        Rect inRect,
        ref float __result)
    {
        Rect createRect = new(
            inRect.x + 10f,
            inRect.y,
            MainTabWindow_AutoSell.ButtonSize.x,
            MainTabWindow_AutoSell.ButtonSize.y);

        Text.Font = GameFont.Small;
        GUI.color = Color.white;

        Map? map = AutoSellerPlusWindowAccess.GetSelectedMap(__instance);
        int selectedRuleValue =
            AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is ASTabBar ruleBar
                ? ruleBar.CurrentIndex
                : AutoSellerPlusWindowAccess.FallbackRuleTabValue;

        IRuleComp? ruleComp = null;
        if (map != null && selectedRuleValue != AutoSellerPlusWindowAccess.FallbackRuleTabValue)
        {
            List<Type> ruleTypes = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            if (selectedRuleValue >= 0 && selectedRuleValue < ruleTypes.Count)
            {
                ruleComp = map.GetComponent(ruleTypes[selectedRuleValue]) as IRuleComp;
            }
        }

        if (ruleComp != null && map != null)
        {
            Rect chainRect = new(
                inRect.x + 10f,
                createRect.yMax + 10f,
                30f,
                30f);
            Rect additionalRect = new(
                createRect.xMax + 10f,
                createRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);

            if (Widgets.ButtonText(
                    createRect,
                    "RWAutoSell.CreateRuleShort".Translate(),
                    true, true, true, null))
            {
                ASLibMod.SetActive<IRuleComp>(ruleComp);
                Find.WindowStack.Add(new ASRuleNodesDialog(map, ruleComp, false));
            }

            if (ruleComp.AdditonalName != string.Empty &&
                Widgets.ButtonText(additionalRect, ruleComp.AdditonalName, true, true, true, null))
            {
                Window? additionalWindow = ruleComp.AdditionalWindow();
                if (additionalWindow != null)
                {
                    Find.WindowStack.Add(additionalWindow);
                }
            }

            Rect optionRect = new(
                inRect.xMax - MainTabWindow_AutoSell.ButtonSize.x,
                inRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);
            Rect importRect = new(
                optionRect.x - MainTabWindow_AutoSell.ButtonSize.x - 10f,
                inRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);

            if (ruleComp.OptionName != string.Empty &&
                Widgets.ButtonText(optionRect, ruleComp.OptionName, true, true, true, null))
            {
                Window? optionsWindow = ruleComp.OptionsWindow();
                if (optionsWindow != null)
                {
                    Find.WindowStack.Add(optionsWindow);
                }
            }

            if (Widgets.ButtonText(
                    importRect,
                    "RWAutoSell.Import".Translate(),
                    true, true, true, null))
            {
                Window? importWindow = AutoSellerPlusWindowAccess.CreateImportWindow(ruleComp);
                if (importWindow != null)
                {
                    Find.WindowStack.Add(importWindow);
                }
            }

            Texture2D? chainTexture = AutoSellerPlusWindowAccess.GetChainTexture();
            if (ruleComp.ChainsAllowed &&
                chainTexture != null &&
                Widgets.ButtonImage(chainRect, chainTexture, true, null))
            {
                Find.WindowStack.Add(new ASRuleNodesDialog(map, ruleComp, true));
            }

            __result = ruleComp.ChainsAllowed ? chainRect.yMax : createRect.yMax;
            return false;
        }

        // The selected settlement has no usable IRuleComp. Keep the whole
        // toolbar visible, but disable actions that would otherwise mutate
        // nonexistent rule data. The settlement behaviour window remains
        // independently accessible through reflection.
        float buttonWidth = MainTabWindow_AutoSell.ButtonSize.x;
        float buttonHeight = MainTabWindow_AutoSell.ButtonSize.y;
        Rect saveRect = new(createRect.xMax + 8f, inRect.y, 118f, buttonHeight);
        Rect loadRect = new(saveRect.xMax + 8f, inRect.y, 118f, buttonHeight);
        Rect optionRectFallback = new(
            inRect.xMax - buttonWidth,
            inRect.y,
            buttonWidth,
            buttonHeight);
        Rect importRectFallback = new(
            optionRectFallback.x - buttonWidth - 8f,
            inRect.y,
            buttonWidth,
            buttonHeight);

        bool previousEnabled = GUI.enabled;
        GUI.enabled = false;
        Widgets.ButtonText(createRect, "RWAutoSell.CreateRuleShort".Translate());
        Widgets.ButtonText(saveRect, Translator.Translate("AutoSellerPlus_SaveRules"));
        Widgets.ButtonText(loadRect, Translator.Translate("AutoSellerPlus_LoadRules"));
        Widgets.ButtonText(importRectFallback, "RWAutoSell.Import".Translate());
        GUI.enabled = previousEnabled;

        if (Widgets.ButtonText(
                optionRectFallback,
                "RWAutoSell.TradeBehaviour".Translate()))
        {
            if (map != null)
            {
                Window? settingsWindow = AutoSellerPlusWindowAccess.CreateSettlementSettingsWindow(map);
                if (settingsWindow != null)
                {
                    Find.WindowStack.Add(settingsWindow);
                }
                else
                {
                    Messages.Message(
                        Translator.Translate("AutoSellerPlus_SettingsUnavailable").ToString(),
                        MessageTypeDefOf.RejectInput);
                }
            }
        }

        Rect rebuildRect = new(inRect.x + 10f, inRect.y + buttonHeight + 6f, 150f, 30f);
        if (Widgets.ButtonText(rebuildRect, Translator.Translate("AutoSellerPlus_RebuildRules")))
        {
            AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
        }

        __result = rebuildRect.yMax;
        return false;
    }
}

}

/// <summary>
/// Avoid indexing an empty rule-tab list while the world has no usable
/// Auto Seller rule component.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "DoWindowContents")]
internal static class AutoSellerPlusSafeWindowContentsPatch
{
    private static string? lastRenderError;
    private static bool waitingLogged;

    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance, Rect inRect)
    {
        waitingLogged = false;

        try
        {
            // Force the same fallback drawing path even during partial
            // initialization. Do not let an empty tab list hide all controls.
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar)
            {
                colonyBar = new ASTabBar(Array.Empty<ASTab>());
                AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            }

            Rect colonyRect = new(
                inRect.x,
                inRect.y,
                inRect.width,
                MainTabWindow_AutoSell.ButtonSize.y);
            float colonyBottom = colonyBar.DrawTabs(colonyRect);

            Map? map = AutoSellerPlusWindowAccess.GetSelectedMap(__instance);

            if (AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is not ASTabBar ruleTypeBar ||
                ruleTypeBar.CurrentIndex == -1)
            {
                ruleTypeBar = AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            }

            Rect ruleRect = new(
                inRect.x,
                colonyBottom + 5f,
                inRect.width,
                MainTabWindow_AutoSell.ButtonSize.y);
            float ruleBottom = ruleTypeBar.DrawTabs(ruleRect);

            IRuleComp? ruleComp = null;
            if (map != null && ruleTypeBar.CurrentIndex != AutoSellerPlusWindowAccess.FallbackRuleTabValue)
            {
                List<Type> ruleTypes = AutoSellerPlusWindowAccess.GetRuleTypes(map);
                int ruleIndex = ruleTypeBar.CurrentIndex;
                if (ruleIndex >= 0 && ruleIndex < ruleTypes.Count)
                {
                    ruleComp = map.GetComponent(ruleTypes[ruleIndex]) as IRuleComp;
                }
            }

            ASMainTabList? mainList = null;
            if (map != null && ruleComp != null)
            {
                mainList = AutoSellerPlusWindowAccess.MainListField.GetValue(__instance) as ASMainTabList;
                if (mainList == null || mainList.RootComp != ruleComp)
                {
                    mainList = new ASMainTabList(ruleComp, map);
                    AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, mainList);
                }
            }
            else
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            }

            Rect buttonRect = new(
                inRect.x,
                ruleBottom + 5f,
                inRect.width,
                MainTabWindow_AutoSell.ButtonSize.y);
            float buttonBottom = __instance.TopButtonBar(buttonRect);

            Rect contentRect = new(
                0f,
                buttonBottom + 10f,
                inRect.width,
                Math.Max(0f, inRect.height - buttonBottom - 10f));
            Widgets.DrawLineHorizontal(15f, contentRect.y, Math.Max(0f, contentRect.width - 30f));

            Rect listRect = new(
                15f,
                contentRect.y + 5f,
                Math.Max(0f, contentRect.width - 30f),
                Math.Max(0f, contentRect.height - 5f));

            if (mainList != null)
            {
                mainList.Draw(listRect);
            }
            // If no rule component exists, intentionally leave this region
            // empty rather than replacing the whole UI with a no-rules message.

            lastRenderError = null;
        }
        catch (Exception exception)
        {
            string error = exception.ToString();
            if (!string.Equals(lastRenderError, error, StringComparison.Ordinal))
            {
                Log.Error($"[Auto Seller Plus] Auto Seller fallback UI rendering failed: {exception}");
                lastRenderError = error;
            }

            // Emergency best-effort toolbar and blank-list fallback.
            try
            {
                Map? map = AutoSellerPlusWindowAccess.GetSelectedMap(__instance);
                Rect emergencyButtons = new(
                    inRect.x,
                    inRect.y + MainTabWindow_AutoSell.ButtonSize.y * 2f + 10f,
                    inRect.width,
                    MainTabWindow_AutoSell.ButtonSize.y);
                float buttonBottom = __instance.TopButtonBar(emergencyButtons);
                Widgets.DrawLineHorizontal(
                    15f,
                    buttonBottom + 10f,
                    Math.Max(0f, inRect.width - 30f));
            }
            catch (Exception fallbackException)
            {
                Log.Error($"[Auto Seller Plus] Emergency toolbar rendering also failed: {fallbackException}");
            }
        }

        return false;
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using RWASFilterLib;
using RWAutoSell;
using RWASWidgets;
using UnityEngine;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Configurable fallback value for Auto Seller's shared settlement settings.
/// A value already stored in a save is still loaded normally by Auto Seller.
/// </summary>
public sealed class AutoSellerPlusSettings : ModSettings
{
    public bool DefaultShareSettlementSettings;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(
            ref DefaultShareSettlementSettings,
            "DefaultShareSettlementSettings",
            false);
    }

    public void Draw(Rect inRect)
    {
        const float checkboxHeight = 30f;
        Widgets.CheckboxLabeled(
            new Rect(0f, 0f, inRect.width, checkboxHeight),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettings").ToString(),
            ref DefaultShareSettlementSettings);

        Text.Font = GameFont.Tiny;
        Widgets.Label(
            new Rect(28f, checkboxHeight + 2f, inRect.width - 35f, 44f),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettingsDesc"));
        Text.Font = GameFont.Small;
    }
}

internal static class AutoSellerPlusWindowAccess
{
    private static readonly HashSet<int> reportedMapCompFallbackTiles = new();

    internal static readonly FieldInfo ColonyField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "Colony")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "Colony");

    internal static readonly FieldInfo RuleTypeBarField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "RuleTypeBar")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "RuleTypeBar");

    internal static readonly FieldInfo MainListField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "MainList")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "MainList");

    internal static readonly FieldInfo WaitInitField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "waitinit")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "waitinit");

    internal static ASTabBar.TabItemHandler CreateHandler(
        MainTabWindow_AutoSell instance,
        string methodName)
    {
        MethodInfo method = AccessTools.Method(typeof(MainTabWindow_AutoSell), methodName)
            ?? throw new MissingMethodException(typeof(MainTabWindow_AutoSell).FullName, methodName);

        return (ASTabBar.TabItemHandler)Delegate.CreateDelegate(
            typeof(ASTabBar.TabItemHandler),
            instance,
            method);
    }

    internal static List<Type> GetRuleTypes(Map map)
    {
        List<Type> ruleTypes =
            ASLibMod.GetSingleton?.GetBaseRules?.Distinct().ToList()
            ?? new List<Type>();

        // ASMapComp owns Auto Seller's normal settlement trading rules. Keep it
        // available even if a changed mod list caused the shared rule registry
        // to omit its type.
        if (map.GetComponent<ASMapComp>() != null &&
            !ruleTypes.Contains(typeof(ASMapComp)))
        {
            ruleTypes.Add(typeof(ASMapComp));
            if (reportedMapCompFallbackTiles.Add(map.Tile.tileId))
            {
                Log.Warning(
                    $"[Auto Seller Plus] Restored the built-in ASMapComp rule tab for settlement tile {map.Tile}; " +
                    "it was missing from Auto Seller's registered rule types.");
            }
        }

        return ruleTypes;
    }

    internal static Map? GetSelectedMap(MainTabWindow_AutoSell instance)
    {
        if (ColonyField.GetValue(instance) is not ASTabBar colonyBar ||
            colonyBar.CurrentIndex == -1)
        {
            return null;
        }

        return Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
    }


    private static Type? FindTypeByName(string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type? match = assembly.GetTypes().FirstOrDefault(type => type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
            catch (ReflectionTypeLoadException exception)
            {
                Type? match = exception.Types
                    .FirstOrDefault(type => type != null && type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
        }

        return null;
    }

    internal static Window? CreateImportWindow(IRuleComp ruleComp)
    {
        Type? dialogType = FindTypeByName("ASDialog_Import");

        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog type was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 &&
                       parameters[0].ParameterType.IsInstanceOfType(ruleComp);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog constructor was not found.");
            return null;
        }

        return constructor.Invoke(new object[] { ruleComp }) as Window;
    }

    internal static Texture2D? GetChainTexture()
    {
        Type? texturesType = FindTypeByName("ASTextures");
        FieldInfo? chainField = texturesType?.GetField(
            "Chain",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (chainField == null)
        {
            return null;
        }

        object? owner = chainField.IsStatic ? null : Activator.CreateInstance(texturesType!);
        return chainField.GetValue(owner) as Texture2D;
    }

    internal const int FallbackRuleTabValue = int.MaxValue;

    internal static ASTabBar CreateFallbackRuleTypeBar()
    {
        ASTabBar bar = new(new[]
        {
            new ASTab("RWAutoSell.TabTrading".Translate().ToString(), FallbackRuleTabValue, string.Empty)
        });
        bar.ForceSelectedByValue(FallbackRuleTabValue);
        return bar;
    }

    internal static Window? CreateSettlementSettingsWindow(Map map)
    {
        Type? dialogType = FindTypeByName("ASDialog_Behaviour");
        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog type ASDialog_Behaviour was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(map);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog constructor accepting Map was not found.");
            return null;
        }

        try
        {
            return constructor.Invoke(new object[] { map }) as Window;
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Could not open fallback settlement settings: {exception}");
            return null;
        }
    }

    internal static void RequestRuleTabRebuild(MainTabWindow_AutoSell instance)
    {
        try
        {
            MethodInfo? refresh = AccessTools.Method(typeof(MainTabWindow_AutoSell), "RefreshCurrent");
            refresh?.Invoke(instance, null);
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Manual rule-tab reinitialization failed: {exception}");
        }
    }

    internal static void ShowNoRulesMessage(Rect inRect)
    {
        Widgets.Label(
            new Rect(inRect.x + 20f, inRect.y + 20f, Math.Max(0f, inRect.width - 40f), 42f),
            Translator.Translate("AutoSellerPlus_NoAvailableRulesForSettlement"));
    }
}

/// <summary>
/// Rebuilds the Auto Seller tabs from the maps and rule components that actually
/// exist in the loaded world. This avoids null component dereferences and
/// duplicate-priority failures after the active mod list has changed.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "InitDia")]
internal static class AutoSellerPlusSafeAutoSellInitializationPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        if (!ASLibMod.Initialised)
        {
            return true;
        }

        try
        {
            var colonyTabs = new List<ASTab>();
            PlanetTile selectedTile = -1;
            Map? currentMap = Find.CurrentMap;

            foreach (MapParent mapParent in Find.WorldObjects.MapParents)
            {
                if (!mapParent.HasMap ||
                    (mapParent.Faction != null && !mapParent.Faction.IsPlayer))
                {
                    continue;
                }

                Map? map = mapParent.Map;
                if (map == null)
                {
                    continue;
                }

                colonyTabs.Add(new ASTab(
                    mapParent.LabelCap,
                    map.Tile,
                    map.Tile.tileId,
                    string.Empty));

                if (currentMap == map || selectedTile == -1)
                {
                    selectedTile = map.Tile;
                }
            }

            ASTabBar colonyBar = new(colonyTabs.ToArray());
            ASTabBar ruleTypeBar = new(Array.Empty<ASTab>());

            AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            colonyBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "RefreshCurrent");

            if (selectedTile != -1)
            {
                colonyBar.ForceSelectedByTile(selectedTile);
                AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
            }
            else
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            }

            return false;
        }
        catch (Exception exception)
        {
            Log.Error($"Auto Seller Plus could not rebuild the Auto Sell window after loading: {exception}");

            AutoSellerPlusWindowAccess.ColonyField.SetValue(
                __instance,
                new ASTabBar(Array.Empty<ASTab>()));
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);
            return false;
        }
    }
}

/// <summary>
/// Rebuild rule tabs for the selected settlement only. Components available on
/// another map must not create tabs that point to missing components here.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "RefreshCurrent")]
internal static class AutoSellerPlusSettlementRuleTabsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                colonyBar.CurrentIndex == -1)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                Log.Warning(
                    $"[Auto Seller Plus] No loaded map found for selected settlement tile {colonyBar.CurrentTile}; keeping fallback UI.");
                return false;
            }

            List<Type> baseRules = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            var ruleTabs = new List<(int Priority, int OriginalIndex, ASTab Tab)>();

            for (int index = 0; index < baseRules.Count; index++)
            {
                Type ruleType = baseRules[index];
                try
                {
                    if (map.GetComponent(ruleType) is not IRuleComp ruleComp)
                    {
                        continue;
                    }

                    ruleTabs.Add((
                        ruleComp.Priority,
                        index,
                        new ASTab(ruleComp.TabName, index, string.Empty)));
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        $"[Auto Seller Plus] Skipped rule component '{ruleType.FullName}' on settlement tile {map.Tile}: {exception}");
                }
            }

            var orderedTabs = ruleTabs
                .OrderBy(entry => entry.Priority)
                .ThenBy(entry => entry.OriginalIndex)
                .ToArray();

            ASTabBar ruleTypeBar = orderedTabs.Length > 0
                ? new ASTabBar(orderedTabs.Select(entry => entry.Tab).ToArray())
                : AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();

            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);

            if (orderedTabs.Length > 0)
            {
                ruleTypeBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "ChangeList");
                ruleTypeBar.ForceSelectedByValue(orderedTabs[0].OriginalIndex);
            }
            else
            {
                Log.Warning(
                    $"[Auto Seller Plus] No usable rule components for settlement tile {map.Tile}. " +
                    $"Registered types: {baseRules.Count} ({string.Join(", ", baseRules.Select(type => type.FullName))}); " +
                    $"ASMapComp present: {map.GetComponent<ASMapComp>() != null}. " +
                    "Fallback tab, toolbar, and empty list area will remain available.");
            }

            Log.Message(
                $"[Auto Seller Plus] Rebuilt Auto Seller rule tabs for settlement tile {map.Tile}: " +
                $"{orderedTabs.Length}/{baseRules.Count} available components. " +
                $"Types: {string.Join(", ", orderedTabs.Select(entry => entry.Tab.Label))}.");
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Error($"[Auto Seller Plus] Rule-tab rebuild failed; fallback UI retained: {exception}");
        }

        return false;
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using RWASFilterLib;
using RWAutoSell;
using RWASWidgets;
using UnityEngine;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Configurable fallback value for Auto Seller's shared settlement settings.
/// A value already stored in a save is still loaded normally by Auto Seller.
/// </summary>
public sealed class AutoSellerPlusSettings : ModSettings
{
    public bool DefaultShareSettlementSettings;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(
            ref DefaultShareSettlementSettings,
            "DefaultShareSettlementSettings",
            false);
    }

    public void Draw(Rect inRect)
    {
        const float checkboxHeight = 30f;
        Widgets.CheckboxLabeled(
            new Rect(0f, 0f, inRect.width, checkboxHeight),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettings").ToString(),
            ref DefaultShareSettlementSettings);

        Text.Font = GameFont.Tiny;
        Widgets.Label(
            new Rect(28f, checkboxHeight + 2f, inRect.width - 35f, 44f),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettingsDesc"));
        Text.Font = GameFont.Small;
    }
}

internal static class AutoSellerPlusWindowAccess
{
    private static readonly HashSet<int> reportedMapCompFallbackTiles = new();

    internal static readonly FieldInfo ColonyField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "Colony")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "Colony");

    internal static readonly FieldInfo RuleTypeBarField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "RuleTypeBar")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "RuleTypeBar");

    internal static readonly FieldInfo MainListField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "MainList")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "MainList");

    internal static readonly FieldInfo WaitInitField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "waitinit")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "waitinit");

    internal static ASTabBar.TabItemHandler CreateHandler(
        MainTabWindow_AutoSell instance,
        string methodName)
    {
        MethodInfo method = AccessTools.Method(typeof(MainTabWindow_AutoSell), methodName)
            ?? throw new MissingMethodException(typeof(MainTabWindow_AutoSell).FullName, methodName);

        return (ASTabBar.TabItemHandler)Delegate.CreateDelegate(
            typeof(ASTabBar.TabItemHandler),
            instance,
            method);
    }

    internal static List<Type> GetRuleTypes(Map map)
    {
        List<Type> ruleTypes =
            ASLibMod.GetSingleton?.GetBaseRules?.Distinct().ToList()
            ?? new List<Type>();

        // ASMapComp owns Auto Seller's normal settlement trading rules. Keep it
        // available even if a changed mod list caused the shared rule registry
        // to omit its type.
        if (map.GetComponent<ASMapComp>() != null &&
            !ruleTypes.Contains(typeof(ASMapComp)))
        {
            ruleTypes.Add(typeof(ASMapComp));
            if (reportedMapCompFallbackTiles.Add(map.Tile.tileId))
            {
                Log.Warning(
                    $"[Auto Seller Plus] Restored the built-in ASMapComp rule tab for settlement tile {map.Tile}; " +
                    "it was missing from Auto Seller's registered rule types.");
            }
        }

        return ruleTypes;
    }

    internal static Map? GetSelectedMap(MainTabWindow_AutoSell instance)
    {
        if (ColonyField.GetValue(instance) is not ASTabBar colonyBar ||
            colonyBar.CurrentIndex == -1)
        {
            return null;
        }

        return Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
    }


    private static Type? FindTypeByName(string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type? match = assembly.GetTypes().FirstOrDefault(type => type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
            catch (ReflectionTypeLoadException exception)
            {
                Type? match = exception.Types
                    .FirstOrDefault(type => type != null && type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
        }

        return null;
    }

    internal static Window? CreateImportWindow(IRuleComp ruleComp)
    {
        Type? dialogType = FindTypeByName("ASDialog_Import");

        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog type was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 &&
                       parameters[0].ParameterType.IsInstanceOfType(ruleComp);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog constructor was not found.");
            return null;
        }

        return constructor.Invoke(new object[] { ruleComp }) as Window;
    }

    internal static Texture2D? GetChainTexture()
    {
        Type? texturesType = FindTypeByName("ASTextures");
        FieldInfo? chainField = texturesType?.GetField(
            "Chain",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (chainField == null)
        {
            return null;
        }

        object? owner = chainField.IsStatic ? null : Activator.CreateInstance(texturesType!);
        return chainField.GetValue(owner) as Texture2D;
    }

    internal const int FallbackRuleTabValue = int.MaxValue;

    internal static ASTabBar CreateFallbackRuleTypeBar()
    {
        ASTabBar bar = new(new[]
        {
            new ASTab("RWAutoSell.TabTrading".Translate().ToString(), FallbackRuleTabValue, string.Empty)
        });
        bar.ForceSelectedByValue(FallbackRuleTabValue);
        return bar;
    }

    internal static Window? CreateSettlementSettingsWindow(Map map)
    {
        Type? dialogType = FindTypeByName("ASDialog_Behaviour");
        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog type ASDialog_Behaviour was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(map);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog constructor accepting Map was not found.");
            return null;
        }

        try
        {
            return constructor.Invoke(new object[] { map }) as Window;
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Could not open fallback settlement settings: {exception}");
            return null;
        }
    }

    internal static void RequestRuleTabRebuild(MainTabWindow_AutoSell instance)
    {
        try
        {
            MethodInfo? refresh = AccessTools.Method(typeof(MainTabWindow_AutoSell), "RefreshCurrent");
            refresh?.Invoke(instance, null);
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Manual rule-tab reinitialization failed: {exception}");
        }
    }

    internal static void ShowNoRulesMessage(Rect inRect)
    {
        Widgets.Label(
            new Rect(inRect.x + 20f, inRect.y + 20f, Math.Max(0f, inRect.width - 40f), 42f),
            Translator.Translate("AutoSellerPlus_NoAvailableRulesForSettlement"));
    }
}

/// <summary>
/// Rebuilds the Auto Seller tabs from the maps and rule components that actually
/// exist in the loaded world. This avoids null component dereferences and
/// duplicate-priority failures after the active mod list has changed.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "InitDia")]
internal static class AutoSellerPlusSafeAutoSellInitializationPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        if (!ASLibMod.Initialised)
        {
            return true;
        }

        try
        {
            var colonyTabs = new List<ASTab>();
            PlanetTile selectedTile = -1;
            Map? currentMap = Find.CurrentMap;

            foreach (MapParent mapParent in Find.WorldObjects.MapParents)
            {
                if (!mapParent.HasMap ||
                    (mapParent.Faction != null && !mapParent.Faction.IsPlayer))
                {
                    continue;
                }

                Map? map = mapParent.Map;
                if (map == null)
                {
                    continue;
                }

                colonyTabs.Add(new ASTab(
                    mapParent.LabelCap,
                    map.Tile,
                    map.Tile.tileId,
                    string.Empty));

                if (currentMap == map || selectedTile == -1)
                {
                    selectedTile = map.Tile;
                }
            }

            ASTabBar colonyBar = new(colonyTabs.ToArray());
            ASTabBar ruleTypeBar = new(Array.Empty<ASTab>());

            AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            colonyBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "RefreshCurrent");

            if (selectedTile != -1)
            {
                colonyBar.ForceSelectedByTile(selectedTile);
                AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
            }
            else
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            }

            return false;
        }
        catch (Exception exception)
        {
            Log.Error($"Auto Seller Plus could not rebuild the Auto Sell window after loading: {exception}");

            AutoSellerPlusWindowAccess.ColonyField.SetValue(
                __instance,
                new ASTabBar(Array.Empty<ASTab>()));
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);
            return false;
        }
    }
}

/// <summary>
/// Rebuild rule tabs for the selected settlement only. Components available on
/// another map must not create tabs that point to missing components here.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "RefreshCurrent")]
internal static class AutoSellerPlusSettlementRuleTabsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                colonyBar.CurrentIndex == -1)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                Log.Warning(
                    $"[Auto Seller Plus] No loaded map found for selected settlement tile {colonyBar.CurrentTile}; keeping fallback UI.");
                return false;
            }

            List<Type> baseRules = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            var ruleTabs = new List<(int Priority, int OriginalIndex, ASTab Tab)>();

            for (int index = 0; index < baseRules.Count; index++)
            {
                Type ruleType = baseRules[index];
                try
                {
                    if (map.GetComponent(ruleType) is not IRuleComp ruleComp)
                    {
                        continue;
                    }

                    ruleTabs.Add((
                        ruleComp.Priority,
                        index,
                        new ASTab(ruleComp.TabName, index, string.Empty)));
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        $"[Auto Seller Plus] Skipped rule component '{ruleType.FullName}' on settlement tile {map.Tile}: {exception}");
                }
            }

            var orderedTabs = ruleTabs
                .OrderBy(entry => entry.Priority)
                .ThenBy(entry => entry.OriginalIndex)
                .ToArray();

            ASTabBar ruleTypeBar = orderedTabs.Length > 0
                ? new ASTabBar(orderedTabs.Select(entry => entry.Tab).ToArray())
                : AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();

            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);

            if (orderedTabs.Length > 0)
            {
                ruleTypeBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "ChangeList");
                ruleTypeBar.ForceSelectedByValue(orderedTabs[0].OriginalIndex);
            }
            else
            {
                Log.Warning(
                    $"[Auto Seller Plus] No usable rule components for settlement tile {map.Tile}. " +
                    $"Registered types: {baseRules.Count} ({string.Join(", ", baseRules.Select(type => type.FullName))}); " +
                    $"ASMapComp present: {map.GetComponent<ASMapComp>() != null}. " +
                    "Fallback tab, toolbar, and empty list area will remain available.");
            }

            Log.Message(
                $"[Auto Seller Plus] Rebuilt Auto Seller rule tabs for settlement tile {map.Tile}: " +
                $"{orderedTabs.Length}/{baseRules.Count} available components. " +
                $"Types: {string.Join(", ", orderedTabs.Select(entry => entry.Tab.Label))}.");
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Error($"[Auto Seller Plus] Rule-tab rebuild failed; fallback UI retained: {exception}");
        }

        return false;
    }
}

}

/// <summary>
/// A rule component can be absent on one settlement after mod-list changes.
/// Do not pass a null component into ASMainTabList.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "ChangeList")]
internal static class AutoSellerPlusSafeChangeListPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is not ASTabBar ruleBar)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            int ruleIndex = ruleBar.CurrentIndex;
            if (colonyBar.CurrentIndex == -1 || ruleIndex < 0)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            List<Type> ruleTypes = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            if (ruleIndex >= ruleTypes.Count)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            IRuleComp? comp = map.GetComponent(ruleTypes[ruleIndex]) as IRuleComp;
            AutoSellerPlusWindowAccess.MainListField.SetValue(
                __instance,
                comp == null ? null : new ASMainTabList(comp, map));
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Warning($"Auto Seller Plus could not select the current settlement's rule list: {exception}");
        }

        return false;
    }
}

/// <summary>
/// Draw Auto Seller's action/options buttons using the same settlement-specific
/// rule-type lookup as the repaired tab list. This also supports the fallback
/// ASMapComp tab when the rule registry omitted it after a mod-list change.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), nameof(MainTabWindow_AutoSell.TopButtonBar))]
internal static class AutoSellerPlusSafeTopButtonBarPatch
{
    [HarmonyPrefix]
    private static bool Prefix(
        MainTabWindow_AutoSell __instance,
        Rect inRect,
        ref float __result)
    {
        Rect createRect = new(
            inRect.x + 10f,
            inRect.y,
            MainTabWindow_AutoSell.ButtonSize.x,
            MainTabWindow_AutoSell.ButtonSize.y);

        Text.Font = GameFont.Small;
        GUI.color = Color.white;

        Map? map = AutoSellerPlusWindowAccess.GetSelectedMap(__instance);
        int selectedRuleValue =
            AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is ASTabBar ruleBar
                ? ruleBar.CurrentIndex
                : AutoSellerPlusWindowAccess.FallbackRuleTabValue;

        IRuleComp? ruleComp = null;
        if (map != null && selectedRuleValue != AutoSellerPlusWindowAccess.FallbackRuleTabValue)
        {
            List<Type> ruleTypes = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            if (selectedRuleValue >= 0 && selectedRuleValue < ruleTypes.Count)
            {
                ruleComp = map.GetComponent(ruleTypes[selectedRuleValue]) as IRuleComp;
            }
        }

        if (ruleComp != null && map != null)
        {
            Rect chainRect = new(
                inRect.x + 10f,
                createRect.yMax + 10f,
                30f,
                30f);
            Rect additionalRect = new(
                createRect.xMax + 10f,
                createRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);

            if (Widgets.ButtonText(
                    createRect,
                    "RWAutoSell.CreateRuleShort".Translate(),
                    true, true, true, null))
            {
                ASLibMod.SetActive<IRuleComp>(ruleComp);
                Find.WindowStack.Add(new ASRuleNodesDialog(map, ruleComp, false));
            }

            if (ruleComp.AdditonalName != string.Empty &&
                Widgets.ButtonText(additionalRect, ruleComp.AdditonalName, true, true, true, null))
            {
                Window? additionalWindow = ruleComp.AdditionalWindow();
                if (additionalWindow != null)
                {
                    Find.WindowStack.Add(additionalWindow);
                }
            }

            Rect optionRect = new(
                inRect.xMax - MainTabWindow_AutoSell.ButtonSize.x,
                inRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);
            Rect importRect = new(
                optionRect.x - MainTabWindow_AutoSell.ButtonSize.x - 10f,
                inRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);

            if (ruleComp.OptionName != string.Empty &&
                Widgets.ButtonText(optionRect, ruleComp.OptionName, true, true, true, null))
            {
                Window? optionsWindow = ruleComp.OptionsWindow();
                if (optionsWindow != null)
                {
                    Find.WindowStack.Add(optionsWindow);
                }
            }

            if (Widgets.ButtonText(
                    importRect,
                    "RWAutoSell.Import".Translate(),
                    true, true, true, null))
            {
                Window? importWindow = AutoSellerPlusWindowAccess.CreateImportWindow(ruleComp);
                if (importWindow != null)
                {
                    Find.WindowStack.Add(importWindow);
                }
            }

            Texture2D? chainTexture = AutoSellerPlusWindowAccess.GetChainTexture();
            if (ruleComp.ChainsAllowed &&
                chainTexture != null &&
                Widgets.ButtonImage(chainRect, chainTexture, true, null))
            {
                Find.WindowStack.Add(new ASRuleNodesDialog(map, ruleComp, true));
            }

            __result = ruleComp.ChainsAllowed ? chainRect.yMax : createRect.yMax;
            return false;
        }

        // The selected settlement has no usable IRuleComp. Keep the whole
        // toolbar visible, but disable actions that would otherwise mutate
        // nonexistent rule data. The settlement behaviour window remains
        // independently accessible through reflection.
        float buttonWidth = MainTabWindow_AutoSell.ButtonSize.x;
        float buttonHeight = MainTabWindow_AutoSell.ButtonSize.y;
        Rect saveRect = new(createRect.xMax + 8f, inRect.y, 118f, buttonHeight);
        Rect loadRect = new(saveRect.xMax + 8f, inRect.y, 118f, buttonHeight);
        Rect optionRectFallback = new(
            inRect.xMax - buttonWidth,
            inRect.y,
            buttonWidth,
            buttonHeight);
        Rect importRectFallback = new(
            optionRectFallback.x - buttonWidth - 8f,
            inRect.y,
            buttonWidth,
            buttonHeight);

        bool previousEnabled = GUI.enabled;
        GUI.enabled = false;
        Widgets.ButtonText(createRect, "RWAutoSell.CreateRuleShort".Translate());
        Widgets.ButtonText(saveRect, Translator.Translate("AutoSellerPlus_SaveRules"));
        Widgets.ButtonText(loadRect, Translator.Translate("AutoSellerPlus_LoadRules"));
        Widgets.ButtonText(importRectFallback, "RWAutoSell.Import".Translate());
        GUI.enabled = previousEnabled;

        if (Widgets.ButtonText(
                optionRectFallback,
                "RWAutoSell.TradeBehaviour".Translate()))
        {
            if (map != null)
            {
                Window? settingsWindow = AutoSellerPlusWindowAccess.CreateSettlementSettingsWindow(map);
                if (settingsWindow != null)
                {
                    Find.WindowStack.Add(settingsWindow);
                }
                else
                {
                    Messages.Message(
                        Translator.Translate("AutoSellerPlus_SettingsUnavailable").ToString(),
                        MessageTypeDefOf.RejectInput);
                }
            }
        }

        Rect rebuildRect = new(inRect.x + 10f, inRect.y + buttonHeight + 6f, 150f, 30f);
        if (Widgets.ButtonText(rebuildRect, Translator.Translate("AutoSellerPlus_RebuildRules")))
        {
            AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
        }

        __result = rebuildRect.yMax;
        return false;
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using RWASFilterLib;
using RWAutoSell;
using RWASWidgets;
using UnityEngine;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Configurable fallback value for Auto Seller's shared settlement settings.
/// A value already stored in a save is still loaded normally by Auto Seller.
/// </summary>
public sealed class AutoSellerPlusSettings : ModSettings
{
    public bool DefaultShareSettlementSettings;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(
            ref DefaultShareSettlementSettings,
            "DefaultShareSettlementSettings",
            false);
    }

    public void Draw(Rect inRect)
    {
        const float checkboxHeight = 30f;
        Widgets.CheckboxLabeled(
            new Rect(0f, 0f, inRect.width, checkboxHeight),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettings").ToString(),
            ref DefaultShareSettlementSettings);

        Text.Font = GameFont.Tiny;
        Widgets.Label(
            new Rect(28f, checkboxHeight + 2f, inRect.width - 35f, 44f),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettingsDesc"));
        Text.Font = GameFont.Small;
    }
}

internal static class AutoSellerPlusWindowAccess
{
    private static readonly HashSet<int> reportedMapCompFallbackTiles = new();

    internal static readonly FieldInfo ColonyField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "Colony")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "Colony");

    internal static readonly FieldInfo RuleTypeBarField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "RuleTypeBar")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "RuleTypeBar");

    internal static readonly FieldInfo MainListField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "MainList")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "MainList");

    internal static readonly FieldInfo WaitInitField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "waitinit")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "waitinit");

    internal static ASTabBar.TabItemHandler CreateHandler(
        MainTabWindow_AutoSell instance,
        string methodName)
    {
        MethodInfo method = AccessTools.Method(typeof(MainTabWindow_AutoSell), methodName)
            ?? throw new MissingMethodException(typeof(MainTabWindow_AutoSell).FullName, methodName);

        return (ASTabBar.TabItemHandler)Delegate.CreateDelegate(
            typeof(ASTabBar.TabItemHandler),
            instance,
            method);
    }

    internal static List<Type> GetRuleTypes(Map map)
    {
        List<Type> ruleTypes =
            ASLibMod.GetSingleton?.GetBaseRules?.Distinct().ToList()
            ?? new List<Type>();

        // ASMapComp owns Auto Seller's normal settlement trading rules. Keep it
        // available even if a changed mod list caused the shared rule registry
        // to omit its type.
        if (map.GetComponent<ASMapComp>() != null &&
            !ruleTypes.Contains(typeof(ASMapComp)))
        {
            ruleTypes.Add(typeof(ASMapComp));
            if (reportedMapCompFallbackTiles.Add(map.Tile.tileId))
            {
                Log.Warning(
                    $"[Auto Seller Plus] Restored the built-in ASMapComp rule tab for settlement tile {map.Tile}; " +
                    "it was missing from Auto Seller's registered rule types.");
            }
        }

        return ruleTypes;
    }

    internal static Map? GetSelectedMap(MainTabWindow_AutoSell instance)
    {
        if (ColonyField.GetValue(instance) is not ASTabBar colonyBar ||
            colonyBar.CurrentIndex == -1)
        {
            return null;
        }

        return Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
    }


    private static Type? FindTypeByName(string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type? match = assembly.GetTypes().FirstOrDefault(type => type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
            catch (ReflectionTypeLoadException exception)
            {
                Type? match = exception.Types
                    .FirstOrDefault(type => type != null && type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
        }

        return null;
    }

    internal static Window? CreateImportWindow(IRuleComp ruleComp)
    {
        Type? dialogType = FindTypeByName("ASDialog_Import");

        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog type was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 &&
                       parameters[0].ParameterType.IsInstanceOfType(ruleComp);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog constructor was not found.");
            return null;
        }

        return constructor.Invoke(new object[] { ruleComp }) as Window;
    }

    internal static Texture2D? GetChainTexture()
    {
        Type? texturesType = FindTypeByName("ASTextures");
        FieldInfo? chainField = texturesType?.GetField(
            "Chain",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (chainField == null)
        {
            return null;
        }

        object? owner = chainField.IsStatic ? null : Activator.CreateInstance(texturesType!);
        return chainField.GetValue(owner) as Texture2D;
    }

    internal const int FallbackRuleTabValue = int.MaxValue;

    internal static ASTabBar CreateFallbackRuleTypeBar()
    {
        ASTabBar bar = new(new[]
        {
            new ASTab("RWAutoSell.TabTrading".Translate().ToString(), FallbackRuleTabValue, string.Empty)
        });
        bar.ForceSelectedByValue(FallbackRuleTabValue);
        return bar;
    }

    internal static Window? CreateSettlementSettingsWindow(Map map)
    {
        Type? dialogType = FindTypeByName("ASDialog_Behaviour");
        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog type ASDialog_Behaviour was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(map);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog constructor accepting Map was not found.");
            return null;
        }

        try
        {
            return constructor.Invoke(new object[] { map }) as Window;
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Could not open fallback settlement settings: {exception}");
            return null;
        }
    }

    internal static void RequestRuleTabRebuild(MainTabWindow_AutoSell instance)
    {
        try
        {
            MethodInfo? refresh = AccessTools.Method(typeof(MainTabWindow_AutoSell), "RefreshCurrent");
            refresh?.Invoke(instance, null);
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Manual rule-tab reinitialization failed: {exception}");
        }
    }

    internal static void ShowNoRulesMessage(Rect inRect)
    {
        Widgets.Label(
            new Rect(inRect.x + 20f, inRect.y + 20f, Math.Max(0f, inRect.width - 40f), 42f),
            Translator.Translate("AutoSellerPlus_NoAvailableRulesForSettlement"));
    }
}

/// <summary>
/// Rebuilds the Auto Seller tabs from the maps and rule components that actually
/// exist in the loaded world. This avoids null component dereferences and
/// duplicate-priority failures after the active mod list has changed.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "InitDia")]
internal static class AutoSellerPlusSafeAutoSellInitializationPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        if (!ASLibMod.Initialised)
        {
            return true;
        }

        try
        {
            var colonyTabs = new List<ASTab>();
            PlanetTile selectedTile = -1;
            Map? currentMap = Find.CurrentMap;

            foreach (MapParent mapParent in Find.WorldObjects.MapParents)
            {
                if (!mapParent.HasMap ||
                    (mapParent.Faction != null && !mapParent.Faction.IsPlayer))
                {
                    continue;
                }

                Map? map = mapParent.Map;
                if (map == null)
                {
                    continue;
                }

                colonyTabs.Add(new ASTab(
                    mapParent.LabelCap,
                    map.Tile,
                    map.Tile.tileId,
                    string.Empty));

                if (currentMap == map || selectedTile == -1)
                {
                    selectedTile = map.Tile;
                }
            }

            ASTabBar colonyBar = new(colonyTabs.ToArray());
            ASTabBar ruleTypeBar = new(Array.Empty<ASTab>());

            AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            colonyBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "RefreshCurrent");

            if (selectedTile != -1)
            {
                colonyBar.ForceSelectedByTile(selectedTile);
                AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
            }
            else
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            }

            return false;
        }
        catch (Exception exception)
        {
            Log.Error($"Auto Seller Plus could not rebuild the Auto Sell window after loading: {exception}");

            AutoSellerPlusWindowAccess.ColonyField.SetValue(
                __instance,
                new ASTabBar(Array.Empty<ASTab>()));
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);
            return false;
        }
    }
}

/// <summary>
/// Rebuild rule tabs for the selected settlement only. Components available on
/// another map must not create tabs that point to missing components here.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "RefreshCurrent")]
internal static class AutoSellerPlusSettlementRuleTabsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                colonyBar.CurrentIndex == -1)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                Log.Warning(
                    $"[Auto Seller Plus] No loaded map found for selected settlement tile {colonyBar.CurrentTile}; keeping fallback UI.");
                return false;
            }

            List<Type> baseRules = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            var ruleTabs = new List<(int Priority, int OriginalIndex, ASTab Tab)>();

            for (int index = 0; index < baseRules.Count; index++)
            {
                Type ruleType = baseRules[index];
                try
                {
                    if (map.GetComponent(ruleType) is not IRuleComp ruleComp)
                    {
                        continue;
                    }

                    ruleTabs.Add((
                        ruleComp.Priority,
                        index,
                        new ASTab(ruleComp.TabName, index, string.Empty)));
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        $"[Auto Seller Plus] Skipped rule component '{ruleType.FullName}' on settlement tile {map.Tile}: {exception}");
                }
            }

            var orderedTabs = ruleTabs
                .OrderBy(entry => entry.Priority)
                .ThenBy(entry => entry.OriginalIndex)
                .ToArray();

            ASTabBar ruleTypeBar = orderedTabs.Length > 0
                ? new ASTabBar(orderedTabs.Select(entry => entry.Tab).ToArray())
                : AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();

            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);

            if (orderedTabs.Length > 0)
            {
                ruleTypeBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "ChangeList");
                ruleTypeBar.ForceSelectedByValue(orderedTabs[0].OriginalIndex);
            }
            else
            {
                Log.Warning(
                    $"[Auto Seller Plus] No usable rule components for settlement tile {map.Tile}. " +
                    $"Registered types: {baseRules.Count} ({string.Join(", ", baseRules.Select(type => type.FullName))}); " +
                    $"ASMapComp present: {map.GetComponent<ASMapComp>() != null}. " +
                    "Fallback tab, toolbar, and empty list area will remain available.");
            }

            Log.Message(
                $"[Auto Seller Plus] Rebuilt Auto Seller rule tabs for settlement tile {map.Tile}: " +
                $"{orderedTabs.Length}/{baseRules.Count} available components. " +
                $"Types: {string.Join(", ", orderedTabs.Select(entry => entry.Tab.Label))}.");
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Error($"[Auto Seller Plus] Rule-tab rebuild failed; fallback UI retained: {exception}");
        }

        return false;
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using RWASFilterLib;
using RWAutoSell;
using RWASWidgets;
using UnityEngine;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Configurable fallback value for Auto Seller's shared settlement settings.
/// A value already stored in a save is still loaded normally by Auto Seller.
/// </summary>
public sealed class AutoSellerPlusSettings : ModSettings
{
    public bool DefaultShareSettlementSettings;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(
            ref DefaultShareSettlementSettings,
            "DefaultShareSettlementSettings",
            false);
    }

    public void Draw(Rect inRect)
    {
        const float checkboxHeight = 30f;
        Widgets.CheckboxLabeled(
            new Rect(0f, 0f, inRect.width, checkboxHeight),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettings").ToString(),
            ref DefaultShareSettlementSettings);

        Text.Font = GameFont.Tiny;
        Widgets.Label(
            new Rect(28f, checkboxHeight + 2f, inRect.width - 35f, 44f),
            Translator.Translate("AutoSellerPlus_DefaultShareSettlementSettingsDesc"));
        Text.Font = GameFont.Small;
    }
}

internal static class AutoSellerPlusWindowAccess
{
    private static readonly HashSet<int> reportedMapCompFallbackTiles = new();

    internal static readonly FieldInfo ColonyField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "Colony")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "Colony");

    internal static readonly FieldInfo RuleTypeBarField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "RuleTypeBar")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "RuleTypeBar");

    internal static readonly FieldInfo MainListField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "MainList")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "MainList");

    internal static readonly FieldInfo WaitInitField =
        AccessTools.Field(typeof(MainTabWindow_AutoSell), "waitinit")
        ?? throw new MissingFieldException(typeof(MainTabWindow_AutoSell).FullName, "waitinit");

    internal static ASTabBar.TabItemHandler CreateHandler(
        MainTabWindow_AutoSell instance,
        string methodName)
    {
        MethodInfo method = AccessTools.Method(typeof(MainTabWindow_AutoSell), methodName)
            ?? throw new MissingMethodException(typeof(MainTabWindow_AutoSell).FullName, methodName);

        return (ASTabBar.TabItemHandler)Delegate.CreateDelegate(
            typeof(ASTabBar.TabItemHandler),
            instance,
            method);
    }

    internal static List<Type> GetRuleTypes(Map map)
    {
        List<Type> ruleTypes =
            ASLibMod.GetSingleton?.GetBaseRules?.Distinct().ToList()
            ?? new List<Type>();

        // ASMapComp owns Auto Seller's normal settlement trading rules. Keep it
        // available even if a changed mod list caused the shared rule registry
        // to omit its type.
        if (map.GetComponent<ASMapComp>() != null &&
            !ruleTypes.Contains(typeof(ASMapComp)))
        {
            ruleTypes.Add(typeof(ASMapComp));
            if (reportedMapCompFallbackTiles.Add(map.Tile.tileId))
            {
                Log.Warning(
                    $"[Auto Seller Plus] Restored the built-in ASMapComp rule tab for settlement tile {map.Tile}; " +
                    "it was missing from Auto Seller's registered rule types.");
            }
        }

        return ruleTypes;
    }

    internal static Map? GetSelectedMap(MainTabWindow_AutoSell instance)
    {
        if (ColonyField.GetValue(instance) is not ASTabBar colonyBar ||
            colonyBar.CurrentIndex == -1)
        {
            return null;
        }

        return Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
    }


    private static Type? FindTypeByName(string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type? match = assembly.GetTypes().FirstOrDefault(type => type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
            catch (ReflectionTypeLoadException exception)
            {
                Type? match = exception.Types
                    .FirstOrDefault(type => type != null && type.Name == typeName);
                if (match != null)
                {
                    return match;
                }
            }
        }

        return null;
    }

    internal static Window? CreateImportWindow(IRuleComp ruleComp)
    {
        Type? dialogType = FindTypeByName("ASDialog_Import");

        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog type was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 &&
                       parameters[0].ParameterType.IsInstanceOfType(ruleComp);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller import dialog constructor was not found.");
            return null;
        }

        return constructor.Invoke(new object[] { ruleComp }) as Window;
    }

    internal static Texture2D? GetChainTexture()
    {
        Type? texturesType = FindTypeByName("ASTextures");
        FieldInfo? chainField = texturesType?.GetField(
            "Chain",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (chainField == null)
        {
            return null;
        }

        object? owner = chainField.IsStatic ? null : Activator.CreateInstance(texturesType!);
        return chainField.GetValue(owner) as Texture2D;
    }

    internal const int FallbackRuleTabValue = int.MaxValue;

    internal static ASTabBar CreateFallbackRuleTypeBar()
    {
        ASTabBar bar = new(new[]
        {
            new ASTab("RWAutoSell.TabTrading".Translate().ToString(), FallbackRuleTabValue, string.Empty)
        });
        bar.ForceSelectedByValue(FallbackRuleTabValue);
        return bar;
    }

    internal static Window? CreateSettlementSettingsWindow(Map map)
    {
        Type? dialogType = FindTypeByName("ASDialog_Behaviour");
        if (dialogType == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog type ASDialog_Behaviour was not found.");
            return null;
        }

        ConstructorInfo? constructor = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(map);
            });

        if (constructor == null)
        {
            Log.Warning("[Auto Seller Plus] Auto Seller settlement settings dialog constructor accepting Map was not found.");
            return null;
        }

        try
        {
            return constructor.Invoke(new object[] { map }) as Window;
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Could not open fallback settlement settings: {exception}");
            return null;
        }
    }

    internal static void RequestRuleTabRebuild(MainTabWindow_AutoSell instance)
    {
        try
        {
            MethodInfo? refresh = AccessTools.Method(typeof(MainTabWindow_AutoSell), "RefreshCurrent");
            refresh?.Invoke(instance, null);
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] Manual rule-tab reinitialization failed: {exception}");
        }
    }

    internal static void ShowNoRulesMessage(Rect inRect)
    {
        Widgets.Label(
            new Rect(inRect.x + 20f, inRect.y + 20f, Math.Max(0f, inRect.width - 40f), 42f),
            Translator.Translate("AutoSellerPlus_NoAvailableRulesForSettlement"));
    }
}

/// <summary>
/// Rebuilds the Auto Seller tabs from the maps and rule components that actually
/// exist in the loaded world. This avoids null component dereferences and
/// duplicate-priority failures after the active mod list has changed.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "InitDia")]
internal static class AutoSellerPlusSafeAutoSellInitializationPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        if (!ASLibMod.Initialised)
        {
            return true;
        }

        try
        {
            var colonyTabs = new List<ASTab>();
            PlanetTile selectedTile = -1;
            Map? currentMap = Find.CurrentMap;

            foreach (MapParent mapParent in Find.WorldObjects.MapParents)
            {
                if (!mapParent.HasMap ||
                    (mapParent.Faction != null && !mapParent.Faction.IsPlayer))
                {
                    continue;
                }

                Map? map = mapParent.Map;
                if (map == null)
                {
                    continue;
                }

                colonyTabs.Add(new ASTab(
                    mapParent.LabelCap,
                    map.Tile,
                    map.Tile.tileId,
                    string.Empty));

                if (currentMap == map || selectedTile == -1)
                {
                    selectedTile = map.Tile;
                }
            }

            ASTabBar colonyBar = new(colonyTabs.ToArray());
            ASTabBar ruleTypeBar = new(Array.Empty<ASTab>());

            AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            colonyBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "RefreshCurrent");

            if (selectedTile != -1)
            {
                colonyBar.ForceSelectedByTile(selectedTile);
                AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
            }
            else
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            }

            return false;
        }
        catch (Exception exception)
        {
            Log.Error($"Auto Seller Plus could not rebuild the Auto Sell window after loading: {exception}");

            AutoSellerPlusWindowAccess.ColonyField.SetValue(
                __instance,
                new ASTabBar(Array.Empty<ASTab>()));
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);
            return false;
        }
    }
}

/// <summary>
/// Rebuild rule tabs for the selected settlement only. Components available on
/// another map must not create tabs that point to missing components here.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "RefreshCurrent")]
internal static class AutoSellerPlusSettlementRuleTabsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                colonyBar.CurrentIndex == -1)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    __instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                Log.Warning(
                    $"[Auto Seller Plus] No loaded map found for selected settlement tile {colonyBar.CurrentTile}; keeping fallback UI.");
                return false;
            }

            List<Type> baseRules = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            var ruleTabs = new List<(int Priority, int OriginalIndex, ASTab Tab)>();

            for (int index = 0; index < baseRules.Count; index++)
            {
                Type ruleType = baseRules[index];
                try
                {
                    if (map.GetComponent(ruleType) is not IRuleComp ruleComp)
                    {
                        continue;
                    }

                    ruleTabs.Add((
                        ruleComp.Priority,
                        index,
                        new ASTab(ruleComp.TabName, index, string.Empty)));
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        $"[Auto Seller Plus] Skipped rule component '{ruleType.FullName}' on settlement tile {map.Tile}: {exception}");
                }
            }

            var orderedTabs = ruleTabs
                .OrderBy(entry => entry.Priority)
                .ThenBy(entry => entry.OriginalIndex)
                .ToArray();

            ASTabBar ruleTypeBar = orderedTabs.Length > 0
                ? new ASTabBar(orderedTabs.Select(entry => entry.Tab).ToArray())
                : AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();

            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);

            if (orderedTabs.Length > 0)
            {
                ruleTypeBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "ChangeList");
                ruleTypeBar.ForceSelectedByValue(orderedTabs[0].OriginalIndex);
            }
            else
            {
                Log.Warning(
                    $"[Auto Seller Plus] No usable rule components for settlement tile {map.Tile}. " +
                    $"Registered types: {baseRules.Count} ({string.Join(", ", baseRules.Select(type => type.FullName))}); " +
                    $"ASMapComp present: {map.GetComponent<ASMapComp>() != null}. " +
                    "Fallback tab, toolbar, and empty list area will remain available.");
            }

            Log.Message(
                $"[Auto Seller Plus] Rebuilt Auto Seller rule tabs for settlement tile {map.Tile}: " +
                $"{orderedTabs.Length}/{baseRules.Count} available components. " +
                $"Types: {string.Join(", ", orderedTabs.Select(entry => entry.Tab.Label))}.");
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Error($"[Auto Seller Plus] Rule-tab rebuild failed; fallback UI retained: {exception}");
        }

        return false;
    }
}

}

/// <summary>
/// A rule component can be absent on one settlement after mod-list changes.
/// Do not pass a null component into ASMainTabList.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "ChangeList")]
internal static class AutoSellerPlusSafeChangeListPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance)
    {
        try
        {
            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
                AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is not ASTabBar ruleBar)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            int ruleIndex = ruleBar.CurrentIndex;
            if (colonyBar.CurrentIndex == -1 || ruleIndex < 0)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            Map? map = Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile);
            if (map == null)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            List<Type> ruleTypes = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            if (ruleIndex >= ruleTypes.Count)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            IRuleComp? comp = map.GetComponent(ruleTypes[ruleIndex]) as IRuleComp;
            AutoSellerPlusWindowAccess.MainListField.SetValue(
                __instance,
                comp == null ? null : new ASMainTabList(comp, map));
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            Log.Warning($"Auto Seller Plus could not select the current settlement's rule list: {exception}");
        }

        return false;
    }
}

/// <summary>
/// Draw Auto Seller's action/options buttons using the same settlement-specific
/// rule-type lookup as the repaired tab list. This also supports the fallback
/// ASMapComp tab when the rule registry omitted it after a mod-list change.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), nameof(MainTabWindow_AutoSell.TopButtonBar))]
internal static class AutoSellerPlusSafeTopButtonBarPatch
{
    [HarmonyPrefix]
    private static bool Prefix(
        MainTabWindow_AutoSell __instance,
        Rect inRect,
        ref float __result)
    {
        Rect createRect = new(
            inRect.x + 10f,
            inRect.y,
            MainTabWindow_AutoSell.ButtonSize.x,
            MainTabWindow_AutoSell.ButtonSize.y);

        Text.Font = GameFont.Small;
        GUI.color = Color.white;

        Map? map = AutoSellerPlusWindowAccess.GetSelectedMap(__instance);
        int selectedRuleValue =
            AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is ASTabBar ruleBar
                ? ruleBar.CurrentIndex
                : AutoSellerPlusWindowAccess.FallbackRuleTabValue;

        IRuleComp? ruleComp = null;
        if (map != null && selectedRuleValue != AutoSellerPlusWindowAccess.FallbackRuleTabValue)
        {
            List<Type> ruleTypes = AutoSellerPlusWindowAccess.GetRuleTypes(map);
            if (selectedRuleValue >= 0 && selectedRuleValue < ruleTypes.Count)
            {
                ruleComp = map.GetComponent(ruleTypes[selectedRuleValue]) as IRuleComp;
            }
        }

        if (ruleComp != null && map != null)
        {
            Rect chainRect = new(
                inRect.x + 10f,
                createRect.yMax + 10f,
                30f,
                30f);
            Rect additionalRect = new(
                createRect.xMax + 10f,
                createRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);

            if (Widgets.ButtonText(
                    createRect,
                    "RWAutoSell.CreateRuleShort".Translate(),
                    true, true, true, null))
            {
                ASLibMod.SetActive<IRuleComp>(ruleComp);
                Find.WindowStack.Add(new ASRuleNodesDialog(map, ruleComp, false));
            }

            if (ruleComp.AdditonalName != string.Empty &&
                Widgets.ButtonText(additionalRect, ruleComp.AdditonalName, true, true, true, null))
            {
                Window? additionalWindow = ruleComp.AdditionalWindow();
                if (additionalWindow != null)
                {
                    Find.WindowStack.Add(additionalWindow);
                }
            }

            Rect optionRect = new(
                inRect.xMax - MainTabWindow_AutoSell.ButtonSize.x,
                inRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);
            Rect importRect = new(
                optionRect.x - MainTabWindow_AutoSell.ButtonSize.x - 10f,
                inRect.y,
                MainTabWindow_AutoSell.ButtonSize.x,
                MainTabWindow_AutoSell.ButtonSize.y);

            if (ruleComp.OptionName != string.Empty &&
                Widgets.ButtonText(optionRect, ruleComp.OptionName, true, true, true, null))
            {
                Window? optionsWindow = ruleComp.OptionsWindow();
                if (optionsWindow != null)
                {
                    Find.WindowStack.Add(optionsWindow);
                }
            }

            if (Widgets.ButtonText(
                    importRect,
                    "RWAutoSell.Import".Translate(),
                    true, true, true, null))
            {
                Window? importWindow = AutoSellerPlusWindowAccess.CreateImportWindow(ruleComp);
                if (importWindow != null)
                {
                    Find.WindowStack.Add(importWindow);
                }
            }

            Texture2D? chainTexture = AutoSellerPlusWindowAccess.GetChainTexture();
            if (ruleComp.ChainsAllowed &&
                chainTexture != null &&
                Widgets.ButtonImage(chainRect, chainTexture, true, null))
            {
                Find.WindowStack.Add(new ASRuleNodesDialog(map, ruleComp, true));
            }

            __result = ruleComp.ChainsAllowed ? chainRect.yMax : createRect.yMax;
            return false;
        }

        // The selected settlement has no usable IRuleComp. Keep the whole
        // toolbar visible, but disable actions that would otherwise mutate
        // nonexistent rule data. The settlement behaviour window remains
        // independently accessible through reflection.
        float buttonWidth = MainTabWindow_AutoSell.ButtonSize.x;
        float buttonHeight = MainTabWindow_AutoSell.ButtonSize.y;
        Rect saveRect = new(createRect.xMax + 8f, inRect.y, 118f, buttonHeight);
        Rect loadRect = new(saveRect.xMax + 8f, inRect.y, 118f, buttonHeight);
        Rect optionRectFallback = new(
            inRect.xMax - buttonWidth,
            inRect.y,
            buttonWidth,
            buttonHeight);
        Rect importRectFallback = new(
            optionRectFallback.x - buttonWidth - 8f,
            inRect.y,
            buttonWidth,
            buttonHeight);

        bool previousEnabled = GUI.enabled;
        GUI.enabled = false;
        Widgets.ButtonText(createRect, "RWAutoSell.CreateRuleShort".Translate());
        Widgets.ButtonText(saveRect, Translator.Translate("AutoSellerPlus_SaveRules"));
        Widgets.ButtonText(loadRect, Translator.Translate("AutoSellerPlus_LoadRules"));
        Widgets.ButtonText(importRectFallback, "RWAutoSell.Import".Translate());
        GUI.enabled = previousEnabled;

        if (Widgets.ButtonText(
                optionRectFallback,
                "RWAutoSell.TradeBehaviour".Translate()))
        {
            if (map != null)
            {
                Window? settingsWindow = AutoSellerPlusWindowAccess.CreateSettlementSettingsWindow(map);
                if (settingsWindow != null)
                {
                    Find.WindowStack.Add(settingsWindow);
                }
                else
                {
                    Messages.Message(
                        Translator.Translate("AutoSellerPlus_SettingsUnavailable").ToString(),
                        MessageTypeDefOf.RejectInput);
                }
            }
        }

        Rect rebuildRect = new(inRect.x + 10f, inRect.y + buttonHeight + 6f, 150f, 30f);
        if (Widgets.ButtonText(rebuildRect, Translator.Translate("AutoSellerPlus_RebuildRules")))
        {
            AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
        }

        __result = rebuildRect.yMax;
        return false;
    }
}

}

/// <summary>
/// Avoid indexing an empty rule-tab list while the world has no usable
/// Auto Seller rule component.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "DoWindowContents")]
internal static class AutoSellerPlusSafeWindowContentsPatch
{
    private static string? lastRenderError;
    private static bool waitingLogged;

    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance, Rect inRect)
    {
        waitingLogged = false;

        try
        {
            // Force the same fallback drawing path even during partial
            // initialization. Do not let an empty tab list hide all controls.
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar)
            {
                colonyBar = new ASTabBar(Array.Empty<ASTab>());
                AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            }

            Rect colonyRect = new(
                inRect.x,
                inRect.y,
                inRect.width,
                MainTabWindow_AutoSell.ButtonSize.y);
            float colonyBottom = colonyBar.DrawTabs(colonyRect);

            Map? map = AutoSellerPlusWindowAccess.GetSelectedMap(__instance);

            if (AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is not ASTabBar ruleTypeBar ||
                ruleTypeBar.CurrentIndex == -1)
            {
                ruleTypeBar = AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            }

            Rect ruleRect = new(
                inRect.x,
                colonyBottom + 5f,
                inRect.width,
                MainTabWindow_AutoSell.ButtonSize.y);
            float ruleBottom = ruleTypeBar.DrawTabs(ruleRect);

            IRuleComp? ruleComp = null;
            if (map != null && ruleTypeBar.CurrentIndex != AutoSellerPlusWindowAccess.FallbackRuleTabValue)
            {
                List<Type> ruleTypes = AutoSellerPlusWindowAccess.GetRuleTypes(map);
                int ruleIndex = ruleTypeBar.CurrentIndex;
                if (ruleIndex >= 0 && ruleIndex < ruleTypes.Count)
                {
                    ruleComp = map.GetComponent(ruleTypes[ruleIndex]) as IRuleComp;
                }
            }

            ASMainTabList? mainList = null;
            if (map != null && ruleComp != null)
            {
                mainList = AutoSellerPlusWindowAccess.MainListField.GetValue(__instance) as ASMainTabList;
                if (mainList == null || mainList.RootComp != ruleComp)
                {
                    mainList = new ASMainTabList(ruleComp, map);
                    AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, mainList);
                }
            }
            else
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            }

            Rect buttonRect = new(
                inRect.x,
                ruleBottom + 5f,
                inRect.width,
                MainTabWindow_AutoSell.ButtonSize.y);
            float buttonBottom = __instance.TopButtonBar(buttonRect);

            Rect contentRect = new(
                0f,
                buttonBottom + 10f,
                inRect.width,
                Math.Max(0f, inRect.height - buttonBottom - 10f));
            Widgets.DrawLineHorizontal(15f, contentRect.y, Math.Max(0f, contentRect.width - 30f));

            Rect listRect = new(
                15f,
                contentRect.y + 5f,
                Math.Max(0f, contentRect.width - 30f),
                Math.Max(0f, contentRect.height - 5f));

            if (mainList != null)
            {
                mainList.Draw(listRect);
            }
            // If no rule component exists, intentionally leave this region
            // empty rather than replacing the whole UI with a no-rules message.

            lastRenderError = null;
        }
        catch (Exception exception)
        {
            string error = exception.ToString();
            if (!string.Equals(lastRenderError, error, StringComparison.Ordinal))
            {
                Log.Error($"[Auto Seller Plus] Auto Seller fallback UI rendering failed: {exception}");
                lastRenderError = error;
            }

            // Emergency best-effort toolbar and blank-list fallback.
            try
            {
                Map? map = AutoSellerPlusWindowAccess.GetSelectedMap(__instance);
                Rect emergencyButtons = new(
                    inRect.x,
                    inRect.y + MainTabWindow_AutoSell.ButtonSize.y * 2f + 10f,
                    inRect.width,
                    MainTabWindow_AutoSell.ButtonSize.y);
                float buttonBottom = __instance.TopButtonBar(emergencyButtons);
                Widgets.DrawLineHorizontal(
                    15f,
                    buttonBottom + 10f,
                    Math.Max(0f, inRect.width - 30f));
            }
            catch (Exception fallbackException)
            {
                Log.Error($"[Auto Seller Plus] Emergency toolbar rendering also failed: {fallbackException}");
            }
        }

        return false;
    }
}

}

/// <summary>
/// If the selected settlement has no matching component, render a message
/// rather than calling Draw on a null MainList.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "DoTab")]
internal static class AutoSellerPlusSafeDoTabPatch
{
    [HarmonyPrefix]
    private static bool Prefix(
        MainTabWindow_AutoSell __instance,
        Rect inrect,
        Map map,
        IRuleComp comp)
    {
        if (comp != null &&
            AutoSellerPlusWindowAccess.MainListField.GetValue(__instance) is ASMainTabList)
        {
            return true;
        }

        Widgets.DrawLineHorizontal(15f, inrect.y, inrect.width - 30f);
        AutoSellerPlusWindowAccess.ShowNoRulesMessage(inrect);
        return false;
    }
}

/// <summary>
/// The constructor value is only a fallback. When a save contains its own
/// sharedcomp value, Auto Seller's normal Scribe loading replaces this default.
/// </summary>
[HarmonyPatch]
internal static class AutoSellerPlusSettlementSettingsDefaultPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Constructor(typeof(ASGameComp), new[] { typeof(Game) })
        ?? throw new MissingMethodException(typeof(ASGameComp).FullName, ".ctor(Game)");

    [HarmonyPostfix]
    private static void Postfix(ASGameComp __instance)
    {
        __instance.sharedcomp = AutoSellerPlusMod.Settings.DefaultShareSettlementSettings;
    }
}
