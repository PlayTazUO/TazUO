#nullable enable

using System.Collections.Generic;
using System.Linq;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.LegionScripting.Analysis;
using ClassicUO.LegionScripting.Analysis.CSharp;
using ClassicUO.LegionScripting.Analysis.Python;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.LegionScripting.Analysis;

/// <summary>
/// Rebuilding a collection literal around an edited element list. The offsets here decide whether a
/// C# array keeps its own syntax or gets quietly rewritten into something else.
/// </summary>
public class ScriptConstantEditTests
{
    private static ScriptConstantEdit PyEdit(string line) => new(
        new PythonScriptAnalyzer([line]).GetConstants(ScriptConstantScopes.Default).Single()
    );

    private static ScriptConstantEdit CsEdit(string line) => new(
        new CSharpScriptAnalyzer([line]).GetConstants(ScriptConstantScopes.Default).Single()
    );

    /// <summary>Commits an element list the way the dialog does, and returns the resulting source.</summary>
    private static string Committed(ScriptConstantEdit edit, IReadOnlyList<ScriptConstantElementEdit> elements)
    {
        edit.CommitElements(elements);

        return edit.EditValue;
    }

    private static List<ScriptConstantElementEdit> Replaced(ScriptConstantEdit edit, int index, string text)
    {
        List<ScriptConstantElementEdit> elements = [..edit.Elements];
        elements[index] = elements[index] with { Text = text };

        return elements;
    }

    private static List<ScriptConstantElementEdit> Removed(ScriptConstantEdit edit, int index)
    {
        List<ScriptConstantElementEdit> elements = [..edit.Elements];
        elements.RemoveAt(index);

        return elements;
    }

    private static List<ScriptConstantElementEdit> Added(ScriptConstantEdit edit, string text)
    {
        List<ScriptConstantElementEdit> elements = [..edit.Elements];
        elements.Add(new ScriptConstantElementEdit(string.Empty, text, string.Empty));

        return elements;
    }

    [Fact]
    public void Python_List_KeepsItsBracketsAndSeparator()
    {
        ScriptConstantEdit edit = PyEdit("IDS = [1, 2]");

        Committed(edit, Replaced(edit, 1, "9")).Should().Be("[1, 9]");
    }

    [Fact]
    public void Python_Tuple_KeepsItsParentheses()
    {
        ScriptConstantEdit edit = PyEdit("IDS = (1, 2)");

        Committed(edit, Replaced(edit, 0, "9")).Should().Be("(9, 2)");
    }

    [Fact]
    public void Python_TightSeparator_IsPreserved()
    {
        ScriptConstantEdit edit = PyEdit("IDS = [1,2]");

        Committed(edit, [..edit.Elements, new ScriptConstantElementEdit("", "3", "")]).Should().Be("[1,2,3]");
    }

    [Fact]
    public void CSharp_ImplicitArray_IsNotRewrittenAsACollectionExpression()
    {
        ScriptConstantEdit edit = CsEdit("var IDS = new[] { 1, 2 };");

        Committed(edit, Replaced(edit, 1, "9")).Should().Be("new[] { 1, 9 }");
    }

    [Fact]
    public void CSharp_TypedArray_KeepsItsTypeAndBraces()
    {
        ScriptConstantEdit edit = CsEdit("var IDS = new int[] { 1, 2 };");

        Committed(edit, Replaced(edit, 0, "9")).Should().Be("new int[] { 9, 2 }");
    }

    [Fact]
    public void CSharp_CollectionExpression_StaysACollectionExpression()
    {
        ScriptConstantEdit edit = CsEdit("int[] IDS = [1, 2];");

        Committed(edit, Replaced(edit, 1, "9")).Should().Be("[1, 9]");
    }

    [Fact]
    public void StringElements_AreRequotedOnWrite()
    {
        ScriptConstantEdit edit = PyEdit("NAMES = [\"a\", \"b\"]");

        edit.Elements.Select(e => e.Text).Should().Equal("a", "b");
        Committed(edit, Replaced(edit, 0, "x,y")).Should().Be("[\"x,y\", \"b\"]");
    }

    [Fact]
    public void AddedElement_InheritsTheDelimitersOfTheLastOne()
    {
        ScriptConstantEdit edit = PyEdit("NAMES = [\"a\"]");
        List<ScriptConstantElementEdit> elements = [..edit.Elements];
        elements.Add(elements[^1] with { Text = "b" });

        Committed(edit, elements).Should().Be("[\"a\", \"b\"]");
    }

    [Fact]
    public void RemovingEveryElement_LeavesAnEmptyLiteral()
    {
        ScriptConstantEdit edit = CsEdit("var IDS = new[] { 1, 2 };");

        Committed(edit, []).Should().Be("new[] {  }");
    }

    [Fact]
    public void Python_SingleTuple_KeepsItsTrailingComma()
    {
        // Without the comma `(1,)` becomes the integer 1, which is a different value entirely.
        ScriptConstantEdit edit = PyEdit("ONE = (1,)");

        Committed(edit, Replaced(edit, 0, "5")).Should().Be("(5,)");
    }

    [Fact]
    public void CSharp_TrailingComma_IsPreserved()
    {
        ScriptConstantEdit edit = CsEdit("var IDS = new[] { 1, 2, };");

        Committed(edit, Replaced(edit, 1, "9")).Should().Be("new[] { 1, 9, }");
    }

    [Theory]
    [InlineData("IDS = []", "[1]")]
    [InlineData("IDS = ()", "[1]")]
    public void Python_EmptyCollection_CanBeFilled(string line, string expectedDisplay)
    {
        ScriptConstantEdit edit = PyEdit(line);

        edit.CanEditElements.Should().BeTrue();
        edit.CommitElements([new ScriptConstantElementEdit("", "1", "")]);
        edit.DisplayValue.Should().Be(expectedDisplay);
    }

    [Fact]
    public void CSharp_EmptyBraces_CanBeFilledAndKeepTheirPadding()
    {
        ScriptConstantEdit edit = CsEdit("var IDS = new int[] { };");

        edit.CanEditElements.Should().BeTrue();
        Committed(edit, [new ScriptConstantElementEdit("", "1", "")]).Should().Be("new int[] { 1 }");
    }

    [Theory]
    [InlineData("var IDS = new[] { 1, 2 };", "[1, 2]")]
    [InlineData("var IDS = new int[] { 1, 2 };", "[1, 2]")]
    [InlineData("int[] IDS = [1, 2];", "[1, 2]")]
    [InlineData("string[] N = [\"a\", \"b\"];", "[\"a\", \"b\"]")]
    [InlineData("int[] IDS = [];", "[]")]
    public void CSharp_Display_NormalizesCollectionSyntax(string line, string expected)
    {
        ScriptConstantEdit edit = CsEdit(line);

        edit.ShowsElementList.Should().BeTrue();
        edit.DisplayValue.Should().Be(expected);
    }

    [Theory]
    [InlineData("IDS = [1, 2]", "[1, 2]")]
    [InlineData("IDS = (1, 2)", "[1, 2]")]
    [InlineData("IDS = {1, 2}", "[1, 2]")]
    [InlineData("IDS = []", "[]")]
    public void Python_Display_NormalizesCollectionSyntax(string line, string expected)
    {
        PyEdit(line).DisplayValue.Should().Be(expected);
    }

    [Fact]
    public void MultiLineCollection_IsNormalizedForDisplayButNotEditable()
    {
        ScriptConstantEdit edit = new(
            new PythonScriptAnalyzer(["SPREAD = [", "    1,", "    2,", "    3", "]"])
                .GetConstants(ScriptConstantScopes.Default)
                .Single()
        );

        edit.Constant.IsEditableInPlace.Should().BeFalse();
        edit.CanEditElements.Should().BeFalse();
        edit.ShowsElementList.Should().BeTrue();
        edit.DisplayValue.Should().Be("[1, 2, 3]");
    }

    [Theory]
    [InlineData("var IDS = new int[3];")]
    [InlineData("const int MAX = 10;")]
    public void WithoutAnElementList_DisplayIsTheSourceAndTheListEditorIsRefused(string line)
    {
        ScriptConstantEdit edit = CsEdit(line);

        edit.ShowsElementList.Should().BeFalse();
        edit.CanEditElements.Should().BeFalse();
        edit.DisplayValue.Should().Be(edit.Constant.Value.Text);
    }

    [Fact]
    public void PythonBareTuple_HasNoElementListToEdit()
    {
        // `PAIR = 1, 2` is a tuple with no brackets, so there is nowhere to write a new list.
        ScriptConstantEdit edit = PyEdit("PAIR = 1, 2");

        edit.CanEditElements.Should().BeFalse();
        edit.DisplayValue.Should().Be("1, 2");
    }

    [Theory]
    // A tuple of one needs the comma whatever the original had: without it the value is an integer.
    [InlineData("IDS = (1, 2)", "(1,)")]
    [InlineData("IDS = [1, 2]", "[1]")]
    public void Python_DownToOneElement_KeepsTheCollectionItWas(string line, string expected)
    {
        ScriptConstantEdit edit = PyEdit(line);

        Committed(edit, Removed(edit, 1)).Should().Be(expected);
    }

    [Fact]
    public void PythonEmptyTuple_GainsTheCommaWithItsFirstElement()
    {
        ScriptConstantEdit edit = PyEdit("IDS = ()");

        Committed(edit, Added(edit, "1")).Should().Be("(1,)");
    }

    [Fact]
    public void CSharpSingleElementArray_GainsNoComma()
    {
        ScriptConstantEdit edit = CsEdit("int[] IDS = [1, 2];");

        Committed(edit, Removed(edit, 1)).Should().Be("[1]");
    }

    [Fact]
    public void CSharpSpread_IsOfferedAsSourceTextOnly()
    {
        // The element list cannot hold `..OTHER`, and rebuilding the brackets without it would
        // silently drop those values.
        ScriptConstantEdit edit = CsEdit("int[] IDS = [1, ..OTHER];");

        edit.Constant.Elements.Should().BeEmpty();
        edit.Constant.ElementsRange.Should().BeNull();
        edit.CanEditElements.Should().BeFalse();
        edit.ShowsElementList.Should().BeFalse();
        edit.DisplayValue.Should().Be("[1, ..OTHER]");
    }

    [Fact]
    public void EditedEntry_ReportsItselfDirtyOnlyAfterAChange()
    {
        ScriptConstantEdit edit = PyEdit("MAX = 10");

        edit.IsDirty.Should().BeFalse();

        edit.EditValue = "20";

        edit.IsDirty.Should().BeTrue();
    }
}
