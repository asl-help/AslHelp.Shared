using System;

namespace AslHelp.Options;

/// <summary>
///     Marks an options type for the analyzer of the AslHelp.Options package.
/// </summary>
/// <remarks>
///     The analyzer warns about a marked type that a read throws for, such as a <c>[Range]</c> on a string. Mark a
///     section type too to have its options checked.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class OptionsAttribute : Attribute;
