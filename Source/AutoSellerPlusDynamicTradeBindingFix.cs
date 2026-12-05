using System;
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
/// </summary>
[HarmonyPatch(
    typeof(WindowFieldContainer),
    MethodType.Constructor,
    new[] { typeof(Type), typeof(FieldInfo), typeof(bool) })]
internal static class AutoSellerPlusDynamicTradeBindingFix
{
    private const string DynamicTradeWindowType =
        "DynamicTradeInterface.UserInterface.Window_DynamicTrade";

    [HarmonyPostfix]
    private static void Postfix(WindowFieldContainer __instance, object[] __args)
    {
        if (__args.Length < 2 ||
            __args[0] is not Type windowType ||
            __args[1] is not FieldInfo detectedTradeableField)
        {
            return;
        }

        if (!string.Equals(
                windowType.FullName,
                DynamicTradeWindowType,
                StringComparison.Ordinal) ||
            detectedTradeableField == null)
        {
            return;
        }

        // This is the generic auto-detected entry. The special KnownModbinds
        // entry passes a null FieldInfo and therefore remains whitelisted.
        __instance.WhiteListed = false;

        Log.Warning(
            "[Auto Seller Plus] Disabled duplicate generic Auto Seller binding for " +
            $"{DynamicTradeWindowType}.{detectedTradeableField.Name}; " +
            "the dedicated KnownModbinds entry remains responsible for this window.");
    }
}
