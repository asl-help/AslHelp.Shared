using AslHelp.Options;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Binding;

/// <summary>
///     Provides methods that validate bound options against the rules their types declare.
/// </summary>
/// <remarks>
///     Both methods enumerate the sections of an options object and the items of every list or dictionary of an options
///     type, through any nested lists and dictionaries, so a rule declared on an item type holds for every item. An
///     error gives the origin and the full path of the value, such as <c>versions[0].hash</c>.
/// </remarks>
public static class OptionsValidator
{
    /// <summary>
    ///     Validates that every required option has a value.
    /// </summary>
    /// <param name="options">The options to validate.</param>
    /// <param name="origin">Where the options came from, written into the error, such as <c>"The options file"</c>.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="options"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A <see cref="RequiredWhenAttribute"/> or a <see cref="RequiredAnyOfAttribute"/> names a key no member
    ///     binds.
    /// </exception>
    /// <exception cref="JsonException">
    ///     A required option has no value.
    /// </exception>
    /// <remarks>
    ///     An option is required when it's declared <see langword="required"/> or marked with a
    ///     <see cref="RequiredWhenAttribute"/> whose deciding option has one of its values. An object of a type marked
    ///     with a <see cref="RequiredAnyOfAttribute"/> must set at least one of its options. A <c>null</c> item of a list
    ///     or a dictionary counts as an object that sets nothing.
    /// </remarks>
    public static void ThrowIfMissingRequired(object options, string origin)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(origin);

        ThrowIfMissingRequired(options, options.GetType(), origin, "", options);
    }

    /// <summary>
    ///     Validates every option value against the <see cref="OptionValidationAttribute"/> marks of its member.
    /// </summary>
    /// <param name="options">The options to validate.</param>
    /// <param name="origin">Where the options came from, written into the error, such as <c>"The options file"</c>.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="options"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="JsonException">
    ///     A value doesn't follow a rule of its member.
    /// </exception>
    /// <remarks>
    ///     An option without a value passes, because the reader decides what an unset option means, so a sparse
    ///     document is validated as readily as a whole one. A mark on a list or a dictionary applies to each item, and
    ///     on nested lists and dictionaries to each innermost item.
    /// </remarks>
    public static void ValidateValues(object options, string origin)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(origin);

        ValidateValues(options, origin, "");
    }

    // Checks that every key in `element` is one the serializer binds into `type`, down through the items of lists and
    // dictionaries, and that every choice and every whole number reads. A value a converter of its own binds is left
    // to the converter. An object with an extension data member takes any key, as the serializer does.
    internal static void ValidateKeys(JsonElement element, Type type, params string[] envelope)
    {
        ValidateElement(element, OptionsContract.GetContract(type), "", envelope);
    }

    private static void ThrowIfMissingRequired(object? options, Type type, string origin, string path, object root)
    {
        var contract = OptionsContract.GetContract(type);

        foreach (var member in contract.Members)
        {
            if (!member.CanGet)
            {
                continue;
            }

            string memberPath = Join(path, member.Key);

            if ((options is null ? null : member.Get(options)) is not { } value)
            {
                if (member.IsRequired || IsRequiredBy(root, member.RequiredWhen))
                {
                    throw new JsonException(SR.FormatRequiredValueMissing(origin, memberPath));
                }

                continue;
            }

            ThrowIfMissingRequiredBelow(value, OptionsContract.GetContract(member.Type), origin, memberPath, root);
        }

        if (contract.AnyOf is { } anyOf && !SetsAny(options, anyOf.Keys))
        {
            string keys = string.Join(", ", anyOf.Keys.Select(key => $"'{Join(path, key)}'"));

            throw new JsonException(SR.FormatRequiredAnyOfMissing(origin, keys));
        }
    }

    // Checks a section, or each item of a list or a dictionary that holds sections, as deep as the lists nest.
    private static void ThrowIfMissingRequiredBelow(object? value, TypeContract contract, string origin, string path, object root)
    {
        if (contract.IsOptions)
        {
            ThrowIfMissingRequired(value, value?.GetType() ?? contract.Type, origin, path, root);
            return;
        }

        if (value is null || !contract.HoldsOptions)
        {
            return;
        }

        var itemContract = OptionsContract.GetContract(contract.ItemType!);

        foreach (var (itemPath, item) in EnumerateItems(value, path))
        {
            ThrowIfMissingRequiredBelow(item, itemContract, origin, itemPath, root);
        }
    }

    private static string Join(string path, string key)
    {
        return path.Length == 0 ? key : $"{path}.{key}";
    }

    // Checks whether the deciding option of a `[RequiredWhen]` has one of the values that make the member required.
    // A choice compares by member, so an alias reads the same as the name of the member.
    private static bool IsRequiredBy(object root, RequiredWhenAttribute? requiredWhen)
    {
        if (requiredWhen is null)
        {
            return false;
        }

        object? value = root;

        foreach (string key in requiredWhen.Option.Split('.'))
        {
            if (value is null)
            {
                return false;
            }

            value = GetValue(value, key);
        }

        return value switch
        {
            string text => requiredWhen.Values.Any(required => string.Equals(required, text, StringComparison.OrdinalIgnoreCase)),
            Enum choice => requiredWhen.Values.Any(required => Choice.TryParse(choice.GetType(), required, out object? member) && member.Equals(choice)),
            _ => false,
        };
    }

    private static object? GetValue(object options, string key)
    {
        var type = options.GetType();

        if (!OptionsContract.TryGetMember(type, key, out var member))
        {
            throw new InvalidOperationException(SR.FormatMemberNotFound(type.Name, key));
        }

        return member.CanGet ? member.Get(options) : null;
    }

    private static IEnumerable<(string Path, object? Item)> EnumerateItems(object collection, string path)
    {
        if (collection is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                yield return (Join(path, Convert.ToString(entry.Key, CultureInfo.InvariantCulture)!), entry.Value);
            }

            yield break;
        }

        int index = 0;

        foreach (object? item in (IEnumerable)collection)
        {
            yield return ($"{path}[{index++}]", item);
        }
    }

    private static bool SetsAny(object? options, IReadOnlyList<string> keys)
    {
        return options is not null && keys.Any(key => GetValue(options, key) is not null);
    }

    private static void ValidateValues(object options, string origin, string path)
    {
        foreach (var member in OptionsContract.GetMembers(options.GetType()))
        {
            if (!member.CanGet || member.Get(options) is not { } value)
            {
                continue;
            }

            ValidateValue(member, value, OptionsContract.GetContract(member.Type), origin, Join(path, member.Key));
        }
    }

    // Validates a section, a single value or each item of a list or a dictionary, as deep as the lists nest.
    private static void ValidateValue(OptionMember member, object value, TypeContract contract, string origin, string path)
    {
        if (contract.IsOptions)
        {
            ValidateValues(value, origin, path);
            return;
        }

        if (contract.ItemType is null)
        {
            foreach (var validator in member.Validators)
            {
                validator.Validate(value, origin, path);
            }

            return;
        }

        if (member.Validators.Count == 0 && !contract.HoldsOptions)
        {
            return;
        }

        var itemContract = OptionsContract.GetContract(contract.ItemType);

        foreach (var (itemPath, item) in EnumerateItems(value, path))
        {
            if (item is not null)
            {
                ValidateValue(member, item, itemContract, origin, itemPath);
            }
        }
    }

    private static void ValidateElement(JsonElement element, TypeContract contract, string path, string[] envelope)
    {
        // Leaves a value of another shape for the serializer to refuse. A value the serializer reads whole or through a
        // converter has no keys to check.
        switch (contract.Kind, element.ValueKind)
        {
            case (JsonTypeInfoKind.Object, JsonValueKind.Object):
            {
                ValidateObject(element, contract, path, envelope);
                break;
            }
            case (JsonTypeInfoKind.Enumerable, JsonValueKind.Array):
            {
                var itemContract = OptionsContract.GetContract(contract.ItemType!);

                if (IsChecked(itemContract))
                {
                    int index = 0;

                    foreach (var item in element.EnumerateArray())
                    {
                        ValidateElement(item, itemContract, $"{path}[{index++}]", []);
                    }
                }

                break;
            }
            case (JsonTypeInfoKind.Dictionary, JsonValueKind.Object):
            {
                var itemContract = OptionsContract.GetContract(contract.ItemType!);

                if (IsChecked(itemContract))
                {
                    foreach (var entry in element.EnumerateObject())
                    {
                        ValidateElement(entry.Value, itemContract, Join(path, entry.Name), []);
                    }
                }

                break;
            }
            case (_, JsonValueKind.String) when contract.IsChoice:
            {
                ValidateChoice(element.GetString()!, contract, path);
                break;
            }
            case (_, not JsonValueKind.Null) when contract.IsWholeNumber:
            {
                ValidateWholeNumber(element, path);
                break;
            }
        }
    }

    // Checks whether a value of the type has anything to check, so the items of a list of plain values are skipped.
    private static bool IsChecked(TypeContract contract)
    {
        return contract.Kind is not JsonTypeInfoKind.None || contract.IsChoice || contract.IsWholeNumber;
    }

    private static void ValidateObject(JsonElement element, TypeContract contract, string path, string[] envelope)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (contract.MembersByKey.TryGetValue(property.Name, out var member))
            {
                // A member with a converter of its own binds whatever the converter takes.
                if (!member.HasCustomConverter)
                {
                    ValidateElement(property.Value, OptionsContract.GetContract(member.Type), Join(path, property.Name), []);
                }

                continue;
            }

            if (!contract.IsOpen && Array.IndexOf(envelope, property.Name) < 0)
            {
                throw new JsonException(path.Length == 0
                    ? SR.FormatUnknownRootOption(property.Name, contract.KeyList)
                    : SR.FormatUnknownOption(path, property.Name, contract.KeyList));
            }
        }
    }

    private static void ValidateChoice(string text, TypeContract contract, string path)
    {
        var enumType = contract.Type;

        if (!Choice.TryParse(enumType, text, out _))
        {
            throw new JsonException(SR.FormatUnknownChoiceValue(path, text, Choice.GetDisplayList(enumType)));
        }
    }

    // Reads the value the way the converter does, so the error names the option the converter can't name.
    private static void ValidateWholeNumber(JsonElement element, string path)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
            {
                if (!element.TryGetInt32(out _))
                {
                    string text = element.GetRawText();

                    throw new JsonException(HexNumber.IsFraction(element)
                        ? SR.FormatWholeNumberOptionInvalid(path, text)
                        : SR.FormatWholeNumberOptionOutOfRange(path, text));
                }

                break;
            }
            case JsonValueKind.String:
            {
                string text = element.GetString()!;

                if (!HexNumber.TryParse(text, out _, out bool isOutOfRange))
                {
                    throw new JsonException(isOutOfRange
                        ? SR.FormatWholeNumberOptionOutOfRange(path, text)
                        : SR.FormatWholeNumberOptionInvalid(path, text));
                }

                break;
            }
            default:
            {
                throw new JsonException(SR.FormatWholeNumberOptionNotANumberOrString(path));
            }
        }
    }
}
