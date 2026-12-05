#nullable enable
using System.Collections.Generic;
using System.Numerics;
using IronPython.Compiler;
using IronPython.Compiler.Ast;

namespace ClassicUO.LegionScripting.Analysis.Python;

/// <summary>
///     A Python constant assignment as the IronPython AST describes it, before reduction. Holds the
///     value expression itself, so a consumer needing more than the reduced symbol can use the tree.
/// </summary>
/// <remarks>
///     Carries <see cref="Source" /> because IronPython nodes report positions as indices into the
///     source string without holding a reference to it - unlike Roslyn nodes, which reach their own tree.
/// </remarks>
internal sealed class PythonConstantMeta : ScriptSymbolMeta, IReducible<ScriptConstantSymbol>
{
    /// <summary>The assigned expression - the part a user edits</summary>
    public required Expression Value { get; init; }

    /// <summary>Region the identifier occupies</summary>
    public required ScriptRange NameRange { get; init; }

    /// <summary>The module source the node's indices refer to</summary>
    public required string Source { get; init; }

    /// <summary>The type annotation as written, or null for a plain assignment</summary>
    public string? Annotation { get; init; }

    /// <summary>The unbroken comment block directly above the assignment, in reading order</summary>
    public string[] LeadingComments { get; init; } = [];

    /// <summary>The comment on the same line after the assignment, or null</summary>
    public string? TrailingComment { get; init; }

    /// <summary>The attribute docstring following the assignment, or null</summary>
    public string? Docstring { get; init; }

    /// <inheritdoc />
    public ScriptConstantSymbol? Reduce(in ScriptReductionContext context)
    {
        ScriptValueKind kind = KindOf(Value);
        ScriptValue? value = BuildValue(context.Lines, Value, kind);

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
            Elements = kind == ScriptValueKind.Collection ? ReduceElements(context.Lines) : [],
            ElementsRange = kind == ScriptValueKind.Collection ? ElementsRangeOf(Value) : null,
            DeclaredType = Annotation,
            ValidationKind = ResolveValidationKind(kind, Annotation),
            Comments = BuildComments()
        };
    }

    /// <summary>The shape of an assigned expression, as far as the syntax alone settles it</summary>
    /// <param name="expression">Expression to classify</param>
    /// <returns>The kind, or <see cref="ScriptValueKind.Unknown" /> for anything not a literal</returns>
    internal static ScriptValueKind KindOf(Expression expression)
    {
        switch (expression)
        {
            case ConstantExpression constant:
                return constant.Value switch
                {
                    bool => ScriptValueKind.Boolean,
                    int or long or BigInteger => ScriptValueKind.Integer,
                    double or float or decimal => ScriptValueKind.Float,
                    string => ScriptValueKind.String,
                    _ => ScriptValueKind.Unknown
                };

            case JoinedStringExpression:
                return ScriptValueKind.String;

            // A dictionary's entries are key-value pairs rather than single spans, so no element list.
            case ListExpression or TupleExpression or SetExpression:
                return ScriptValueKind.Collection;

            // A negated literal is still a literal; without this every negative number loses validation.
            case UnaryExpression { Operator: PythonOperator.Negate or PythonOperator.Pos } unary:
                ScriptValueKind operand = KindOf(unary.Expression);

                return operand is ScriptValueKind.Integer or ScriptValueKind.Float ? operand : ScriptValueKind.Unknown;

            default:
                return ScriptValueKind.Unknown;
        }
    }

    /// <summary>The primitive an edited value must parse as</summary>
    /// <param name="kind">Kind the value was written as</param>
    /// <param name="annotation">Annotation as written, if any</param>
    /// <returns>The kind to enforce, or null when nothing can be</returns>
    /// <remarks>
    ///     The annotation wins when it names one, because <c>RATE: float = 10</c> has an integer literal
    ///     but must keep accepting <c>1.5</c>.
    /// </remarks>
    private static ScriptValueKind? ResolveValidationKind(ScriptValueKind kind, string? annotation)
    {
        if (kind is ScriptValueKind.Unknown or ScriptValueKind.Collection)
            return null;

        return PrimitiveOf(annotation) ?? kind;
    }

    /// <summary>Maps a Python annotation onto a primitive; only the built-in scalar names qualify</summary>
    /// <param name="annotation">Annotation as written</param>
    /// <returns>The primitive, or null when the name is not one</returns>
    private static ScriptValueKind? PrimitiveOf(string? annotation) => annotation switch
    {
        "int" => ScriptValueKind.Integer,
        "float" => ScriptValueKind.Float,
        "bool" => ScriptValueKind.Boolean,
        "str" => ScriptValueKind.String,
        _ => null
    };

    /// <summary>Element spans of a list, tuple or set, dropping any the line array rejects</summary>
    /// <param name="lines">The script's raw lines</param>
    /// <returns>The element spans, in source order</returns>
    private ScriptValue[] ReduceElements(string[] lines)
    {
        var elements = new List<ScriptValue>();

        foreach (Expression element in ElementExpressions(Value))
        {
            ScriptValue? value = BuildValue(lines, element, KindOf(element));

            if (value is not null)
                elements.Add(value);
        }

        return elements.ToArray();
    }

    /// <summary>The region between a collection's brackets</summary>
    /// <param name="collection">Collection to measure</param>
    /// <returns>The inner region, or null for a bare tuple (<c>PAIR = 1, 2</c>) with no brackets at all</returns>
    /// <remarks>
    ///     A multi-line collection still gets a range, matching the C# path and what
    ///     <see cref="ScriptConstantSymbol.ElementsRange" /> documents; writing through it is refused
    ///     separately by <see cref="ScriptConstantSymbol.IsEditableInPlace" />.
    /// </remarks>
    private ScriptRange? ElementsRangeOf(Expression collection)
    {
        if (collection is not (ListExpression or TupleExpression or SetExpression))
            return null;

        int start = collection.StartIndex;
        int end = collection.EndIndex;

        if (start < 0 || end > Source.Length || end - start < 2)
            return null;

        if (!IsBracketPair(Source[start], Source[end - 1]))
            return null;

        // IronPython lines and columns are 1-based; step inside the brackets on both ends
        return new ScriptRange(
            new ScriptPosition(collection.Start.Line - 1, collection.Start.Column),
            new ScriptPosition(collection.End.Line - 1, collection.End.Column - 2)
        );
    }

    /// <summary>Whether two characters are a matching bracket pair</summary>
    /// <param name="open">Character at the span's start</param>
    /// <param name="close">Character at the span's end</param>
    /// <returns>True when they pair up</returns>
    private static bool IsBracketPair(char open, char close) =>
        (open, close) is ('[', ']') or ('(', ')') or ('{', '}');

    /// <summary>The element expressions of a list, tuple or set</summary>
    /// <param name="collection">Collection to read</param>
    /// <returns>Its items, or empty for anything else</returns>
    private static IReadOnlyList<Expression> ElementExpressions(Expression collection) => collection switch
    {
        ListExpression list => list.Items,
        TupleExpression tuple => tuple.Items,
        SetExpression set => set.Items,
        _ => []
    };

    /// <summary>Locates an expression in the raw lines and peels any string delimiters off it</summary>
    /// <param name="lines">The script's raw lines</param>
    /// <param name="expression">Expression to locate</param>
    /// <param name="kind">Kind it was classified as, which decides whether to peel quotes</param>
    /// <returns>The value, or null when its indices do not fit the source</returns>
    private ScriptValue? BuildValue(string[] lines, Expression expression, ScriptValueKind kind)
    {
        if (expression.StartIndex < 0 || expression.EndIndex > Source.Length || expression.EndIndex <= expression.StartIndex)
            return null;

        return ScriptValueBuilder.TryCreate(
            lines,
            expression.ToScriptRange(),
            Source.Substring(expression.StartIndex, expression.EndIndex - expression.StartIndex),
            kind == ScriptValueKind.String
        );
    }

    /// <summary>The assignment's comments in reading order: docstring, block above, then trailing</summary>
    /// <returns>The comments, or empty when there are none</returns>
    private string[] BuildComments()
    {
        var comments = new List<string>();

        if (!string.IsNullOrWhiteSpace(Docstring))
            comments.Add(Docstring);

        comments.AddRange(LeadingComments);

        if (!string.IsNullOrWhiteSpace(TrailingComment))
            comments.Add(TrailingComment);

        return comments.ToArray();
    }
}
