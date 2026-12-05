using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using AslHelp.Options.Json;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Checks the values that System.Text.Json reads itself: untyped members, JSON nodes and values of a converter.
/// </summary>
internal static class SerializerValueChecker
{
    // Only the depth of an untyped value is checked, because it takes anything. Its keys are checked too when the
    // settings don't allow repeated keys. It keeps a repeated key as written, as System.Text.Json keeps it. Returns
    // whether the value stays within the depth limit, since only then can it be written again.
    public static bool CheckAny(
        CheckContext context,
        JsonElement value,
        OptionsPath path,
        SourcePlace place,
        int depth,
        bool reportsDuplicateKeys)
    {
        if (value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            return true;
        }

        if (context.IsTooDeep(depth, path, place, PlaceToken.Value))
        {
            return false;
        }

        bool fits = true;
        int ordinal = 0;

        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                fits &= CheckAny(context, item, path.Append(ordinal), place.Child(ordinal++), depth + 1, reportsDuplicateKeys);
            }

            return fits;
        }

        HashSet<string>? seen = reportsDuplicateKeys ? new(StringComparer.Ordinal) : null;

        foreach (var property in value.EnumerateObject())
        {
            var childPath = path.Append(property.Name);
            var childPlace = place.Child(ordinal++);

            if (seen?.Add(property.Name) == false)
            {
                context.Report(OptionsError.DuplicateKey(childPath.ToString()), childPlace, PlaceToken.Key);
            }

            fits &= CheckAny(context, property.Value, childPath, childPlace, depth + 1, reportsDuplicateKeys);
        }

        return fits;
    }

    public static void CheckLeaf(
        CheckContext context,
        JsonElement value,
        LeafContract leaf,
        OptionsPath path,
        SourcePlace place)
    {
        // The pattern of the form comes first, so the reader takes the strings the schema takes on every framework.
        if (leaf.Form is { Regex: { } regex } && value.ValueKind == JsonValueKind.String && !regex.IsMatch(value.GetString()!))
        {
            context.Report(OptionsError.InvalidLeaf(path.ToString(), leaf.Form.Expected), place, PlaceToken.Value);
            return;
        }

        try
        {
            _ = JsonSerializer.Deserialize(value, leaf.ValueTypeInfo);
        }
        catch (JsonException exception)
        {
            var error = leaf.Form is { } form
                ? OptionsError.InvalidLeaf(path.ToString(), form.Expected)
                : OptionsError.InvalidValue(path.ToString(), StjErrors.IsFromSerializer(exception.Message) ? null : exception.Message);

            context.Report(error, place, PlaceToken.Value);
        }
    }

    // A JsonObject, JsonArray or JsonValue member takes only its own kinds of value.
    public static bool ExpectAnyKind(
        CheckContext context,
        JsonElement value,
        AnyKind kind,
        OptionsPath path,
        SourcePlace place)
    {
        string? expected = (kind, value.ValueKind) switch
        {
            (AnyKind.Object, not JsonValueKind.Object) => SR.KindObject,
            (AnyKind.Array, not JsonValueKind.Array) => SR.KindArray,
            (AnyKind.Value, JsonValueKind.Object or JsonValueKind.Array) => SR.ExpectScalar,
            _ => null,
        };

        if (expected is null)
        {
            return true;
        }

        context.Report(OptionsError.TypeMismatch(path.ToString(), expected, JsonKinds.Name(value.ValueKind)), place, PlaceToken.Value);
        return false;
    }
}
