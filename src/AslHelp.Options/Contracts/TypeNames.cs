using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Formats type names as C# writes them.
/// </summary>
internal static class TypeNames
{
    private static readonly Dictionary<Type, string> _keywords = new()
    {
        [typeof(bool)] = "bool",
        [typeof(byte)] = "byte",
        [typeof(char)] = "char",
        [typeof(decimal)] = "decimal",
        [typeof(double)] = "double",
        [typeof(float)] = "float",
        [typeof(int)] = "int",
        [typeof(long)] = "long",
        [typeof(nint)] = "nint",
        [typeof(nuint)] = "nuint",
        [typeof(object)] = "object",
        [typeof(sbyte)] = "sbyte",
        [typeof(short)] = "short",
        [typeof(string)] = "string",
        [typeof(uint)] = "uint",
        [typeof(ulong)] = "ulong",
        [typeof(ushort)] = "ushort",
    };

    public static string Display(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return Display(underlying) + "?";
        }

        if (type.IsArray)
        {
            return $"{Display(type.GetElementType()!)}[{new string(',', type.GetArrayRank() - 1)}]";
        }

        if (_keywords.TryGetValue(type, out string? keyword))
        {
            return keyword;
        }

        string name = WithoutFilePrefix(type.Name);
        int tick = name.IndexOf('`', StringComparison.Ordinal);

        // Leaves out the arguments of a type nested in a generic type, because they belong to the outer type.
        if (!type.IsGenericType || tick < 0)
        {
            return name;
        }

        var arguments = type.GetGenericArguments();
        int count = int.Parse(name[(tick + 1)..], NumberStyles.None, CultureInfo.InvariantCulture);

        return $"{name[..tick]}<{string.Join(", ", arguments.Skip(arguments.Length - count).Select(Display))}>";
    }

    public static string Display(
        Type type,
        string member)
    {
        return $"{Display(type)}.{member}";
    }

    /// <summary>
    ///     Returns the name without generic arguments, for the <c>$defs</c> of a schema.
    /// </summary>
    public static string DefinitionName(Type type)
    {
        string name = WithoutFilePrefix(type.Name);
        int tick = name.IndexOf('`', StringComparison.Ordinal);

        return tick < 0 ? name : name[..tick];
    }

    // Removes the prefix of a file-local type, such as `<Widget>F1A2B__` in `<Widget>F1A2B__Section`.
    private static string WithoutFilePrefix(string name)
    {
        int separator = name.IndexOf("__", StringComparison.Ordinal);
        return name.StartsWith('<', StringComparison.Ordinal) && separator > 0 ? name[(separator + 2)..] : name;
    }
}
