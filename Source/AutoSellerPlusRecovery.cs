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
        // Keep the original delayed-initialization behavior until Auto Seller is ready.
        if (!ASLibMod.Initialised)
        {
            return true;
        }

        try
        {
            var colonyTabs = new List<ASTab>();
            var eligibleMaps = new List<Map>();
            PlanetTile selectedTile = -1;
            Map currentMap = Find.CurrentMap;

            foreach (MapParent mapParent in Find.WorldObjects.MapParents)
            {
                if (!mapParent.HasMap ||
                    (mapParent.Faction != null && !mapParent.Faction.IsPlayer))
                {
                    continue;
                }

                Map map = mapParent.Map;
                if (map == null)
                {
                    continue;
                }

                eligibleMaps.Add(map);
                colonyTabs.Add(new ASTab(
                    mapParent.LabelCap,
                    map.Tile,
                    map.Tile.tileId,
                    string.Empty));

                if (currentMap == map)
                {
                    selectedTile = map.Tile;
                }
                else if (selectedTile == -1)
                {
                    selectedTile = map.Tile;
                }
            }

            Map? selectedMap = eligibleMaps.FirstOrDefault(map => map.Tile == selectedTile);
            List<Type> baseRules = ASLibMod.GetSingleton?.GetBaseRules ?? new List<Type>();

            // Build one tab per rule-component type that is present on at least
            // one eligible map. Keep the original GetBaseRules index in ASTab.Index.
            // Sorting by priority and then original index is stable and permits
            // duplicate priorities, unlike SortedList<int, ASTab>.
            var ruleTabs = new List<(int Priority, int OriginalIndex, ASTab Tab)>();
            IEnumerable<Map> mapsToCheck = selectedMap == null
                ? eligibleMaps
                : eligibleMaps.OrderBy(map => map == selectedMap ? 0 : 1);

            for (int index = 0; index < baseRules.Count; index++)
            {
                Type ruleType = baseRules[index];
                IRuleComp? ruleComp = null;

                foreach (Map map in mapsToCheck)
                {
                    try
                    {
                        ruleComp = map.GetComponent(ruleType) as IRuleComp;
                    }
                    catch (Exception exception)
                    {
                        Log.Warning(
                            $"Auto Seller Plus skipped rule component '{ruleType.FullName}' on map {map.Tile}: {exception.Message}");
                    }

                    if (ruleComp != null)
                    {
                        break;
                    }
                }

                if (ruleComp == null)
                {
                    continue;
                }

                ruleTabs.Add((
                    ruleComp.Priority,
                    index,
                    new ASTab(ruleComp.TabName, index, string.Empty)));
            }

            ASTabBar colonyBar = new(colonyTabs.ToArray());
            ASTabBar ruleTypeBar = new(
                ruleTabs
                    .OrderBy(entry => entry.Priority)
                    .ThenBy(entry => entry.OriginalIndex)
                    .Select(entry => entry.Tab)
                    .ToArray());

            AutoSellerPlusWindowAccess.ColonyField.SetValue(__instance, colonyBar);
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(__instance, ruleTypeBar);
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);

            ruleTypeBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "ChangeList");
            colonyBar.OnClick += AutoSellerPlusWindowAccess.CreateHandler(__instance, "RefreshCurrent");

            if (selectedTile != -1)
            {
                colonyBar.ForceSelectedByTile(selectedTile);
            }

            return false;
        }
        catch (Exception exception)
        {
            Log.Error($"Auto Seller Plus could not rebuild the Auto Sell window after loading: {exception}");

            // Leave the window in a valid, non-throwing state. The content prefix
            // below displays a useful explanation instead of letting a stale list
            // or a null rule component blank the whole window.
            AutoSellerPlusWindowAccess.ColonyField.SetValue(
                __instance,
                new ASTabBar(Array.Empty<ASTab>()));
            AutoSellerPlusWindowAccess.RuleTypeBarField.SetValue(
                __instance,
                new ASTabBar(Array.Empty<ASTab>()));
            AutoSellerPlusWindowAccess.MainListField.SetValue(__instance, null);
            AutoSellerPlusWindowAccess.WaitInitField.SetValue(__instance, false);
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
            List<Type> baseRules = ASLibMod.GetSingleton?.GetBaseRules ?? new List<Type>();

            if (colonyBar.CurrentIndex == -1 ||
                ruleIndex < 0 ||
                ruleIndex >= baseRules.Count)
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

            IRuleComp? comp = map.GetComponent(baseRules[ruleIndex]) as IRuleComp;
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
/// Avoid indexing an empty rule-tab list while the world has no usable
/// Auto Seller rule component.
/// </summary>
[HarmonyPatch(typeof(MainTabWindow_AutoSell), "DoWindowContents")]
internal static class AutoSellerPlusSafeWindowContentsPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MainTabWindow_AutoSell __instance, Rect inRect)
    {
        if (!ASLibMod.Initialised)
        {
            return true;
        }

        if (AutoSellerPlusWindowAccess.ColonyField.GetValue(__instance) is not ASTabBar colonyBar ||
            colonyBar.CurrentIndex == -1)
        {
            return true;
        }

        if (AutoSellerPlusWindowAccess.RuleTypeBarField.GetValue(__instance) is not ASTabBar ruleBar)
        {
            AutoSellerPlusWindowAccess.ShowNoRulesMessage(inRect);
            return false;
        }

        List<Type> baseRules = ASLibMod.GetSingleton?.GetBaseRules ?? new List<Type>();
        if (ruleBar.CurrentIndex < 0 || ruleBar.CurrentIndex >= baseRules.Count)
        {
            AutoSellerPlusWindowAccess.ShowNoRulesMessage(inRect);
            return false;
        }

        return true;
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
