using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RWAutoSell;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Auto Seller has a dedicated Dynamic Trade Interface binding in
/// ASMod.KnownModbinds(). Its generic window scan also finds the private
/// List<Tradeable> field and creates a second, incompatible entry with
/// PostOpen/FillMainRect hooks enabled.
///
/// The generic entry can ask Harmony to patch a missing declared PostOpen
/// override (the dedicated entry explicitly disables that hook). Disable
/// only the generic entry; leave the dedicated compatibility entry enabled.
/// Also guard other auto-detected windows whose declared PostOpen override
/// does not exist, because Auto Seller's PatchWhitelist does not null-check it.
/// </summary>
[HarmonyPatch(
    typeof(WindowFieldContainer),
    MethodType.Constructor,
    new[] { typeof(Type), typeof(FieldInfo), typeof(bool) })]
internal static class AutoSellerPlusDynamicTradeBindingFix
{
    private const string DynamicTradeWindowType =
        "DynamicTradeInterface.UserInterface.Window_DynamicTrade";

    private static readonly HashSet<string> ReportedDuplicateBindings = new(StringComparer.Ordinal);

    [HarmonyPostfix]
    private static void Postfix(WindowFieldContainer __instance, object[] __args)
    {
        if (__args.Length < 2 ||
            __args[0] is not Type windowType ||
            __args[1] is not FieldInfo detectedTradeableField)
        {
            return;
        }

        // A null FieldInfo is used by Auto Seller's dedicated KnownModbinds entry.
        // Do not change that compatibility entry.
        if (string.Equals(
                windowType.FullName,
                DynamicTradeWindowType,
                StringComparison.Ordinal))
        {
            __instance.WhiteListed = false;

            string reportKey = $"{DynamicTradeWindowType}.{detectedTradeableField.Name}";
            if (ReportedDuplicateBindings.Add(reportKey))
            {
                // This is an expected compatibility action, not a failure.
                // Log once as information so it does not look like the cause
                // of unrelated Auto Seller rule-list problems.
                Log.Message(
                    "[Auto Seller Plus] Compatibility: disabled duplicate generic Auto Seller binding for " +
                    $"{reportKey}; the dedicated KnownModbinds entry remains responsible for this window.");
            }
            return;
        }

        // Auto Seller calls GetMethod("PostOpen", DeclaredOnly | Public | Instance)
        // and passes the result to Harmony without checking for null. If a generic
        // trade window has no declared public override, leave that hook disabled.
        MethodInfo? declaredPostOpen = windowType.GetMethod(
            "PostOpen",
            BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public);

        if (declaredPostOpen == null && __instance.dopostopen)
        {
            __instance.dopostopen = false;
            Log.Warning(
                "[Auto Seller Plus] Disabled Auto Seller PostOpen hook because the " +
                $"auto-detected window has no declared public override: {windowType.FullName} " +
                $"(field: {detectedTradeableField.Name}).");
        }
    }
}
