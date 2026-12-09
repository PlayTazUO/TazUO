#nullable enable
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ClassicUO.LegionScripting.Analysis.CSharp;

/// <summary>
///     A C# constant declaration as Roslyn describes it, before reduction. Holds the initializer node
///     itself, so a consumer needing more than the reduced symbol can keep working against the tree.
/// </summary>
internal sealed class CSharpConstantMeta : ScriptSymbolMeta, IReducible<ScriptConstantSymbol>
{
    /// <summary>The initializer expression - the part a user edits</summary>
    public required ExpressionSyntax Initializer { get; init; }

    /// <summary>Region the identifier occupies</summary>
    public required ScriptRange NameRange { get; init; }

    /// <summary>Declared type as written; <c>var</c> stays <c>var</c> and nothing is inferred</summary>
    public required string DeclaredType { get; init; }

    /// <summary>The <c>///</c> documentation comment, XML flattened, or null</summary>
    public string? DocComment { get; init; }

    /// <summary>The contiguous comment block directly above the declaration, in reading order</summary>
    public string[] LeadingComments { get; init; } = [];

    /// <summary>The comment on the same line after the declaration, or null</summary>
    public string? TrailingComment { get; init; }

    /// <inheritdoc />
    public ScriptConstantSymbol? Reduce(in ScriptReductionContext context)
    {
        ScriptValueKind kind = KindOf(Initializer);

        ScriptValue? value = ScriptValueBuilder.TryCreate(
            context.Lines,
            Initializer.ToScriptRange(),
            Initializer.ToString(),
            kind == ScriptValueKind.String
        );

        if (value is null)
            return null;

        bool structured = kind == ScriptValueKind.Collection
                          && HasOnlyPlainElements(Initializer)
                          && !HasInteriorComment(Initializer);

        return new ScriptConstantSymbol
        {
            Name = Name,
            Scope = Scope,
            NameRange = NameRange,
            DeclarationRange = Range,
            Value = value,
            Kind = kind,
            Elements = structured ? ReduceElements(context) : [],
            ElementsRange = structured ? ElementsRangeOf(Initializer) : null,
            DeclaredType = DeclaredType,
            ValidationKind = ResolveValidationKind(kind, DeclaredType),
            Comments = BuildComments()
        };
    }

    /// <summary>The shape of an initializer, as far as the syntax alone settles it</summary>
    /// <param name="expression">Initializer to classify</param>
    /// <returns>The kind, or <see cref="ScriptValueKind.Unknown" /> for anything not a literal</returns>
    /// <remarks>
    ///     Non-literals stay Unknown even when the declared type says otherwise, so
    ///     <c>const bool B = flagA &amp;&amp; flagB;</c> is never offered as a toggle that would destroy it.
    /// </remarks>
    internal static ScriptValueKind KindOf(ExpressionSyntax expression)
    {
        switch (expression)
        {
            case LiteralExpressionSyntax literal:
                return literal.Token.Value switch
                {
                    int or long or short or byte or sbyte or uint or ulong or ushort => ScriptValueKind.Integer,
                    double or float or decimal => ScriptValueKind.Float,
                    bool => ScriptValueKind.Boolean,
                    string or char => ScriptValueKind.String,
                    _ => ScriptValueKind.Unknown
                };

            case InterpolatedStringExpressionSyntax:
                return ScriptValueKind.String;

            case CollectionExpressionSyntax or ArrayCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax:
                return ScriptValueKind.Collection;

            // A negated literal is still a literal; without this every negative number loses validation.
            case PrefixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.UnaryMinusExpression)
                                                        || unary.IsKind(SyntaxKind.UnaryPlusExpression):
                ScriptValueKind operand = KindOf(unary.Operand);

                return operand is ScriptValueKind.Integer or ScriptValueKind.Float ? operand : ScriptValueKind.Unknown;

            default:
                return ScriptValueKind.Unknown;
        }
    }

    /// <summary>The primitive an edited value must parse as</summary>
    /// <param name="kind">Kind the initializer was written as</param>
    /// <param name="declaredType">Declared type as written</param>
    /// <returns>The kind to enforce, or null when nothing can be</returns>
    /// <remarks>
    ///     The declared type wins when it names one, because <c>const double RATE = 10;</c> has an
    ///     integer literal but must keep accepting <c>1.5</c>.
    /// </remarks>
    private static ScriptValueKind? ResolveValidationKind(ScriptValueKind kind, string declaredType)
    {
        if (kind is ScriptValueKind.Unknown or ScriptValueKind.Collection)
            return null;

        return PrimitiveOf(declaredType) ?? kind;
    }

    /// <summary>Maps a C# type name onto a primitive</summary>
    /// <param name="declaredType">Type name as written</param>
    /// <returns>The primitive, or null when the name is not one</returns>
    /// <remarks>Enumerated because the set is closed by the language; anything else needs a semantic model</remarks>
    private static ScriptValueKind? PrimitiveOf(string declaredType) => declaredType switch
    {
        "int" or "Int32" or "long" or "Int64" or "short" or "Int16" or "byte" or "Byte" or "sbyte" or "SByte"
            or "uint" or "UInt32" or "ulong" or "UInt64" or "ushort" or "UInt16" => ScriptValueKind.Integer,
        "double" or "Double" or "float" or "Single" or "decimal" or "Decimal" => ScriptValueKind.Float,
        "bool" or "Boolean" => ScriptValueKind.Boolean,
        "string" or "String" or "char" or "Char" => ScriptValueKind.String,
        _ => null
    };

    /// <summary>Whether every element of a collection is a plain expression, and so round-trips</summary>
    /// <param name="collection">Collection initializer to inspect</param>
    /// <returns>False when it holds an element the element list cannot represent</returns>
    /// <remarks>
    ///     A collection expression admits a spread - <c>[1, ..extra]</c> - which no element list can hold,
    ///     so rebuilding the brackets from one would drop it. Such a collection is offered as source text.
    /// </remarks>
    private static bool HasOnlyPlainElements(ExpressionSyntax collection) =>
        collection is not CollectionExpressionSyntax expression
        || expression.Elements.All(element => element is ExpressionElementSyntax);

    /// <summary>Whether a collection carries a comment between its brackets</summary>
    /// <param name="collection">Collection initializer to inspect</param>
    /// <returns>True when one is present</returns>
    /// <remarks>
    ///     An element list has nowhere to keep a comment that sat between two elements, and rebuilding
    ///     from one would copy the first gap over every later one. Such a collection is offered as
    ///     source text. Only C# needs the check - a Python comment runs to end of line, so a
    ///     single-line collection cannot hold one, and a multi-line one is already read-only.
    /// </remarks>
    private static bool HasInteriorComment(ExpressionSyntax collection) =>
        collection.DescendantTrivia().Any(trivia =>
            // Leading trivia sits before the node starts. A comment ahead of the initializer is the
            // declaration's, and survives untouched - only what the brackets hold is at risk.
            trivia.SpanStart >= collection.SpanStart
            && (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
        );

    /// <summary>Element spans of a collection initializer, dropping any the line array rejects</summary>
    /// <param name="context">What the reduction validates its spans against</param>
    /// <returns>The element spans, in source order</returns>
    private ScriptValue[] ReduceElements(in ScriptReductionContext context)
    {
        var elements = new List<ScriptValue>();

        foreach (ExpressionSyntax element in ElementExpressions(Initializer))
        {
            ScriptValue? value = ScriptValueBuilder.TryCreate(
                context.Lines,
                element.ToScriptRange(),
                element.ToString(),
                KindOf(element) == ScriptValueKind.String
            );

            if (value is not null)
                elements.Add(value);
        }

        return elements.ToArray();
    }

    /// <summary>The region between a collection's brackets or braces</summary>
    /// <param name="collection">Collection initializer to measure</param>
    /// <returns>The inner region, or null for a form with no initializer - <c>new int[3]</c> declares a length only</returns>
    private static ScriptRange? ElementsRangeOf(ExpressionSyntax collection) => collection switch
    {
        CollectionExpressionSyntax expression =>
            CSharpSyntaxExtensions.RangeBetween(expression.OpenBracketToken, expression.CloseBracketToken),
        ImplicitArrayCreationExpressionSyntax implicitArray =>
            CSharpSyntaxExtensions.RangeBetween(implicitArray.Initializer.OpenBraceToken, implicitArray.Initializer.CloseBraceToken),
        ArrayCreationExpressionSyntax { Initializer: not null } array =>
            CSharpSyntaxExtensions.RangeBetween(array.Initializer.OpenBraceToken, array.Initializer.CloseBraceToken),
        _ => null
    };

    /// <summary>The element expressions of any collection form C# offers</summary>
    /// <param name="collection">Collection initializer to read</param>
    /// <returns>Its elements, or empty when it has none</returns>
    private static IEnumerable<ExpressionSyntax> ElementExpressions(ExpressionSyntax collection) => collection switch
    {
        CollectionExpressionSyntax collectionExpression => collectionExpression.Elements
            .OfType<ExpressionElementSyntax>()
            .Select(element => element.Expression),
        ImplicitArrayCreationExpressionSyntax implicitArray => implicitArray.Initializer.Expressions,
        ArrayCreationExpressionSyntax array => array.Initializer?.Expressions ?? Enumerable.Empty<ExpressionSyntax>(),
        _ => []
    };

    /// <summary>The declaration's comments in reading order: documentation, block above, then trailing</summary>
    /// <returns>The comments, or empty when there are none</returns>
    private string[] BuildComments()
    {
        var comments = new List<string>();

        if (!string.IsNullOrWhiteSpace(DocComment))
            comments.Add(DocComment);

        comments.AddRange(LeadingComments);

        if (!string.IsNullOrWhiteSpace(TrailingComment))
            comments.Add(TrailingComment);

        return comments.ToArray();
    }
}
