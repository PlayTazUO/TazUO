using System.Collections.Generic;
using System.Linq;
using ClassicUO.LegionScripting;
using ClassicUO.LegionScripting.ApiClasses;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.LegionScripting;

/// <summary>
/// Covers the on-play conversion of the removed top-level gump API calls to their API.Gumps form.
/// </summary>
public class ObsoleteGumpApiConverterTests
{
    public static IEnumerable<object[]> ObsoleteMethods =>
        ObsoleteGumpApiConverter.ObsoleteMethods.Select(method => new object[] { method });

    [Theory]
    [MemberData(nameof(ObsoleteMethods))]
    public void Convert_RewritesObsoleteCall(string method)
    {
        string source = $"gump = API.{method}()";

        ObsoleteGumpApiConverter.Convert(source).Should().Be($"gump = API.Gumps.{method}()");
    }

    [Theory]
    [MemberData(nameof(ObsoleteMethods))]
    public void ObsoleteMethod_IsRemovedFromLegionApi_AndExistsOnApiUiGump(string method)
    {
        typeof(LegionAPI).GetMethod(method).Should().BeNull();
        typeof(ApiUiGump).GetMethod(method).Should().NotBeNull();
    }

    [Fact]
    public void TryConvert_DetectsAndCountsObsoleteCalls()
    {
        const string source = """
            g = API.CreateGump()
            a = API.AddGump(g)
            b = API.Gumps.CreateGumpLabel("ok")
            """;

        ObsoleteGumpApiConverter.HasObsoleteCalls(source).Should().BeTrue();
        ObsoleteGumpApiConverter.CountObsoleteCalls(source).Should().Be(2);
    }

    [Fact]
    public void Convert_LeavesAlreadyConvertedAndUnrelatedCallsAlone()
    {
        const string source = """
            a = API.Gumps.CreateGump()
            b = myAPI.CreateGump()
            c = self.API.CreateGump()
            d = API.CreateGumpSomething()
            """;

        ObsoleteGumpApiConverter.HasObsoleteCalls(source).Should().BeFalse();
        ObsoleteGumpApiConverter.Convert(source).Should().Be(source);
    }

    [Fact]
    public void Convert_PreservesLongestMethodNameAndWhitespace()
    {
        const string source = "a = API.CreateGumpSimpleProgressBar(1, 2); b = API . CreateGumpLabel(\"x\")";

        ObsoleteGumpApiConverter.Convert(source).Should()
            .Be("a = API.Gumps.CreateGumpSimpleProgressBar(1, 2); b = API.Gumps.CreateGumpLabel(\"x\")");
    }
}
