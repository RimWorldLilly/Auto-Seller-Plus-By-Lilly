using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using HarmonyLib;
using RimWorld;
using Verse;

namespace AutoSellerPlusByLilly;

/// <summary>
/// Auto Seller's filter library emits only the literal "ASBindFail" when its
/// background window-binding routine cannot complete. Capture that message
/// once and write the reflection candidates and loader failures that were
/// hidden by the original generic log entry.
/// </summary>
[HarmonyPatch]
internal static class AutoSellerPlusASBindFailDiagnostics
{
    private static int reportWritten;

    private static MethodBase TargetMethod() =>
        AccessTools.Method(typeof(Log), nameof(Log.Message), new[] { typeof(string) })
        ?? throw new MissingMethodException(typeof(Log).FullName, "Message(string)");

    [HarmonyPrefix]
    private static void Prefix(object[] __args)
    {
        if (__args.Length == 0 ||
            __args[0] is not string message ||
            !string.Equals(message, "ASBindFail", StringComparison.Ordinal))
        {
            return;
        }

        if (Interlocked.Exchange(ref reportWritten, 1) != 0)
        {
            return;
        }

        try
        {
            Log.Error(BuildReport());
        }
        catch (Exception exception)
        {
            Log.Error($"[Auto Seller Plus] ASBindFail diagnostic collection itself failed: {exception}");
        }
    }

    private static string BuildReport()
    {
        var report = new StringBuilder(16_384);
        report.AppendLine("[Auto Seller Plus] Detailed diagnostics for Auto Seller's ASBindFail.");
        report.AppendLine($"Game tick: {Find.TickManager?.TicksGame.ToString() ?? "unavailable"}");
        report.AppendLine($"Thread: {Thread.CurrentThread.Name ?? "(unnamed)"} ({Thread.CurrentThread.ManagedThreadId})");
        report.AppendLine($"Runtime: {Environment.Version}");
        report.AppendLine("Captured stack:");
        report.AppendLine(new StackTrace(1, true).ToString());

        AppendAutoSellerState(report);
        AppendFilterLibraryState(report);
        AppendWindowCandidates(report);

        return report.ToString();
    }

    private static void AppendAutoSellerState(StringBuilder report)
    {
        report.AppendLine();
        report.AppendLine("=== RWAutoSell binding state ===");

        Type? asModType = FindType("RWAutoSell.ASMod");
        if (asModType == null)
        {
            report.AppendLine("RWAutoSell.ASMod: type not found in loaded assemblies.");
            return;
        }

        object? singleton = ReadStaticProperty(asModType, "GetSingleton");
        report.AppendLine($"ASMod type: {asModType.AssemblyQualifiedName}");
        report.AppendLine($"ASMod singleton: {(singleton == null ? "null" : singleton.GetType().FullName)}");
        report.AppendLine($"ASMod.loaded: {ReadMember(singleton, "loaded") ?? "unavailable"}");

        object? templateList = ReadStaticField(asModType, "tpl");
        if (templateList is IEnumerable templates)
        {
            int count = 0;
            foreach (object? template in templates)
            {
                if (template == null)
                {
                    continue;
                }

                count++;
                if (count > 200)
                {
                    report.AppendLine("ASMod.tpl: output limited to 200 entries.");
                    break;
                }

                report.AppendLine(
                    $"tpl[{count - 1}]: type={ReadMember(template, "WindowType") ?? "null"}, " +
                    $"tradeableField={ReadMember(template, "TradeableField") ?? "null"}, " +
                    $"whiteListed={ReadMember(template, "WhiteListed") ?? "?"}, " +
                    $"knownMod={ReadMember(template, "knownmod") ?? "?"}, " +
                    $"postOpen={ReadMember(template, "dopostopen") ?? "?"}, " +
                    $"windowContents={ReadMember(template, "dowindowcontent") ?? "?"}, " +
                    $"fill={ReadMember(template, "dofill") ?? "?"}");
            }

            report.AppendLine($"ASMod.tpl entries enumerated: {count}");
        }
        else
        {
            report.AppendLine($"ASMod.tpl: unavailable ({templateList?.GetType().FullName ?? "null"}).");
        }

        try
        {
            MethodInfo? getSettings = asModType.GetMethod(
                "GetSettings",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            object? settings = getSettings?.Invoke(null, null);
            object? whiteList = ReadMemberObject(settings, "WhiteList");
            if (whiteList is IDictionary dictionary)
            {
                report.AppendLine("Enabled Auto Seller trade-window whitelist entries:");
                int enabledCount = 0;
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (entry.Value is bool enabled && enabled)
                    {
                        report.AppendLine($"  {entry.Key}");
                        enabledCount++;
                    }
                }

                report.AppendLine($"Enabled whitelist count: {enabledCount}");
            }
            else
            {
                report.AppendLine("Auto Seller whitelist: unavailable.");
            }
        }
        catch (Exception exception)
        {
            report.AppendLine($"Reading Auto Seller settings failed: {exception}");
        }
    }

    private static void AppendFilterLibraryState(StringBuilder report)
    {
        report.AppendLine();
        report.AppendLine("=== RWASFilterLib state ===");

        Type? libraryType = FindType("RWASFilterLib.ASLibMod");
        if (libraryType == null)
        {
            report.AppendLine("RWASFilterLib.ASLibMod: type not found in loaded assemblies.");
            return;
        }

        report.AppendLine($"ASLibMod assembly: {libraryType.Assembly.FullName}");
        foreach (FieldInfo field in libraryType.GetFields(
                     BindingFlags.Public | BindingFlags.NonPublic |
                     BindingFlags.Static | BindingFlags.Instance |
                     BindingFlags.DeclaredOnly))
        {
            report.AppendLine(
                $"field: {field.FieldType.FullName} {field.Name} " +
                $"(static={field.IsStatic}, public={field.IsPublic})");
        }

        foreach (MethodInfo method in libraryType.GetMethods(
                     BindingFlags.Public | BindingFlags.NonPublic |
                     BindingFlags.Static | BindingFlags.Instance |
                     BindingFlags.DeclaredOnly)
                 .Where(method => method.Name.Contains("Thread", StringComparison.OrdinalIgnoreCase) ||
                                  method.Name.Contains("Bind", StringComparison.OrdinalIgnoreCase))
                 .Take(40))
        {
            string parameters = string.Join(
                ", ",
                method.GetParameters().Select(parameter =>
                    $"{parameter.ParameterType.FullName} {parameter.Name}"));
            report.AppendLine(
                $"method: {method.ReturnType.FullName} {method.Name}({parameters})");
        }

        report.AppendLine("ASLibMod.Threadex is where the generic ASBindFail message originated; its original code does not include the underlying cause in that message.");
    }

    private static void AppendWindowCandidates(StringBuilder report)
    {
        report.AppendLine();
        report.AppendLine("=== Loaded trade-window candidates and reflection loader errors ===");

        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        int assemblyCount = 0;
        int typeLoadErrorCount = 0;
        int windowCandidateCount = 0;

        foreach (Assembly assembly in assemblies.OrderBy(
                     assembly => assembly.GetName().Name,
                     StringComparer.OrdinalIgnoreCase))
        {
            List<string> loaderErrors = new();
            Type[] types = GetLoadableTypes(assembly, loaderErrors);
            bool relevantAssembly =
                (assembly.GetName().Name?.Contains("AutoSell", StringComparison.OrdinalIgnoreCase) ?? false) ||
                (assembly.GetName().Name?.Contains("RWAS", StringComparison.OrdinalIgnoreCase) ?? false) ||
                (assembly.GetName().Name?.Contains("DynamicTradeInterface", StringComparison.OrdinalIgnoreCase) ?? false);

            if (relevantAssembly || loaderErrors.Count > 0)
            {
                assemblyCount++;
                report.AppendLine($"Assembly: {assembly.FullName}");
                try
                {
                    report.AppendLine($"  Location: {assembly.Location}");
                }
                catch (Exception exception)
                {
                    report.AppendLine($"  Location unavailable: {exception.GetType().Name}");
                }
            }

            foreach (string loaderError in loaderErrors)
            {
                typeLoadErrorCount++;
                report.AppendLine($"  TYPE-LOAD-ERROR: {loaderError}");
            }

            foreach (Type type in types)
            {
                if (type.IsAbstract || !typeof(Window).IsAssignableFrom(type))
                {
                    continue;
                }

                FieldInfo[] fields;
                try
                {
                    fields = type.GetFields(
                        BindingFlags.Instance | BindingFlags.Public |
                        BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                }
                catch (Exception exception)
                {
                    if (relevantAssembly)
                    {
                        report.AppendLine($"  WINDOW-FIELD-ENUMERATION-FAILED: {type.FullName}: {exception}");
                    }
                    continue;
                }

                FieldInfo[] tradeableFields = fields
                    .Where(field => IsTradeableList(field.FieldType))
                    .ToArray();

                bool explicitlyRelevant =
                    type.FullName?.Contains("Trade", StringComparison.OrdinalIgnoreCase) == true ||
                    type.FullName?.Contains("AutoSell", StringComparison.OrdinalIgnoreCase) == true ||
                    type.FullName?.Contains("DynamicTrade", StringComparison.OrdinalIgnoreCase) == true;

                if (tradeableFields.Length == 0 && !(relevantAssembly && explicitlyRelevant))
                {
                    continue;
                }

                windowCandidateCount++;
                report.AppendLine($"Window: {type.FullName}");
                report.AppendLine($"  Assembly: {type.Assembly.GetName().Name}");
                if (tradeableFields.Length == 0)
                {
                    report.AppendLine("  Tradeable list fields: none");
                }
                else
                {
                    foreach (FieldInfo field in tradeableFields)
                    {
                        report.AppendLine(
                            $"  Tradeable field: {field.FieldType.FullName} {field.Name} " +
                            $"(public={field.IsPublic}, static={field.IsStatic})");
                    }
                }
            }
        }

        report.AppendLine($"Relevant assemblies listed: {assemblyCount}");
        report.AppendLine($"Window candidates listed: {windowCandidateCount}");
        report.AppendLine($"Reflection type-loader errors: {typeLoadErrorCount}");
        report.AppendLine($"Total loaded assemblies: {assemblies.Length}");
    }

    private static bool IsTradeableList(Type fieldType)
    {
        if (fieldType == typeof(List<Tradeable>))
        {
            return true;
        }

        return fieldType.IsGenericType &&
               fieldType.GetGenericTypeDefinition() == typeof(List<>) &&
               fieldType.GetGenericArguments()[0].Name.Contains(
                   "Tradeable",
                   StringComparison.OrdinalIgnoreCase);
    }

    private static Type[] GetLoadableTypes(Assembly assembly, List<string> loaderErrors)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            foreach (Exception? loaderException in exception.LoaderExceptions)
            {
                if (loaderException != null)
                {
                    loaderErrors.Add(loaderException.ToString());
                }
            }

            return exception.Types.OfType<Type>().ToArray();
        }
        catch (Exception exception)
        {
            loaderErrors.Add($"{exception.GetType().FullName}: {exception.Message}");
            return Type.EmptyTypes;
        }
    }

    private static Type? FindType(string fullName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type? type = assembly.GetType(fullName, false);
                if (type != null)
                {
                    return type;
                }
            }
            catch
            {
                // Continue searching other loaded assemblies.
            }
        }

        return null;
    }

    private static object? ReadStaticField(Type type, string name)
    {
        try
        {
            FieldInfo? field = AccessTools.Field(type, name);
            return field?.GetValue(null);
        }
        catch
        {
            return null;
        }
    }

    private static object? ReadStaticProperty(Type type, string name)
    {
        try
        {
            PropertyInfo? property = AccessTools.Property(type, name);
            return property?.GetValue(null);
        }
        catch
        {
            return null;
        }
    }

    private static object? ReadMemberObject(object? instance, string name)
    {
        if (instance == null)
        {
            return null;
        }

        try
        {
            Type type = instance.GetType();
            FieldInfo? field = AccessTools.Field(type, name);
            if (field != null)
            {
                return field.GetValue(instance);
            }

            PropertyInfo? property = AccessTools.Property(type, name);
            return property?.GetValue(instance);
        }
        catch
        {
            return null;
        }
    }

    private static string? ReadMember(object? instance, string name)
    {
        object? value = ReadMemberObject(instance, name);
        return value?.ToString() ?? (value == null ? null : "null");
    }
}
