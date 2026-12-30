namespace AslHelp.Options.Tests;

// A reason why a document that fails to read can still pass the schema.
public enum SchemaGap
{
    None,
    Depth,            // A value that nests deeper than `MaxDepth`.
    ExponentRange,
    HexRange,
    IntegerKeyRange,
    KeyForm,          // A dictionary key of a type without a pattern, such as `double`.
    KeyLineFeed,      // A key that ends in a line feed, when keys match in any letter case.
    PatternMatch,     // A pattern that the validator matches differently.
    RepeatedKey,      // A repeated key when the settings don't allow it.
    RepeatedKeyValue, // A repeated key, because the validator only checks its first value.
    TinyFraction,     // A fraction such as `1e-400`, which the validator rounds to a whole number.
    UnknownChoice,    // A string for an enum that the schema doesn't list, such as a name in another letter case.
    ValueForm,        // A value in the right form that isn't valid, such as `25:00:00`, or that fails in a converter or custom validation attribute.
}
