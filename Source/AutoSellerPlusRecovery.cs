using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RWASFilterLib;
using RWAutoSell;
using RWASWidgets;
using UnityEngine;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Configurable default values for Auto Seller's shared settlement and map behaviour settings.
/// A value already stored in a save is still loaded normally by Auto Seller.
/// </summary>
public sealed class AutoSellerPlusSettings : ModSettings
{
    public bool DefaultShareSettlementSettings;

    // Values are stored by the Auto Seller member name so the defaults remain
    // stable even if the settings are displayed in a different order.
    public Dictionary<string, string> MapBehaviourDefaults = new(StringComparer.Ordinal);

    private Vector2 mapBehaviourScrollPosition;

    public override void ExposeData()
    {
        base.ExposeData();

        Scribe_Values.Look(
            ref DefaultShareSettlementSettings,
            "DefaultShareSettlementSettings",
            false);

        Scribe_Collections.Look(
            ref MapBehaviourDefaults,
            "MapBehaviourDefaults",
            LookMode.Value,
            LookMode.Value);

        MapBehaviourDefaults ??= new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public void Draw(Rect inRect)
    {
        AutoSellerPlusMapBehaviourDefaults.Draw(inRect, this, ref mapBehaviourScrollPosition);
    }
}

internal static class AutoSellerPlusWindowAccess
{
    private static readonly HashSet<int> reportedMapCompFallbackTiles = new();
    private static readonly HashSet<string> reportedDiscoveredRuleComponents = new(StringComparer.Ordinal);
    private static readonly HashSet<int> reportedDefaultComponentFailures = new();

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

        // The shared registry can be incomplete after loading a save with a
        // changed mod list. Inspect the map's own component collection as a
        // second source so already-loaded IRuleComp instances are not lost.
        foreach (IRuleComp ruleComp in map.components.OfType<IRuleComp>())
        {
            Type componentType = ruleComp.GetType();
            if (ruleTypes.Contains(componentType))
            {
                continue;
            }

            ruleTypes.Add(componentType);
            string reportKey = $"{map.Tile.tileId}:{componentType.AssemblyQualifiedName}";
            if (reportedDiscoveredRuleComponents.Add(reportKey))
            {
                Log.Warning(
                    $"[Auto Seller Plus] Recovered rule component '{componentType.FullName}' " +
                    $"directly from settlement tile {map.Tile}; it was missing from Auto Seller's registered rule types.");
            }
        }

        // Keep the built-in settlement rule as an explicit fallback too.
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

    internal static ASMapComp? EnsureDefaultRuleComponent(Map map)
    {
        ASMapComp? existing = map.GetComponent<ASMapComp>();
        if (existing != null)
        {
            return existing;
        }

        try
        {
            ConstructorInfo? constructor = typeof(ASMapComp).GetConstructors(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(candidate =>
                {
                    ParameterInfo[] parameters = candidate.GetParameters();
                    return parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(map);
                });

            if (constructor == null)
            {
                if (reportedDefaultComponentFailures.Add(map.Tile.tileId))
                {
                    Log.Error(
                        "[Auto Seller Plus] Could not create the built-in ASMapComp because no constructor accepting Map was found.");
                }
                return null;
            }

            ASMapComp? created = constructor.Invoke(new object[] { map }) as ASMapComp;
            if (created == null)
            {
                Log.Error("[Auto Seller Plus] Auto Seller ASMapComp constructor returned an incompatible object.");
                return null;
            }

            if (!map.components.Contains(created))
            {
                map.components.Add(created);
            }

            // Match the lifecycle callback normally called when a map is generated.
            // ASMapComp uses it to register itself with Auto Seller's map component list.
            try
            {
                MethodInfo? mapGenerated = AccessTools.Method(typeof(ASMapComp), "MapGenerated");
                mapGenerated?.Invoke(created, null);
            }
            catch (Exception lifecycleException)
            {
                Log.Warning(
                    $"[Auto Seller Plus] Created an empty ASMapComp, but its MapGenerated callback failed: {lifecycleException}");
            }

            Log.Warning(
                $"[Auto Seller Plus] Created an empty built-in ASMapComp for settlement tile {map.Tile} " +
                "because no usable rule component was available. New rules can now be created; existing save data was not copied or removed.");
            return created;
        }
        catch (Exception exception)
        {
            if (reportedDefaultComponentFailures.Add(map.Tile.tileId))
            {
                Log.Error($"[Auto Seller Plus] Could not create a fallback ASMapComp for settlement tile {map.Tile}: {exception}");
            }
            return null;
        }
    }

    internal static Map? GetSelectedMap(MainTabWindow_AutoSell instance)
    {
        if (ColonyField.GetValue(instance) is not ASTabBar colonyBar ||
            colonyBar.CurrentIndex == -1)
        {
            // Even if the settlement tab collection failed to initialize,
            // keep the rules window usable for the currently viewed map.
            return Find.CurrentMap;
        }

        return Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile)
            ?? Find.CurrentMap;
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
        AutoSellerPlusSettlementRuleTabsPatch.Rebuild(instance);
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
            else if (currentMap != null)
            {
                // A current map can still be valid even when it is not present
                // in the settlement tab collection (for example during a
                // partial initialization). Recover its rule components too.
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
        Rebuild(__instance);
        return false;
    }

    internal static void Rebuild(MainTabWindow_AutoSell instance)
    {
        try
        {
            ASTabBar? colonyBar =
                AutoSellerPlusWindowAccess.ColonyField.GetValue(instance) as ASTabBar;
            Map? map = colonyBar != null && colonyBar.CurrentIndex != -1
                ? Find.Maps.FirstOrDefault(candidate => candidate.Tile == colonyBar.CurrentTile)
                : Find.CurrentMap;

            if (map == null)
            {
                AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                    instance,
                    AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
                AutoSellerPlusWindowAccess.MainListField.SetValue(instance, null);
                Log.Warning("[Auto Seller Plus] No loaded map is available; keeping the fallback rules UI.");
                return;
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

            // No rules component survived loading: create the built-in empty
            // settlement component so rule creation/import/presets remain usable.
            if (ruleTabs.Count == 0)
            {
                AutoSellerPlusWindowAccess.EnsureDefaultRuleComponent(map);
                baseRules = AutoSellerPlusWindowAccess.GetRuleTypes(map);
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
                            $"[Auto Seller Plus] Skipped recovered rule component '{ruleType.FullName}' on settlement tile {map.Tile}: {exception}");
                    }
                }
            }

            var orderedTabs = ruleTabs
                .OrderBy(entry => entry.Priority)
                .ThenBy(entry => entry.OriginalIndex)
                .ToArray();

            ASTabBar ruleTypeBar = orderedTabs.Length > 0
                ? new ASTabBar(orderedTabs.Select(entry => entry.Tab).ToArray())
                : AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar();

            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(instance, ruleTypeBar);
            AutoSellerPlusWindowAccess.MainListField.SetValue(instance, null);

            if (orderedTabs.Length > 0)
            {
                ruleTypeBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(instance, "ChangeList");
                ruleTypeBar.ForceSelectedByValue(orderedTabs[0].OriginalIndex);
                if (map.GetComponent(baseRules[orderedTabs[0].OriginalIndex]) is IRuleComp selectedComp)
                {
                    AutoSellerPlusWindowAccess.MainListField.SetValue(
                        instance,
                        new ASMainTabList(selectedComp, map));
                }
            }
            else
            {
                Log.Warning(
                    $"[Auto Seller Plus] No usable rule components for settlement tile {map.Tile}. " +
                    "Fallback toolbar and empty list area will remain available.");
            }

            Log.Message(
                $"[Auto Seller Plus] Rebuilt Auto Seller rule tabs for settlement tile {map.Tile}: " +
                $"{orderedTabs.Length}/{baseRules.Count} available components. " +
                $"Types: {string.Join(", ", orderedTabs.Select(entry => entry.Tab.Label))}.");
        }
        catch (Exception exception)
        {
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                instance,
                AutoSellerPlusWindowAccess.CreateFallbackRuleTypeBar());
            AutoSellerPlusWindowAccess.MainListField.SetValue(instance, null);
            Log.Error($"[Auto Seller Plus] Rule-tab rebuild failed; fallback UI retained: {exception}");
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
            if (AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is not ASTabBar ruleBar)
            {
                AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
                return false;
            }

            int ruleIndex = ruleBar.CurrentIndex;
            Map? map = AutoSellerPlusWindowAccess.GetSelectedMap(__instance);
            if (map == null || ruleIndex < 0)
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

        if (map != null && ruleComp == null)
        {
            ASMapComp? recoveredComp = AutoSellerPlusWindowAccess.EnsureDefaultRuleComponent(map);
            if (recoveredComp != null)
            {
                AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
                ruleComp = recoveredComp;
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

        // Keep creation clickable even if the first recovery attempt failed.
        // Clicking retries component creation and opens the original rule editor.
        GUI.enabled = previousEnabled && map != null;
        bool createClicked = Widgets.ButtonText(
            createRect,
            "RWAutoSell.CreateRuleShort".Translate());
        GUI.enabled = previousEnabled;

        GUI.enabled = false;
        Widgets.ButtonText(saveRect, Translator.Translate("AutoSellerPlus_SaveRules"));
        Widgets.ButtonText(loadRect, Translator.Translate("AutoSellerPlus_LoadRules"));
        Widgets.ButtonText(importRectFallback, "RWAutoSell.Import".Translate());
        GUI.enabled = previousEnabled;

        if (createClicked && map != null)
        {
            ASMapComp? createComp = AutoSellerPlusWindowAccess.EnsureDefaultRuleComponent(map);
            if (createComp != null)
            {
                AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
                try
                {
                    ASLibMod.SetActive<IRuleComp>(createComp);
                    Find.WindowStack.Add(new ASRuleNodesDialog(map, createComp, false));
                }
                catch (Exception exception)
                {
                    Log.Error($"[Auto Seller Plus] Could not open the new-rule editor: {exception}");
                    Messages.Message(
                        Translator.Translate("AutoSellerPlus_CreateRuleUnavailable").ToString(),
                        MessageTypeDefOf.RejectInput);
                }
            }
            else
            {
                Messages.Message(
                    Translator.Translate("AutoSellerPlus_CreateRuleUnavailable").ToString(),
                    MessageTypeDefOf.RejectInput);
            }
        }

        GUI.enabled = previousEnabled && map != null;
        bool settingsClicked = Widgets.ButtonText(
            optionRectFallback,
            "RWAutoSell.TradeBehaviour".Translate());
        GUI.enabled = previousEnabled;

        if (settingsClicked && map != null)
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

        Rect rebuildRect = new(inRect.x + 10f, inRect.y + buttonHeight + 6f, 150f, 30f);
        if (Widgets.ButtonText(rebuildRect, Translator.Translate("AutoSellerPlus_RebuildRules")))
        {
            AutoSellerPlusWindowAccess.RequestRuleTabRebuild(__instance);
        }

        __result = rebuildRect.yMax;
        return false;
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
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance, Rect inRect)
    {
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

        // No usable rule component: preserve the tab body as an empty panel.
        Widgets.DrawLineHorizontal(15f, inrect.y, inrect.width - 30f);
        return false;
    }
}

/// <summary>
/// Auto Seller's settlement behaviour is stored on ASMapComp. These are the
/// eleven map behaviour controls exposed by Auto Seller's UI. The repetition
/// field is numeric; the other entries are Boolean toggles.
/// </summary>
internal static class AutoSellerPlusMapBehaviourDefaults
{
    private sealed class Option
    {
        public string Id { get; }
        public string TranslationKey { get; }
        public string FallbackLabel { get; }
        public string[] Aliases { get; }
        public string DefaultValue { get; }
        public bool IsNumeric { get; }

        public Option(
            string id,
            string translationKey,
            string fallbackLabel,
            string defaultValue,
            bool isNumeric,
            params string[] aliases)
        {
            Id = id;
            TranslationKey = translationKey;
            FallbackLabel = fallbackLabel;
            DefaultValue = defaultValue;
            IsNumeric = isNumeric;
            Aliases = aliases;
        }
    }

    private sealed class BoundOption
    {
        public Option Option { get; }
        public MemberInfo? Member { get; }

        public BoundOption(Option option, MemberInfo? member)
        {
            Option = option;
            Member = member;
        }
    }

    private static readonly Option[] options =
    {
        new("Stacktoggle", "RWAutoSell.Stacktoggle", "스택 단위 판매 동작 개선", "true", false,
            "stacktoggle", "improvedstack", "stackable"),
        new("AIToggle", "RWAutoSell.AIToggle", "AI에 위임", "true", false,
            "aitog", "aitrading", "aiselling"),
        new("Allowpartial", "RWAutoSell.Allowpartial", "개별 거래 허용", "false", false,
            "allowpartial", "partialtrade"),
        new("IncludeUnavailable", "RWAutoSell.IncludeUnavailable", "사용 불가 물품 포함", "false", false,
            "includeunavailable", "unavailableitems"),
        new("Repitition", "RWAutoSell.Repitition", "반복 횟수", "2", true,
            "repitition", "repetition", "repeatcount", "repetitions"),
        new("Prefered", "RWAutoSell.Prefered", "우선 협상자", "false", false,
            "prefered", "preferred", "prefernegotiator"),
        new("WardenSet", "RWAutoSell.WardenSet", "간수 작업 지정", "false", false,
            "wardenset", "iswarden", "warden"),
        new("HasPermits", "RWAutoSell.HasPermits", "작위 허가 보유", "false", false,
            "haspermits", "titlepermits", "permits"),
        new("IncEqip", "RWAutoSell.IncEqip", "장착 물품 포함", "false", false,
            "inceqip", "incequip", "includeequipped", "equippeditems"),
        new("IncInv", "RWAutoSell.IncInv", "소지품 포함", "false", false,
            "incinv", "includeinventory", "inventoryitems"),
        new("AltShop", "RWAutoSell.AltShop", "대체 쇼핑 목록 동작", "false", false,
            "altshop", "alternateshop", "alternateshopping")
    };

    private static readonly Lazy<IReadOnlyList<BoundOption>> boundOptions =
        new(ResolveOptions);

    private static readonly HashSet<string> missingOptionWarnings = new(StringComparer.Ordinal);

    internal static void Draw(
        Rect inRect,
        AutoSellerPlusSettings settings,
        ref Vector2 scrollPosition)
    {
        float width = Math.Max(0f, inRect.width - 18f);
        float rowHeight = 32f;
        float contentHeight = 28f + 30f + 52f + options.Length * rowHeight + 8f;

        const float topPadding = 42f;
        var viewRect = new Rect(
            inRect.x,
            inRect.y + topPadding,
            inRect.width,
            Math.Max(0f, inRect.height - topPadding));
        var contentRect = new Rect(0f, 0f, width, contentHeight);
        Widgets.BeginScrollView(viewRect, ref scrollPosition, contentRect);

        float y = 0f;
        Widgets.Label(
            new Rect(0f, y, width, 26f),
            Translator.Translate("AutoSellerPlus_MapBehaviourDefaultsTitle").ToString());
        y += 28f;

        bool share = settings.DefaultShareSettlementSettings;
        Widgets.CheckboxLabeled(
            new Rect(0f, y, width, 28f),
            Translator.Translate("AutoSellerPlus_ShareSettlementSettings").ToString(),
            ref share);
        settings.DefaultShareSettlementSettings = share;
        y += 30f;

        Text.Font = GameFont.Tiny;
        Widgets.Label(
            new Rect(24f, y, Math.Max(0f, width - 28f), 48f),
            Translator.Translate("AutoSellerPlus_MapBehaviourDefaultsDesc"));
        Text.Font = GameFont.Small;
        y += 52f;

        Map? currentMap = Find.CurrentMap;
        ASMapComp? currentComp = currentMap?.GetComponent<ASMapComp>();

        foreach (BoundOption bound in boundOptions.Value)
        {
            Option option = bound.Option;
            string label = GetLabel(option);

            if (bound.Member == null)
            {
                Widgets.Label(
                    new Rect(0f, y, width, rowHeight),
                    $"{label}  ({Translator.Translate("AutoSellerPlus_SettingUnavailable")})");
                WarnMissingOption(option);
                y += rowHeight;
                continue;
            }

            if (option.IsNumeric)
            {
                DrawNumericOption(
                    new Rect(0f, y, width, rowHeight),
                    label,
                    option,
                    bound.Member,
                    settings,
                    currentComp);
            }
            else
            {
                DrawBooleanOption(
                    new Rect(0f, y, width, rowHeight),
                    label,
                    option,
                    bound.Member,
                    settings,
                    currentComp);
            }

            y += rowHeight;
        }

        Widgets.EndScrollView();
    }

    internal static void ApplyDefaults(ASMapComp component)
    {
        foreach (BoundOption bound in boundOptions.Value)
        {
            if (bound.Member == null ||
                !AutoSellerPlusMod.Settings.MapBehaviourDefaults.TryGetValue(
                    bound.Option.Id,
                    out string? serializedValue))
            {
                continue;
            }

            try
            {
                object? converted = ConvertStoredValue(serializedValue, GetMemberType(bound.Member));
                if (converted != null)
                {
                    SetMemberValue(bound.Member, component, converted);
                }
            }
            catch (Exception exception)
            {
                Log.Error(
                    $"[Auto Seller Plus] Could not apply map behaviour default '{bound.Option.Id}' " +
                    $"to {bound.Member.Name}: {exception}");
            }
        }
    }

    private static void DrawBooleanOption(
        Rect rect,
        string label,
        Option option,
        MemberInfo member,
        AutoSellerPlusSettings settings,
        ASMapComp? currentComp)
    {
        bool value = TryGetStoredBoolean(settings, option, out bool storedValue)
            ? storedValue
            : TryReadCurrentValue(member, currentComp, out object? currentValue) &&
              currentValue is bool currentBool
                ? currentBool
                : bool.Parse(option.DefaultValue);

        if (!settings.MapBehaviourDefaults.ContainsKey(option.Id))
        {
            settings.MapBehaviourDefaults[option.Id] = value.ToString();
        }

        bool originalValue = value;
        Widgets.CheckboxLabeled(rect, label, ref value);
        if (value != originalValue)
        {
            settings.MapBehaviourDefaults[option.Id] = value.ToString();
        }
    }

    private static void DrawNumericOption(
        Rect rect,
        string label,
        Option option,
        MemberInfo member,
        AutoSellerPlusSettings settings,
        ASMapComp? currentComp)
    {
        Type memberType = GetMemberType(member);
        string value = settings.MapBehaviourDefaults.TryGetValue(option.Id, out string? storedValue)
            ? storedValue
            : TryReadCurrentValue(member, currentComp, out object? currentValue) && currentValue != null
                ? Convert.ToString(currentValue, System.Globalization.CultureInfo.InvariantCulture) ?? option.DefaultValue
                : option.DefaultValue;

        if (!settings.MapBehaviourDefaults.ContainsKey(option.Id))
        {
            settings.MapBehaviourDefaults[option.Id] = value;
        }

        Widgets.Label(new Rect(rect.x, rect.y, rect.width * 0.58f, rect.height), label);
        string edited = Widgets.TextField(
            new Rect(rect.x + rect.width * 0.60f, rect.y + 2f, rect.width * 0.34f, rect.height - 4f),
            value);

        if (!string.Equals(edited, value, StringComparison.Ordinal))
        {
            settings.MapBehaviourDefaults[option.Id] = edited;
        }

        if (TryParseNumeric(edited, memberType, out object? parsed) && parsed != null)
        {
            string normalized = Convert.ToString(parsed, System.Globalization.CultureInfo.InvariantCulture)
                ?? option.DefaultValue;
            settings.MapBehaviourDefaults[option.Id] = normalized;
        }
    }

    private static bool TryGetStoredBoolean(
        AutoSellerPlusSettings settings,
        Option option,
        out bool value)
    {
        if (settings.MapBehaviourDefaults.TryGetValue(option.Id, out string? stored) &&
            bool.TryParse(stored, out value))
        {
            return true;
        }

        value = false;
        return false;
    }

    private static bool TryReadCurrentValue(
        MemberInfo member,
        ASMapComp? component,
        out object? value)
    {
        value = null;
        if (component == null)
        {
            return false;
        }

        try
        {
            value = GetMemberValue(member, component);
            return value != null;
        }
        catch (Exception exception)
        {
            Log.Warning(
                $"[Auto Seller Plus] Could not read Auto Seller setting '{member.Name}' " +
                $"from the current settlement: {exception.Message}");
            return false;
        }
    }

    private static IReadOnlyList<BoundOption> ResolveOptions()
    {
        List<MemberInfo> members = GetInstanceMembers()
            .Where(member => IsSupportedSettingType(GetMemberType(member)))
            .ToList();

        var result = new List<BoundOption>(options.Length);
        foreach (Option option in options)
        {
            MemberInfo? member = members
                .Select(candidate => new
                {
                    Member = candidate,
                    Score = GetMatchScore(candidate.Name, option.Aliases)
                })
                .Where(candidate => candidate.Score > 0)
                .OrderByDescending(candidate => candidate.Score)
                .Select(candidate => candidate.Member)
                .FirstOrDefault();

            result.Add(new BoundOption(option, member));
        }

        string found = string.Join(", ", result
            .Where(entry => entry.Member != null)
            .Select(entry => $"{entry.Option.Id}={entry.Member!.Name}"));
        Log.Message(
            $"[Auto Seller Plus] Resolved {result.Count(entry => entry.Member != null)}/{options.Length} " +
            $"Auto Seller map behaviour defaults: {found}");

        return result;
    }

    private static IEnumerable<MemberInfo> GetInstanceMembers()
    {
        for (Type? type = typeof(ASMapComp); type != null; type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(
                         BindingFlags.Instance |
                         BindingFlags.Public |
                         BindingFlags.NonPublic |
                         BindingFlags.DeclaredOnly))
            {
                if (!field.IsStatic && !field.IsInitOnly)
                {
                    yield return field;
                }
            }

            foreach (PropertyInfo property in type.GetProperties(
                         BindingFlags.Instance |
                         BindingFlags.Public |
                         BindingFlags.NonPublic |
                         BindingFlags.DeclaredOnly))
            {
                MethodInfo? getter = property.GetGetMethod(true);
                MethodInfo? setter = property.GetSetMethod(true);
                if (getter != null &&
                    setter != null &&
                    !getter.IsStatic &&
                    !setter.IsStatic &&
                    property.GetIndexParameters().Length == 0)
                {
                    yield return property;
                }
            }
        }
    }

    private static int GetMatchScore(string memberName, IEnumerable<string> aliases)
    {
        string normalizedName = Normalize(memberName);
        int bestScore = 0;

        foreach (string alias in aliases)
        {
            string normalizedAlias = Normalize(alias);
            if (normalizedAlias.Length == 0)
            {
                continue;
            }

            int score = normalizedName.Equals(normalizedAlias, StringComparison.Ordinal)
                ? 1000
                : normalizedName.EndsWith(normalizedAlias, StringComparison.Ordinal)
                    ? 900
                    : normalizedName.Contains(normalizedAlias, StringComparison.Ordinal)
                        ? 700
                        : 0;
            bestScore = Math.Max(bestScore, score);
        }

        return bestScore;
    }

    private static string Normalize(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static bool IsSupportedSettingType(Type type) =>
        type == typeof(bool) ||
        type == typeof(int) ||
        type == typeof(float) ||
        type == typeof(double);

    private static Type GetMemberType(MemberInfo member) => member switch
    {
        FieldInfo field => field.FieldType,
        PropertyInfo property => property.PropertyType,
        _ => throw new InvalidOperationException($"Unsupported member type: {member.MemberType}")
    };

    private static object? GetMemberValue(MemberInfo member, object instance) => member switch
    {
        FieldInfo field => field.GetValue(instance),
        PropertyInfo property => property.GetValue(instance),
        _ => null
    };

    private static void SetMemberValue(MemberInfo member, object instance, object value)
    {
        switch (member)
        {
            case FieldInfo field:
                field.SetValue(instance, value);
                break;
            case PropertyInfo property:
                property.SetValue(instance, value);
                break;
        }
    }

    private static object? ConvertStoredValue(string value, Type targetType)
    {
        if (targetType == typeof(bool) && bool.TryParse(value, out bool boolean))
        {
            return boolean;
        }

        if (targetType == typeof(int) &&
            int.TryParse(value, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out int integer))
        {
            return integer;
        }

        if (targetType == typeof(float) &&
            float.TryParse(value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float single))
        {
            return single;
        }

        if (targetType == typeof(double) &&
            double.TryParse(value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double number))
        {
            return number;
        }

        return null;
    }

    private static bool TryParseNumeric(string value, Type targetType, out object? parsed)
    {
        parsed = ConvertStoredValue(value, targetType);
        return parsed != null;
    }

    private static string GetLabel(Option option)
    {
        string translated = Translator.Translate(option.TranslationKey).ToString();
        return string.IsNullOrWhiteSpace(translated) || translated == option.TranslationKey
            ? option.FallbackLabel
            : translated;
    }

    private static void WarnMissingOption(Option option)
    {
        if (missingOptionWarnings.Add(option.Id))
        {
            Log.Warning(
                $"[Auto Seller Plus] Could not find the Auto Seller ASMapComp member for map behaviour option " +
                $"'{option.Id}'. The option is visible but cannot be applied until the Auto Seller member is mapped.");
        }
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

/// <summary>
/// Apply the saved map behaviour defaults to newly constructed settlement
/// components. Values loaded from an existing save are restored afterwards by
/// Auto Seller's normal Scribe loading process.
/// </summary>
[HarmonyPatch]
internal static class AutoSellerPlusMapBehaviourDefaultsPatch
{
    private static MethodBase TargetMethod() =>
        typeof(ASMapComp).GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 1 && parameters[0].ParameterType == typeof(Map);
            })
        ?? throw new MissingMethodException(typeof(ASMapComp).FullName, ".ctor(Map)");

    [HarmonyPostfix]
    private static void Postfix(ASMapComp __instance)
    {
        AutoSellerPlusMapBehaviourDefaults.ApplyDefaults(__instance);
    }
}
