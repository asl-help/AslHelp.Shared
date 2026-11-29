using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Writes type names the way C# spells them, for the messages of contract errors.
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

        // A type nested in a generic type is generic without a tick of its own, and its arguments are the outer
        // type's, which the name leaves out.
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
    ///     Returns the name of a type without its generic arguments, for its entry in the <c>$defs</c> of a schema.
    /// </summary>
    public static string DefinitionName(Type type)
    {
        string name = WithoutFilePrefix(type.Name);
        int tick = name.IndexOf('`', StringComparison.Ordinal);

        return tick < 0 ? name : name[..tick];
    }

    // A file-local type has a metadata name such as <Widget>F1A2B__Section, of which a person wrote only Section.
    private static string WithoutFilePrefix(string name)
    {
        int separator = name.IndexOf("__", StringComparison.Ordinal);
        return name.StartsWith('<', StringComparison.Ordinal) && separator > 0 ? name[(separator + 2)..] : name;
    }
}
