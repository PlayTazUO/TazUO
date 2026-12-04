#nullable enable
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ClassicUO.LegionScripting.Analysis.CSharp;

/// <summary>
///     A C# constant declaration as the Roslyn syntax tree describes it, before reduction. Holds the
///     initializer node itself, so a consumer that needs more than the reduced symbol can keep working
///     against the tree.
/// </summary>
internal sealed class CSharpConstantMeta : ScriptSymbolMeta, IReducible<ScriptConstantSymbol>
{
    /// <summary>The initializer expression - the part a user edits.</summary>
    public required ExpressionSyntax Initializer { get; init; }

    /// <summary>Region the identifier occupies.</summary>
    public required ScriptRange NameRange { get; init; }

    /// <summary>Declared type as written. <c>var</c> stays <c>var</c>; nothing is inferred.</summary>
    public required string DeclaredType { get; init; }

    /// <summary>Whether the <c>const</c> keyword is present, which is the language declaring it immutable.</summary>
    public required bool IsConst { get; init; }

    /// <summary>Whether the declaration is <c>static</c>.</summary>
    public required bool IsStatic { get; init; }

    /// <summary>Whether the declaration is <c>readonly</c>.</summary>
    public required bool IsReadOnly { get; init; }

    /// <summary>The <c>///</c> documentation comment, XML flattened, or null.</summary>
    public string? DocComment { get; init; }

    /// <summary>The contiguous comment block directly above the declaration, in reading order.</summary>
    public string[] LeadingComments { get; init; } = [];

    /// <summary>The comment on the same line after the declaration, or null.</summary>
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

        return new ScriptConstantSymbol
        {
            Name = Name,
            Scope = Scope,
            NameRange = NameRange,
            DeclarationRange = Range,
            Value = value,
            Kind = kind,
            Elements = kind == ScriptValueKind.Collection ? ReduceElements(context) : [],
            ElementsRange = kind == ScriptValueKind.Collection ? ElementsRangeOf(Initializer) : null,
            DeclaredType = DeclaredType,
            ValidationKind = ResolveValidationKind(kind, DeclaredType),
            Comments = BuildComments()
        };
    }

    /// <summary>The shape of an initializer, as far as the syntax alone settles it.</summary>
    /// <remarks>
    ///     Anything that is not a literal reduces to <see cref="ScriptValueKind.Unknown" />, even when the
    ///     declared type says otherwise: <c>const bool B = flagA &amp;&amp; flagB;</c> must not be offered
    ///     as a two-state toggle that would destroy the expression.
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

            // A negated literal is still a literal; without this every negative number reads as an
            // expression and loses its validation.
            case PrefixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.UnaryMinusExpression)
                                                        || unary.IsKind(SyntaxKind.UnaryPlusExpression):
                ScriptValueKind operand = KindOf(unary.Operand);

                return operand is ScriptValueKind.Integer or ScriptValueKind.Float ? operand : ScriptValueKind.Unknown;

            default:
                return ScriptValueKind.Unknown;
        }
    }

    /// <summary>
    ///     The primitive an edited value must parse as. The declared type wins when it names one, because
    ///     <c>const double RATE = 10;</c> has an integer literal but has to keep accepting <c>1.5</c>.
    /// </summary>
    private static ScriptValueKind? ResolveValidationKind(ScriptValueKind kind, string declaredType)
    {
        if (kind is ScriptValueKind.Unknown or ScriptValueKind.Collection)
            return null;

        return PrimitiveOf(declaredType) ?? kind;
    }

    /// <summary>
    ///     Maps a C# type name onto a primitive. Enumerated rather than derived because the set is closed
    ///     by the language; resolving anything beyond it would need a semantic model.
    /// </summary>
    private static ScriptValueKind? PrimitiveOf(string declaredType) => declaredType switch
    {
        "int" or "Int32" or "long" or "Int64" or "short" or "Int16" or "byte" or "Byte" or "sbyte" or "SByte"
            or "uint" or "UInt32" or "ulong" or "UInt64" or "ushort" or "UInt16" => ScriptValueKind.Integer,
        "double" or "Double" or "float" or "Single" or "decimal" or "Decimal" => ScriptValueKind.Float,
        "bool" or "Boolean" => ScriptValueKind.Boolean,
        "string" or "String" or "char" or "Char" => ScriptValueKind.String,
        _ => null
    };

    /// <summary>Element spans of a collection initializer, dropping any the line array rejects.</summary>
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

    /// <summary>
    ///     The region between a collection's brackets or braces. Null for a form that has no initializer
    ///     to write into - <c>new int[3]</c> declares a length and nothing else.
    /// </summary>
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

    /// <summary>The element expressions of any collection form C# offers.</summary>
    private static IEnumerable<ExpressionSyntax> ElementExpressions(ExpressionSyntax collection) => collection switch
    {
        CollectionExpressionSyntax collectionExpression => collectionExpression.Elements
            .OfType<ExpressionElementSyntax>()
            .Select(element => element.Expression),
        ImplicitArrayCreationExpressionSyntax implicitArray => implicitArray.Initializer.Expressions,
        ArrayCreationExpressionSyntax array => array.Initializer?.Expressions ?? Enumerable.Empty<ExpressionSyntax>(),
        _ => []
    };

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
