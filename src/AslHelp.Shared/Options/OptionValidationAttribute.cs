using AslHelp.Options.Binding;
using System;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AslHelp.Options;

/// <summary>
///     Represents the base class of a rule an option value must follow beyond what its type binds.
/// </summary>
/// <remarks>
///     <see cref="OptionsValidator.ValidateValues(object, string)"/> calls <see cref="Validate(object, string, string)"/>
///     for every value of a marked option, and the exported schema states the rule through
///     <see cref="WriteSchema(JsonObject)"/>, so a rule is checked and described in one place. On an option that holds
///     a list or a dictionary, the rule applies to each item.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = true, Inherited = false)]
public abstract class OptionValidationAttribute : Attribute
{
    /// <summary>
    ///     Validates a value an options source set.
    /// </summary>
    /// <param name="value">The value to validate, never <see langword="null"/>.</param>
    /// <param name="origin">Where the value came from, written into the error.</param>
    /// <param name="path">The full path of the value, written into the error.</param>
    /// <exception cref="JsonException">
    ///     <paramref name="value"/> doesn't follow the rule.
    /// </exception>
    public abstract void Validate(object value, string origin, string path);

    /// <summary>
    ///     Writes the keywords that state the rule into the schema of a value.
    /// </summary>
    /// <param name="schema">The schema of a value the option takes.</param>
    /// <remarks>
    ///     The default writes nothing, for a rule a schema can't state.
    /// </remarks>
    public virtual void WriteSchema(JsonObject schema)
    {
    }
}
