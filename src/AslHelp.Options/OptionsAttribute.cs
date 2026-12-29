using System;

namespace AslHelp.Options;

/// <summary>
///     Marks an options type for the analyzer of the AslHelp.Options package.
/// </summary>
/// <remarks>
///     The analyzer only checks marked types, so mark the type of each section too.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class OptionsAttribute : Attribute;
