#nullable enable

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>What kind of construct a scope segment names.</summary>
public enum ScriptScopeKind
{
    /// <summary>A namespace. One segment per dotted part, so <c>A.B</c> is two segments.</summary>
    Namespace,

    /// <summary>A class, struct, record or interface.</summary>
    Type,

    /// <summary>A method on a type.</summary>
    Method,

    /// <summary>A free function, not attached to a type.</summary>
    Function,
}

/// <summary>One link in the chain of constructs enclosing a declaration.</summary>
/// <param name="Name">The construct's own identifier.</param>
/// <param name="Kind">What the construct is.</param>
public readonly record struct ScriptScope(string Name, ScriptScopeKind Kind);
