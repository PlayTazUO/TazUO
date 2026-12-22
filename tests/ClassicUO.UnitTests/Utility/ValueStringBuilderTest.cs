using System;
using ClassicUO.Utility;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Utility
{
    public class ValueStringBuilderTest
    {
        private static string ReplaceAll(string source, string oldValue, string newValue)
        {
            var builder = new ValueStringBuilder(source.AsSpan());
            builder.Replace(oldValue.AsSpan(), newValue.AsSpan());

            return builder.ToString();
        }

        [Fact]
        public void Replace_SameLength_ReplacesAtMatchIndex()
        {
            ReplaceAll("abc {x} def", "{x}", "XYZ").Should().Be("abc XYZ def");
        }

        [Fact]
        public void Replace_Longer_InsertsAtMatchIndex()
        {
            ReplaceAll("a {x} b", "{x}", "VALUE").Should().Be("a VALUE b");
        }

        [Fact]
        public void Replace_Shorter_RemovesAtMatchIndex()
        {
            ReplaceAll("a {value} b", "{value}", "X").Should().Be("a X b");
        }

        [Fact]
        public void Replace_NoMatch_LeavesSourceUnchanged()
        {
            ReplaceAll("no placeholders here", "{x}", "XYZ").Should().Be("no placeholders here");
        }

        [Fact]
        public void Replace_SequentialPowerAndSpell_ProducesExpectedDisplayText()
        {
            // Mirrors the spell display format "{power} [{spell}]", where replacing
            // a same-length spell name must not overwrite the start of the buffer.
            var builder = new ValueStringBuilder("{power} [{spell}]".AsSpan());
            builder.Replace("{power}".AsSpan(), "Corp Por Ylem".AsSpan());
            builder.Replace("{spell}".AsSpan(), "Bombard".AsSpan());

            builder.ToString().Should().Be("Corp Por Ylem [Bombard]");
        }
    }
}
