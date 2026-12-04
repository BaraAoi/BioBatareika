using System;
using System.Linq;
using System.Reflection;

namespace BioBatareika;

/// <summary>
/// Reflection helpers compatible with both Harmony 2.x (Patch with 6 arguments incl.
/// the ilmanipulator) and Harmony 3.x (ilmanipulator argument removed, HarmonyMod 3.0).
/// No HarmonyLib types are referenced at compile time — that keeps the mod loadable
/// (and crash-free) for players without the Harmony mod.
/// </summary>
internal static class HarmonyCompat
{
    /// <summary>
    /// Applies original += postfix via Harmony.Patch, whatever the library version.
    /// Returns true when the patch was applied.
    /// </summary>
    public static bool Patch(object harmonyInstance, MethodInfo original, MethodInfo postfix)
    {
        if (harmonyInstance == null || original == null || postfix == null)
        {
            return false;
        }
        Type harmonyType = harmonyInstance.GetType();
        MethodInfo patchMethod = harmonyType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name == "Patch" && m.GetParameters().Length >= 2
                        && m.GetParameters()[0].ParameterType == typeof(MethodBase))
            .OrderByDescending(m => m.GetParameters().Length)
            .FirstOrDefault();
        if (patchMethod == null)
        {
            return false;
        }
        ParameterInfo[] parameters = patchMethod.GetParameters();
        object[] args = new object[parameters.Length];
        args[0] = original;
        for (int i = 1; i < parameters.Length; i++)
        {
            string name = (parameters[i].Name ?? string.Empty).ToLowerInvariant();
            if (name.Contains("postfix"))
            {
                args[i] = MakeHarmonyMethod(harmonyType, postfix);
                break;
            }
        }
        patchMethod.Invoke(harmonyInstance, args);
        return true;
    }

    private static object MakeHarmonyMethod(Type harmonyType, MethodInfo method)
    {
        Type harmonyMethodType = harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod")
            ?? harmonyType.GetNestedType("HarmonyMethod", BindingFlags.Public);
        if (harmonyMethodType == null)
        {
            throw new InvalidOperationException("HarmonyMethod type not found in the Harmony assembly");
        }
        try
        {
            return Activator.CreateInstance(harmonyMethodType, method);
        }
        catch
        {
            // Harmony 3 may have changed constructors — fall back to setting the member
            object harmonyMethod = Activator.CreateInstance(harmonyMethodType);
            MemberInfo member = harmonyMethodType
                .GetMember("method", BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
                .FirstOrDefault();
            switch (member)
            {
                case FieldInfo field:
                    field.SetValue(harmonyMethod, method);
                    return harmonyMethod;
                case PropertyInfo property when property.CanWrite:
                    property.SetValue(harmonyMethod, method);
                    return harmonyMethod;
                default:
                    throw new InvalidOperationException("HarmonyMethod.method member not found");
            }
        }
    }
}
