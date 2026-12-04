#nullable enable
using System;

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     Which declaration scopes an analysis request should descend into. Honoured by pruning the walk,
///     not by filtering its results, so excluding a scope also saves the cost of walking it.
/// </summary>
[Flags]
public enum ScriptConstantScopes
{
    /// <summary>Module or script top level.</summary>
    TopLevel = 1 << 0,

    /// <summary>Members of a class, struct, record or interface.</summary>
    Type = 1 << 1,

    /// <summary>Method and function bodies. Those declarations are locals, so this is opt-in.</summary>
    Callable = 1 << 2,

    /// <summary>
    ///     Everything that reads as configuration. Excludes <see cref="Callable" />, which on a large
    ///     script yields thousands of locals nobody is looking for.
    /// </summary>
    Default = TopLevel | Type,

    /// <summary>Every scope, locals included.</summary>
    All = TopLevel | Type | Callable
}
