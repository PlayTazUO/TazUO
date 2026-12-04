#nullable enable
using System.Linq;

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     A constant declaration, reduced to what a consumer needs and nothing that ties it to a syntax
///     tree. Located precisely enough to be rewritten in place: <see cref="Value" /> bounds the
///     initializer and nothing else, so writing over that span leaves the declaration's type, modifiers
///     and trailing comment untouched.
/// </summary>
/// <remarks>
///     Positions index the script's raw line array, which is also what gets written back. They do not
///     index the source handed to a compiler - the C# path relocates using directives and prepends a
///     proxy prelude, and the Python path blanks its <c>API</c> imports.
/// </remarks>
public sealed class ScriptConstantSymbol
{
    /// <summary>Declared identifier, without any enclosing scope.</summary>
    public required string Name { get; init; }

    /// <summary>Enclosing construct chain, outermost first. Empty for a top-level declaration.</summary>
    public required ScriptScope[] Scope { get; init; }

    /// <summary>Region the identifier itself occupies.</summary>
    public required ScriptRange NameRange { get; init; }

    /// <summary>Region the whole declaration occupies, initializer and trailing punctuation included.</summary>
    public required ScriptRange DeclarationRange { get; init; }

    /// <summary>The editable initializer span.</summary>
    public required ScriptValue Value { get; init; }

    /// <summary>
    ///     Shape of the initializer as written. <see cref="ScriptValueKind.Unknown" /> whenever it is not
    ///     a literal, which is what keeps an expression out of a boolean combo box or an array editor.
    /// </summary>
    public required ScriptValueKind Kind { get; init; }

    /// <summary>
    ///     The individually addressable element spans of a <see cref="ScriptValueKind.Collection" />,
    ///     in source order. Empty for every other kind.
    /// </summary>
    public ScriptValue[] Elements { get; init; } = [];

    /// <summary>
    ///     The region between a collection's brackets - where an edited element list gets written.
    ///     Null when there is nothing to write into: a non-collection, a bare Python tuple with no
    ///     parentheses, or a C# array sized but never initialised (<c>new int[3]</c>).
    /// </summary>
    /// <remarks>
    ///     Independent of <see cref="IsEditableInPlace" />. A multi-line collection may still have a
    ///     range; it just cannot be written through, and callers must check both.
    /// </remarks>
    public ScriptRange? ElementsRange { get; init; }

    /// <summary>
    ///     Declared type as written - a C# type name, a Python annotation. Null when the language did not
    ///     state one. Syntactic, so C# <c>var</c> stays <c>"var"</c>.
    /// </summary>
    public string? DeclaredType { get; init; }

    /// <summary>
    ///     The primitive an edited value has to parse as, or null when nothing can be enforced.
    /// </summary>
    /// <remarks>
    ///     Deliberately separate from <see cref="Kind" />, because the two disagree in both directions:
    ///     <c>const double RATE = 10;</c> has an integer literal but must accept <c>1.5</c>, while
    ///     <c>const int MAX = OTHER * 2;</c> has a known type but an expression a user may legitimately
    ///     replace with another expression. Set by the analyzer, which is the only thing that knows its
    ///     language's type names.
    /// </remarks>
    public ScriptValueKind? ValidationKind { get; init; }

    /// <summary>
    ///     Comments attached to the declaration, in reading order: documentation first, then any comment
    ///     block above it, then its trailing comment. Markers stripped, each entry trimmed.
    /// </summary>
    public string[] Comments { get; init; } = [];

    /// <summary>Dotted, programmatically reachable name - <c>A.B.MY_CONST</c>.</summary>
    public string FullName => field ??= Scope.Length == 0
        ? Name
        : string.Join('.', Scope.Select(scope => scope.Name)) + "." + Name;

    /// <summary>
    ///     Whether the initializer can be rewritten by line and column. False for a value spread over
    ///     several lines, which is offered read-only rather than dropped.
    /// </summary>
    public bool IsEditableInPlace => Value.Range.IsSingleLine;

    /// <summary>Whether an edited value can be checked against a type, as opposed to syntax alone.</summary>
    public bool IsTypeCheckable => ValidationKind is not null;

    /// <summary>Breadcrumb form of <see cref="Scope" /> for display, e.g. <c>A › B</c>.</summary>
    /// <returns>Empty string for a top-level constant.</returns>
    public string ScopeDisplay() => Scope.Length == 0
        ? string.Empty
        : string.Join(" › ", Scope.Select(scope => scope.Name));
}
