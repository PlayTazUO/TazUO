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

    private static List<ScriptConstantElementEdit> Replaced(ScriptConstantEdit edit, int index, string text)
    {
        List<ScriptConstantElementEdit> elements = edit.SnapshotElements();
        elements[index] = elements[index] with { Text = text };

        return elements;
    }

    [Fact]
    public void Python_List_KeepsItsBracketsAndSeparator()
    {
        ScriptConstantEdit edit = PyEdit("IDS = [1, 2]");

        edit.RenderElements(Replaced(edit, 1, "9")).Should().Be("[1, 9]");
    }

    [Fact]
    public void Python_Tuple_KeepsItsParentheses()
    {
        ScriptConstantEdit edit = PyEdit("IDS = (1, 2)");

        edit.RenderElements(Replaced(edit, 0, "9")).Should().Be("(9, 2)");
    }

    [Fact]
    public void Python_TightSeparator_IsPreserved()
    {
        ScriptConstantEdit edit = PyEdit("IDS = [1,2]");

        edit.RenderElements(edit.SnapshotElements().Append(new ScriptConstantElementEdit("", "3", "")).ToList())
            .Should().Be("[1,2,3]");
    }

    [Fact]
    public void CSharp_ImplicitArray_IsNotRewrittenAsACollectionExpression()
    {
        ScriptConstantEdit edit = CsEdit("var IDS = new[] { 1, 2 };");

        edit.RenderElements(Replaced(edit, 1, "9")).Should().Be("new[] { 1, 9 }");
    }

    [Fact]
    public void CSharp_TypedArray_KeepsItsTypeAndBraces()
    {
        ScriptConstantEdit edit = CsEdit("var IDS = new int[] { 1, 2 };");

        edit.RenderElements(Replaced(edit, 0, "9")).Should().Be("new int[] { 9, 2 }");
    }

    [Fact]
    public void CSharp_CollectionExpression_StaysACollectionExpression()
    {
        ScriptConstantEdit edit = CsEdit("int[] IDS = [1, 2];");

        edit.RenderElements(Replaced(edit, 1, "9")).Should().Be("[1, 9]");
    }

    [Fact]
    public void StringElements_AreRequotedOnWrite()
    {
        ScriptConstantEdit edit = PyEdit("NAMES = [\"a\", \"b\"]");

        edit.SnapshotElements().Select(e => e.Text).Should().Equal("a", "b");
        edit.RenderElements(Replaced(edit, 0, "x,y")).Should().Be("[\"x,y\", \"b\"]");
    }

    [Fact]
    public void AddedElement_InheritsTheDelimitersOfTheLastOne()
    {
        ScriptConstantEdit edit = PyEdit("NAMES = [\"a\"]");
        List<ScriptConstantElementEdit> elements = edit.SnapshotElements();
        elements.Add(elements[^1] with { Text = "b" });

        edit.RenderElements(elements).Should().Be("[\"a\", \"b\"]");
    }

    [Fact]
    public void RemovingEveryElement_LeavesAnEmptyLiteral()
    {
        ScriptConstantEdit edit = CsEdit("var IDS = new[] { 1, 2 };");

        edit.RenderElements([]).Should().Be("new[] {  }");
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
