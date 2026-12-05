using System.Text.Json;

namespace AslHelp.Options.Json;

/// <summary>
///     Provides the words for JSON kinds in messages, such as <c>an array</c>.
/// </summary>
internal static class JsonKinds
{
    public static string Name(JsonValueKind kind)
    {
        return kind switch
        {
            JsonValueKind.Object => SR.KindObject,
            JsonValueKind.Array => SR.KindArray,
            JsonValueKind.String => SR.KindString,
            JsonValueKind.Number => SR.KindNumber,
            JsonValueKind.True or JsonValueKind.False => SR.KindBoolean,
            _ => SR.KindNull,
        };
    }
}
