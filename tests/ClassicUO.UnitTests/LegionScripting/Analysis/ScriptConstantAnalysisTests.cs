#nullable enable

using System.Linq;
using ClassicUO.LegionScripting.Analysis;
using ClassicUO.LegionScripting.Analysis.CSharp;
using ClassicUO.LegionScripting.Analysis.Python;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.LegionScripting.Analysis;

/// <summary>
/// What the constants editor is allowed to offer, and - more importantly - the spans it records: a
/// wrong column silently rewrites the wrong part of a user's script.
/// </summary>
public class ScriptConstantAnalysisTests
{
    private static ScriptConstantSymbol[] Py(params string[] lines) =>
        new PythonScriptAnalyzer(lines).GetConstants(ScriptConstantScopes.Default);

    private static ScriptConstantSymbol[] PyAll(params string[] lines) =>
        new PythonScriptAnalyzer(lines).GetConstants(ScriptConstantScopes.All);

    private static ScriptConstantSymbol[] Cs(params string[] lines) =>
        new CSharpScriptAnalyzer(lines).GetConstants(ScriptConstantScopes.Default);

    private static ScriptConstantSymbol[] CsAll(params string[] lines) =>
        new CSharpScriptAnalyzer(lines).GetConstants(ScriptConstantScopes.All);

    #region Python

    [Fact]
    public void Python_TopLevelAssignments_AreFoundWithEmptyScope()
    {
        ScriptConstantSymbol[] constants = Py("import API", "MAX_DISTANCE = 10", "NAME = \"AAAA\"");

        constants.Select(c => c.FullName).Should().Equal("MAX_DISTANCE", "NAME");
        constants.Select(c => c.Scope).Should().AllSatisfy(scope => scope.Should().BeEmpty());
        constants[0].Value.Text.Should().Be("10");
        constants[1].Value.Text.Should().Be("AAAA");
    }

    [Fact]
    public void Python_NestedClasses_CarryTheirScopePath()
    {
        ScriptConstantSymbol constant = Py("class A:", "    class B:", "        class C:", "            MY_CONST = 5")
            .Should().ContainSingle().Subject;

        constant.Name.Should().Be("MY_CONST");
        constant.Scope.Select(s => s.Name).Should().Equal("A", "B", "C");
        constant.Scope.Should().AllSatisfy(s => s.Kind.Should().Be(ScriptScopeKind.Type));
        constant.FullName.Should().Be("A.B.C.MY_CONST");
        constant.ScopeDisplay().Should().Be("A › B › C");
    }

    [Theory]
    [InlineData("MAX = 10  # tune me", "10", "", "")]
    [InlineData("NAME = \"AAAA\"", "AAAA", "\"", "\"")]
    [InlineData("NAME = 'AAAA'", "AAAA", "'", "'")]
    [InlineData("NAME = \"\"\"AAAA\"\"\"", "AAAA", "\"\"\"", "\"\"\"")]
    [InlineData("NAME = \"\"", "", "\"", "\"")]
    [InlineData("NAME = \"a\\nb\"", "a\\nb", "\"", "\"")]
    [InlineData("IDS = [1, 2]", "[1, 2]", "", "")]
    [InlineData("FLAG = True", "True", "", "")]
    public void Python_Span_SeparatesValueFromItsDelimiters(string line, string text, string prefix, string suffix)
    {
        string[] lines = [line];

        ScriptConstantSymbol constant = Py(lines).Should().ContainSingle().Subject;

        constant.Value.Text.Should().Be(text);
        constant.Value.Prefix.Should().Be(prefix);
        constant.Value.Suffix.Should().Be(suffix);
        lines[0].Substring(constant.Value.Range.Start.Column, constant.Value.SpanLength)
            .Should().Be(constant.Value.SpanText);
    }

    [Fact]
    public void Python_FormattedString_KeepsItsPrefixOutOfTheValue()
    {
        ScriptConstantSymbol constant = Py("NAME = f\"{1}\"").Should().ContainSingle().Subject;

        constant.Value.Text.Should().Be("{1}");
        constant.Value.Prefix.Should().Be("f\"");
        constant.Value.Render("{2}").Should().Be("f\"{2}\"");
        constant.Kind.Should().Be(ScriptValueKind.String);
    }

    [Fact]
    public void Python_Render_RestoresDelimitersAroundAnEditedValue()
    {
        ScriptConstantSymbol constant = Py("NAME = 'AAAA'").Should().ContainSingle().Subject;

        constant.Value.Render("BBB").Should().Be("'BBB'");
        constant.Value.SpanText.Should().Be("'AAAA'");
    }

    [Fact]
    public void Python_IndentedClassMember_ReportsColumnOnItsOwnLine()
    {
        string[] lines = ["class A:", "        TIMEOUT = 250"];

        ScriptConstantSymbol constant = Py(lines).Should().ContainSingle().Subject;

        constant.Value.Range.Start.Line.Should().Be(1);
        constant.Value.Range.Start.Column.Should().Be(lines[1].IndexOf("250"));
    }

    [Fact]
    public void Python_FunctionLocalsLowercaseAndTupleTargets_AreIgnoredByDefault()
    {
        ScriptConstantSymbol[] constants = Py(
            "def run():",
            "    INNER = 1",
            "lower = 2",
            "A, B = 1, 2",
            "KEEP = 3"
        );

        constants.Select(c => c.FullName).Should().Equal("KEEP");
    }

    [Fact]
    public void Python_FunctionLocals_AppearOnlyWhenCallableIsRequested()
    {
        string[] lines = ["class Holder:", "    def run(self):", "        INNER = 1", "TOP = 2"];

        Py(lines).Select(c => c.FullName).Should().Equal("TOP");

        ScriptConstantSymbol[] all = PyAll(lines);

        all.Select(c => c.FullName).Should().Equal("Holder.run.INNER", "TOP");
        all[0].Scope.Last().Kind.Should().Be(ScriptScopeKind.Method);
    }

    [Fact]
    public void Python_MultiLineValue_IsSurfacedReadOnly()
    {
        ScriptConstantSymbol[] constants = Py("SPREAD = [", "    1,", "]", "FLAT = [1]");

        constants.Select(c => c.FullName).Should().Equal("SPREAD", "FLAT");
        constants[0].IsEditableInPlace.Should().BeFalse();
        constants[1].IsEditableInPlace.Should().BeTrue();
    }

    [Fact]
    public void Python_AnnotatedAssignment_IsFoundWithItsAnnotation()
    {
        ScriptConstantSymbol constant = Py("TIMEOUT: int = 250").Should().ContainSingle().Subject;

        constant.Value.Text.Should().Be("250");
        constant.DeclaredType.Should().Be("int");
    }

    [Fact]
    public void Python_LineIndices_SurviveBlankAndCommentLines()
    {
        ScriptConstantSymbol[] constants = Py("# header", "", "FIRST = 1", "", "SECOND = 2");

        constants.Select(c => c.Value.Range.Start.Line).Should().Equal(2, 4);
    }

    [Fact]
    public void Python_ApiImport_DoesNotShiftLineNumbers()
    {
        // Python runs a form of the source with these imports blanked out; the analyzer must stay on
        // the raw file's numbering, which is what gets written back.
        ScriptConstantSymbol[] constants = Py("import API", "from foo import API", "DELAY = 500");

        constants.Should().ContainSingle().Which.Value.Range.Start.Line.Should().Be(2);
    }

    [Fact]
    public void Python_DuplicateName_YieldsTwoIndependentSymbols()
    {
        ScriptConstantSymbol[] constants = Py("MAX = 1", "MAX = 2");

        constants.Should().HaveCount(2);
        constants.Select(c => c.Value.Text).Should().Equal("1", "2");
        constants.Select(c => c.Value.Range.Start.Line).Should().Equal(0, 1);
    }

    #endregion

    #region C#

    [Fact]
    public void CSharp_TopLevelConst_IsFoundWithEmptyScope()
    {
        string[] lines = ["const int MAX_DISTANCE = 10;", "const string Name = \"AAAA\";"];

        ScriptConstantSymbol[] constants = Cs(lines);

        constants.Select(c => c.FullName).Should().Equal("MAX_DISTANCE", "Name");
        constants.Select(c => c.Scope).Should().AllSatisfy(scope => scope.Should().BeEmpty());
        lines[0].Substring(constants[0].Value.Range.Start.Column, constants[0].Value.SpanLength).Should().Be("10");
        constants[1].Value.Text.Should().Be("AAAA");
        constants[1].Value.SpanText.Should().Be("\"AAAA\"");
    }

    [Theory]
    [InlineData("const string NAME = \"AAAA\";", "AAAA", "\"", "\"")]
    [InlineData("const string NAME = @\"C:\\x\";", "C:\\x", "@\"", "\"")]
    [InlineData("const string NAME = \"\";", "", "\"", "\"")]
    [InlineData("const string NAME = $\"{1}\";", "{1}", "$\"", "\"")]
    [InlineData("const string NAME = \"\"\"AAAA\"\"\";", "AAAA", "\"\"\"", "\"\"\"")]
    [InlineData("const int MAX = 10; // tune me", "10", "", "")]
    public void CSharp_Span_SeparatesValueFromItsDelimiters(string line, string text, string prefix, string suffix)
    {
        string[] lines = [line];

        ScriptConstantSymbol constant = Cs(lines).Should().ContainSingle().Subject;

        constant.Value.Text.Should().Be(text);
        constant.Value.Prefix.Should().Be(prefix);
        constant.Value.Suffix.Should().Be(suffix);
        lines[0].Substring(constant.Value.Range.Start.Column, constant.Value.SpanLength)
            .Should().Be(constant.Value.SpanText);
    }

    [Fact]
    public void CSharp_NamespaceAndType_BecomeSeparateScopeSegments()
    {
        ScriptConstantSymbol constant = Cs(
            "namespace A.B;",
            "class Holder { public const int MAX = 1; }"
        ).Should().ContainSingle().Subject;

        constant.FullName.Should().Be("A.B.Holder.MAX");
        constant.Scope.Select(s => s.Kind).Should().Equal(
            ScriptScopeKind.Namespace,
            ScriptScopeKind.Namespace,
            ScriptScopeKind.Type
        );
    }

    [Fact]
    public void CSharp_MethodBodyConst_AppearsOnlyWhenCallableIsRequested()
    {
        string[] lines =
        [
            "class Holder {",
            "    void Method() { const int INNER = 3; }",
            "}",
            "const int TOP = 1;",
        ];

        Cs(lines).Select(c => c.FullName).Should().Equal("TOP");

        ScriptConstantSymbol[] all = CsAll(lines);

        all.Select(c => c.FullName).Should().Equal("Holder.Method.INNER", "TOP");
        all[0].Scope.Last().Kind.Should().Be(ScriptScopeKind.Method);
    }

    [Fact]
    public void CSharp_UpperSnakeNonConstIsIncluded_LowercaseIsNot()
    {
        ScriptConstantSymbol[] constants = Cs(
            "static readonly int[] LOOT_IDS = new[] { 1, 2 };",
            "var lowercase = 5;"
        );

        constants.Select(c => c.FullName).Should().Equal("LOOT_IDS");
    }

    [Fact]
    public void CSharp_ConstWithNonUpperName_IsIncluded()
    {
        // The keyword is the language declaring immutability, so the naming convention is not needed.
        Cs("const int SomeTimeout = 5;").Should().ContainSingle().Which.Name.Should().Be("SomeTimeout");
    }

    [Fact]
    public void CSharp_NestedTypes_CarryTheirScopePath()
    {
        ScriptConstantSymbol constant = Cs("class A { class B { class C { public const int MY_CONST = 5; } } }")
            .Should().ContainSingle().Subject;

        constant.Scope.Select(scope => scope.Name).Should().Equal("A", "B", "C");
        constant.Scope.Should().AllSatisfy(scope => scope.Kind.Should().Be(ScriptScopeKind.Type));
        constant.FullName.Should().Be("A.B.C.MY_CONST");
    }

    [Fact]
    public void CSharp_IndentedTypeMember_ReportsColumnOnItsOwnLine()
    {
        string[] lines = ["class A {", "        public const int TIMEOUT = 250;", "}"];

        ScriptConstantSymbol constant = Cs(lines).Should().ContainSingle().Subject;

        constant.Value.Range.Start.Line.Should().Be(1);
        constant.Value.Range.Start.Column.Should().Be(lines[1].IndexOf("250"));
    }

    [Fact]
    public void CSharp_LineIndices_SurviveBlankAndCommentLines()
    {
        ScriptConstantSymbol[] constants = Cs(
            "// header",
            "",
            "const int FIRST = 1;",
            "",
            "const int SECOND = 2;"
        );

        constants.Select(c => c.Value.Range.Start.Line).Should().Equal(2, 4);
    }

    [Fact]
    public void CSharp_MultiLineValue_IsSurfacedReadOnly()
    {
        ScriptConstantSymbol[] constants = Cs("int[] SPREAD = [", "    1,", "];", "int[] FLAT = [1];");

        constants.Select(c => c.FullName).Should().Equal("SPREAD", "FLAT");
        constants[0].IsEditableInPlace.Should().BeFalse();
        constants[1].IsEditableInPlace.Should().BeTrue();
    }

    [Fact]
    public void CSharp_CommaInsideAStringElement_DoesNotSplitIt()
    {
        ScriptConstantSymbol constant = Cs("string[] NAMES = [\"a,b\", \"c\"];").Should().ContainSingle().Subject;

        constant.Elements.Select(e => e.Text).Should().Equal("a,b", "c");
        constant.Elements.Select(e => e.Prefix).Should().AllBe("\"");
    }

    [Fact]
    public void CSharp_SlashesInsideAStringLiteral_AreNotAComment()
    {
        ScriptConstantSymbol constant = Cs("const string URL = \"http://x/y\";").Should().ContainSingle().Subject;

        constant.Value.Text.Should().Be("http://x/y");
        constant.Comments.Should().BeEmpty();
    }

    [Fact]
    public void CSharp_SameNameInTwoScopes_YieldsTwoSymbols()
    {
        ScriptConstantSymbol[] constants = Cs(
            "class A { public const int MAX = 1; }",
            "class B { public const int MAX = 2; }"
        );

        constants.Select(c => c.FullName).Should().Equal("A.MAX", "B.MAX");
        constants.Select(c => c.Value.Text).Should().Equal("1", "2");
    }

    #endregion

    #region Comments

    [Fact]
    public void CSharp_TrailingComment_IsCaptured()
    {
        Cs("const int MAX = 10; // tune me")
            .Should().ContainSingle().Which.Comments.Should().Equal("tune me");
    }

    [Fact]
    public void Python_TrailingComment_IsCaptured()
    {
        Py("MAX = 10  # tune me")
            .Should().ContainSingle().Which.Comments.Should().Equal("tune me");
    }

    [Fact]
    public void CSharp_LeadingBlock_StopsAtABlankLine()
    {
        ScriptConstantSymbol constant = Cs(
            "// unrelated, far above",
            "",
            "// first",
            "// second",
            "const int MAX = 10;"
        ).Should().ContainSingle().Subject;

        constant.Comments.Should().Equal("first", "second");
    }

    [Fact]
    public void Python_LeadingBlock_StopsAtABlankLine()
    {
        ScriptConstantSymbol constant = Py(
            "# unrelated, far above",
            "",
            "# first",
            "# second",
            "MAX = 10"
        ).Should().ContainSingle().Subject;

        constant.Comments.Should().Equal("first", "second");
    }

    [Fact]
    public void CSharp_DocComment_IsCapturedWithItsXmlFlattened()
    {
        ScriptConstantSymbol constant = Cs(
            "/// <summary>How far to look.</summary>",
            "const int MAX = 10;"
        ).Should().ContainSingle().Subject;

        constant.Comments.Should().Equal("How far to look.");
    }

    [Fact]
    public void Python_AttributeDocstring_IsCaptured()
    {
        ScriptConstantSymbol constant = Py("MAX = 10", "\"\"\"How far to look.\"\"\"")
            .Should().ContainSingle().Subject;

        constant.Comments.Should().Equal("How far to look.");
    }

    [Fact]
    public void Python_HashInsideAStringLiteral_IsNotAComment()
    {
        ScriptConstantSymbol constant = Py("URL = \"http://x/#anchor\"").Should().ContainSingle().Subject;

        constant.Value.Text.Should().Be("http://x/#anchor");
        constant.Comments.Should().BeEmpty();
    }

    #endregion

    #region Collections

    [Theory]
    [InlineData("var IDS = new[] { 1, 2 };")]
    [InlineData("var IDS = new int[] { 1, 2 };")]
    [InlineData("int[] IDS = [1, 2];")]
    public void CSharp_CollectionForms_ExposeTheirElements(string line)
    {
        ScriptConstantSymbol constant = Cs(line).Should().ContainSingle().Subject;

        constant.Kind.Should().Be(ScriptValueKind.Collection);
        constant.Elements.Select(e => e.Text).Should().Equal("1", "2");
    }

    [Theory]
    [InlineData("IDS = [1, 2]")]
    [InlineData("IDS = (1, 2)")]
    public void Python_CollectionForms_ExposeTheirElements(string line)
    {
        ScriptConstantSymbol constant = Py(line).Should().ContainSingle().Subject;

        constant.Kind.Should().Be(ScriptValueKind.Collection);
        constant.Elements.Select(e => e.Text).Should().Equal("1", "2");
    }

    [Theory]
    [InlineData("IDS = []")]
    [InlineData("IDS = ()")]
    public void Python_EmptyCollection_HasNoElements(string line)
    {
        Py(line).Should().ContainSingle().Which.Elements.Should().BeEmpty();
    }

    [Fact]
    public void CSharp_EmptyCollection_HasNoElements()
    {
        Cs("int[] IDS = [];").Should().ContainSingle().Which.Elements.Should().BeEmpty();
    }

    [Fact]
    public void Python_CommaInsideAStringElement_DoesNotSplitIt()
    {
        ScriptConstantSymbol constant = Py("NAMES = [\"a,b\", \"c\"]").Should().ContainSingle().Subject;

        constant.Elements.Select(e => e.Text).Should().Equal("a,b", "c");
        constant.Elements.Select(e => e.Prefix).Should().AllBe("\"");
    }

    [Fact]
    public void Python_Dictionary_IsNotTreatedAsAnElementList()
    {
        Py("LOOKUP = {1: 2}").Should().ContainSingle().Which.Kind.Should().Be(ScriptValueKind.Unknown);
    }

    #endregion

    #region Kind and type checking

    [Theory]
    [InlineData("A = 10", ScriptValueKind.Integer)]
    [InlineData("A = 0x0EED", ScriptValueKind.Integer)]
    [InlineData("A = -1", ScriptValueKind.Integer)]
    [InlineData("A = 1.5", ScriptValueKind.Float)]
    [InlineData("A = True", ScriptValueKind.Boolean)]
    [InlineData("A = \"x\"", ScriptValueKind.String)]
    [InlineData("A = [1]", ScriptValueKind.Collection)]
    [InlineData("A = None", ScriptValueKind.Unknown)]
    [InlineData("A = B * 2", ScriptValueKind.Unknown)]
    [InlineData("A = len(B)", ScriptValueKind.Unknown)]
    public void Python_Kind_FollowsTheLiteral(string line, ScriptValueKind expected)
    {
        Py(line).Should().ContainSingle().Which.Kind.Should().Be(expected);
    }

    [Theory]
    [InlineData("const int A = 10;", ScriptValueKind.Integer)]
    [InlineData("const int A = 0x0EED;", ScriptValueKind.Integer)]
    [InlineData("const int A = -1;", ScriptValueKind.Integer)]
    [InlineData("const double A = 1.5;", ScriptValueKind.Float)]
    [InlineData("const bool A = true;", ScriptValueKind.Boolean)]
    [InlineData("const string A = \"x\";", ScriptValueKind.String)]
    [InlineData("int[] A = [1];", ScriptValueKind.Collection)]
    [InlineData("const int A = OTHER * 2;", ScriptValueKind.Unknown)]
    [InlineData("var A = Compute();", ScriptValueKind.Unknown)]
    public void CSharp_Kind_FollowsTheLiteral(string line, ScriptValueKind expected)
    {
        Cs(line).Should().ContainSingle().Which.Kind.Should().Be(expected);
    }

    [Theory]
    [InlineData("const int MAX = 10;", true, ScriptValueKind.Integer)]
    [InlineData("const string S = \"a\";", true, ScriptValueKind.String)]
    [InlineData("var X = 10;", true, ScriptValueKind.Integer)]
    [InlineData("const double RATE = 10;", true, ScriptValueKind.Float)]
    [InlineData("const int M = OTHER * 2;", false, null)]
    [InlineData("var X = Compute();", false, null)]
    [InlineData("int[] IDS = [1, 2];", false, null)]
    public void CSharp_TypeCheckability_MatchesTheDeclaredPrimitive(
        string line,
        bool checkable,
        ScriptValueKind? validationKind
    )
    {
        ScriptConstantSymbol constant = Cs(line).Should().ContainSingle().Subject;

        constant.IsTypeCheckable.Should().Be(checkable);
        constant.ValidationKind.Should().Be(validationKind);
    }

    [Theory]
    [InlineData("MAX = 10", true, ScriptValueKind.Integer)]
    [InlineData("RATE: float = 10", true, ScriptValueKind.Float)]
    [InlineData("MAX = OTHER * 2", false, null)]
    [InlineData("IDS = [1, 2]", false, null)]
    public void Python_TypeCheckability_MatchesTheAnnotation(
        string line,
        bool checkable,
        ScriptValueKind? validationKind
    )
    {
        ScriptConstantSymbol constant = Py(line).Should().ContainSingle().Subject;

        constant.IsTypeCheckable.Should().Be(checkable);
        constant.ValidationKind.Should().Be(validationKind);
    }

    #endregion

    #region Writeback

    [Fact]
    public void Write_ReplacesOnlyTheInitializer()
    {
        string[] lines = ["public const int MAX = 10; // tune me"];

        ScriptConstantSymbol constant = Cs(lines).Should().ContainSingle().Subject;

        ScriptSpanWriter.TryWrite(lines, constant.Value, "42").Should().BeTrue();
        lines[0].Should().Be("public const int MAX = 42; // tune me");
    }

    [Fact]
    public void Write_RestoresStringDelimiters()
    {
        string[] lines = ["NAME = 'AAAA'  # keep"];

        ScriptConstantSymbol constant = Py(lines).Should().ContainSingle().Subject;

        ScriptSpanWriter.TryWrite(lines, constant.Value, "BB").Should().BeTrue();
        lines[0].Should().Be("NAME = 'BB'  # keep");
    }

    [Fact]
    public void Write_RefusesAStaleSpan()
    {
        string[] lines = ["MAX = 10"];

        ScriptConstantSymbol constant = Py(lines).Should().ContainSingle().Subject;
        lines[0] = "MAX = 99999";

        ScriptSpanWriter.TryWrite(lines, constant.Value, "42").Should().BeFalse();
        lines[0].Should().Be("MAX = 99999");
    }

    [Fact]
    public void Write_RefusesAMultiLineSpan()
    {
        string[] lines = ["SPREAD = [", "    1,", "]"];

        ScriptConstantSymbol constant = Py(lines).Should().ContainSingle().Subject;

        ScriptSpanWriter.TryWrite(lines, constant.Value, "[2]").Should().BeFalse();
    }

    [Fact]
    public void Write_TwoConstantsOnOneLine_LandCorrectlyInDescendingColumnOrder()
    {
        string[] lines = ["const int A = 1; const int B = 2;"];

        ScriptConstantSymbol[] constants = Cs(lines);

        constants.Should().HaveCount(2);

        foreach (ScriptConstantSymbol constant in constants.OrderByDescending(c => c.Value.Range.Start.Column))
            ScriptSpanWriter.TryWrite(lines, constant.Value, "9").Should().BeTrue();

        lines[0].Should().Be("const int A = 9; const int B = 9;");
    }

    #endregion

    #region Python global and nonlocal

    [Fact]
    public void Python_ModuleLevelGlobal_IsANoOpAndHidesNothing()
    {
        // Legal Python and legal to IronPython, but it declares nothing - the assignment below it is
        // still a module-level constant.
        Py("FOO = 0", "global FOO").Select(c => c.FullName).Should().Equal("FOO");
    }

    [Fact]
    public void Python_ClassBodyGlobal_SuppressesTheAttributeItWouldOtherwiseDeclare()
    {
        // A class body is its own code block, so `global` applies there exactly as it does in a
        // function: this binds the module-level FOO and declares no class attribute at all. Checked
        // against CPython - `A.FOO` raises AttributeError while the module FOO becomes 5.
        PyAll("class A:", "    global FOO", "    FOO = 5").Should().BeEmpty();
    }

    [Fact]
    public void Python_ModuleConstant_SurvivesAFunctionDeclaringItGlobal()
    {
        ScriptConstantSymbol[] constants = PyAll(
            "FOO = 5",
            "def run():",
            "    global FOO",
            "    FOO = 1"
        );

        constants.Select(c => c.FullName).Should().Equal("FOO");
        constants[0].Value.Range.Start.Line.Should().Be(0);
    }

    [Fact]
    public void Python_GlobalAssignmentInsideAFunction_IsNotAConstant()
    {
        PyAll("def f():", "    global FOO", "    FOO = 5").Should().BeEmpty();
    }

    [Fact]
    public void Python_GlobalDeclaredAfterTheAssignment_StillSuppressesIt()
    {
        // IronPython accepts this ordering where CPython rejects it, so it has to be handled rather
        // than assumed away. Collecting everything before judging is what makes it work.
        PyAll("def f():", "    FOO = 1", "    global FOO").Should().BeEmpty();
    }

    [Fact]
    public void Python_GlobalDeclaredInALaterBranch_StillSuppressesTheAssignment()
    {
        PyAll("def f():", "    FOO = 1", "    if True:", "        global FOO").Should().BeEmpty();
    }

    [Fact]
    public void Python_GlobalCoveringSeveralNames_SuppressesAllOfThem()
    {
        PyAll("def f():", "    global A_ONE, A_TWO", "    A_ONE = 1", "    A_TWO = 2").Should().BeEmpty();
    }

    [Fact]
    public void Python_AnnotatedAssignmentUnderGlobal_IsAlsoSuppressed()
    {
        PyAll("def f():", "    global FOO", "    FOO: int = 5").Should().BeEmpty();
    }

    [Fact]
    public void Python_GlobalInOneScope_DoesNotSuppressTheSameNameInAnother()
    {
        // The declaration is keyed to the scope that made it, so a nested function keeps its own local.
        PyAll(
            "def f():",
            "    global FOO",
            "    FOO = 1",
            "    def g():",
            "        FOO = 2"
        ).Select(c => c.FullName).Should().Equal("f.g.FOO");

        PyAll(
            "def f():",
            "    FOO = 1",
            "    def g():",
            "        global FOO",
            "        FOO = 2"
        ).Select(c => c.FullName).Should().Equal("f.FOO");
    }

    [Fact]
    public void Python_Nonlocal_SuppressesTheInnerWriteAndKeepsTheOuterBinding()
    {
        ScriptConstantSymbol[] constants = PyAll(
            "def f():",
            "    BAR = None",
            "    def g():",
            "        nonlocal BAR",
            "        BAR = 2"
        );

        constants.Select(c => c.FullName).Should().Equal("f.BAR");
    }

    [Fact]
    public void Python_PlainFunctionLocal_IsUntouchedByTheRule()
    {
        PyAll("def f():", "    BAR = None").Select(c => c.FullName).Should().Equal("f.BAR");
    }

    [Fact]
    public void Python_GlobalAndNonlocalTogether_LeaveOnlyTheGenuineLocal()
    {
        ScriptConstantSymbol[] constants = PyAll(
            "def uhoh():",
            "    global FOO",
            "    FOO = 5",
            "    BAR = None",
            "    def woo():",
            "        nonlocal BAR",
            "        BAR = FOO + 10",
            "    woo()"
        );

        constants.Select(c => c.FullName).Should().Equal("uhoh.BAR");
    }

    #endregion

    #region Validation

    [Theory]
    [InlineData("const int MAX = 10;", "42", ScriptValueProblem.None)]
    [InlineData("const int MAX = 10;", "0xFF", ScriptValueProblem.None)]
    [InlineData("const int MAX = 10;", "1_000", ScriptValueProblem.None)]
    [InlineData("const int MAX = 10;", "10L", ScriptValueProblem.None)]
    [InlineData("const int MAX = 10;", "1.5", ScriptValueProblem.Type)]
    [InlineData("const int MAX = 10;", "\"x\"", ScriptValueProblem.Type)]
    [InlineData("const int MAX = 10;", "10 10", ScriptValueProblem.Syntax)]
    [InlineData("const double RATE = 10;", "1.5", ScriptValueProblem.None)]
    [InlineData("const double RATE = 10;", "7", ScriptValueProblem.None)]
    [InlineData("const string S = \"a\";", "b", ScriptValueProblem.None)]
    [InlineData("const string S = \"a\";", "a\"b", ScriptValueProblem.Syntax)]
    [InlineData("const int M = OTHER * 2;", "anything + 1", ScriptValueProblem.None)]
    // A value is one expression. These all parse without a single diagnostic, and writing them back
    // would graft live statements into the declaration.
    [InlineData("const int MAX = 10;", "5; System.Console.Write(1)", ScriptValueProblem.Syntax)]
    [InlineData("const int MAX = 10;", "5;", ScriptValueProblem.Syntax)]
    [InlineData("const int M = OTHER * 2;", "1; Evil()", ScriptValueProblem.Syntax)]
    // A comment runs to the end of the line, taking the declaration's own `;` with it.
    [InlineData("const int MAX = 10;", "5 // tuned", ScriptValueProblem.Syntax)]
    [InlineData("const int MAX = 10;", "5 /* tuned */", ScriptValueProblem.None)]
    [InlineData("const string S = \"a\";", "a//b", ScriptValueProblem.None)]
    // `new[] {  }` has nothing to infer an element type from - CS0826.
    [InlineData("var IDS = new[] { 1 };", "new[] {  }", ScriptValueProblem.Syntax)]
    [InlineData("var IDS = new[] { 1 };", "new[] { 2 }", ScriptValueProblem.None)]
    [InlineData("int[] IDS = [1];", "[]", ScriptValueProblem.None)]
    // `new int[2] { 1 }` is CS0847 - an explicit length has to keep matching the element count.
    [InlineData("var IDS = new int[2] { 1, 2 };", "new int[2] { 1 }", ScriptValueProblem.Syntax)]
    [InlineData("var IDS = new int[2] { 1, 2 };", "new int[2] { 3, 4 }", ScriptValueProblem.None)]
    [InlineData("var IDS = new int[2] { 1, 2 };", "new int[1] { 3 }", ScriptValueProblem.None)]
    // A length that is not a literal cannot be compared, so it is left alone.
    [InlineData("var IDS = new int[SIZE] { 1, 2 };", "new int[SIZE] { 1 }", ScriptValueProblem.None)]
    public void CSharp_Validation_DefersToTheParser(string line, string edited, ScriptValueProblem expected)
    {
        var analyzer = new CSharpScriptAnalyzer([line]);
        ScriptConstantSymbol constant = analyzer.GetConstants(ScriptConstantScopes.Default)
            .Should().ContainSingle().Subject;

        analyzer.ValidateValue(constant, edited).Should().Be(expected);
    }

    [Theory]
    [InlineData("MAX = 10", "42", ScriptValueProblem.None)]
    [InlineData("MAX = 10", "0x0EED", ScriptValueProblem.None)]
    [InlineData("MAX = 10", "0b1010", ScriptValueProblem.None)]
    // IronPython 3.4 predates PEP 515, so digit separators really would not run here. Deferring to
    // the engine rather than to CPython's grammar is the point: the check matches what executes.
    [InlineData("MAX = 10", "1_000", ScriptValueProblem.Syntax)]
    [InlineData("MAX = 10", "1.5", ScriptValueProblem.Type)]
    [InlineData("MAX = 10", "10 10", ScriptValueProblem.Syntax)]
    [InlineData("RATE: float = 10", "1.5", ScriptValueProblem.None)]
    [InlineData("RATE: float = 10", "7", ScriptValueProblem.None)]
    [InlineData("NAME = \"a\"", "b", ScriptValueProblem.None)]
    [InlineData("NAME = \"a\"", "a\"b", ScriptValueProblem.Syntax)]
    [InlineData("MAX = OTHER * 2", "anything + 1", ScriptValueProblem.None)]
    // Python allows `;`-separated statements on one line, so these parse clean too.
    [InlineData("MAX = 10", "5; print(1)", ScriptValueProblem.Syntax)]
    [InlineData("MAX = OTHER * 2", "1; evil()", ScriptValueProblem.Syntax)]
    // A comment runs to the end of the line, so it would swallow whatever followed the assignment.
    [InlineData("MAX = 10", "3 # tuned", ScriptValueProblem.Syntax)]
    [InlineData("NAME = \"a\"", "a#b", ScriptValueProblem.None)]
    public void Python_Validation_DefersToTheParser(string line, string edited, ScriptValueProblem expected)
    {
        var analyzer = new PythonScriptAnalyzer([line]);
        ScriptConstantSymbol constant = analyzer.GetConstants(ScriptConstantScopes.Default)
            .Should().ContainSingle().Subject;

        analyzer.ValidateValue(constant, edited).Should().Be(expected);
    }

    #endregion

    #region Robustness

    [Theory]
    [InlineData("def (((")]
    [InlineData("class :::")]
    public void Python_UnparseableSource_ReturnsEmptyWithoutThrowing(string line)
    {
        Py(line).Should().BeEmpty();
    }

    [Fact]
    public void CSharp_UnparseableSource_DoesNotThrow()
    {
        Cs("const int = ;;; {{{").Should().NotBeNull();
    }

    [Fact]
    public void EmptySource_ReturnsEmpty()
    {
        Py().Should().BeEmpty();
        Cs().Should().BeEmpty();
    }

    #endregion
}
