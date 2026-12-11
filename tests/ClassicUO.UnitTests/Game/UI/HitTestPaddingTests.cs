using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.UI.Controls;
using FluentAssertions;
using Microsoft.Xna.Framework;
using Xunit;

namespace ClassicUO.UnitTests.Game.UI;

public class HitTestPaddingTests
{
    private sealed class PaddedControl : Control
    {
        public PaddedControl(Rectangle bounds, byte padding)
        {
            X = bounds.X;
            Y = bounds.Y;
            Width = bounds.Width;
            Height = bounds.Height;
            HitTestPadding = padding;
        }
    }

    [Theory]
    [InlineData(10, 20)]
    [InlineData(9, 20)]
    [InlineData(54, 20)]
    [InlineData(10, 64)]
    [InlineData(31, 41)]
    public void BoundsContainCursor_WithoutPadding_MatchesRectangleContains(int x, int y)
    {
        var bounds = new Rectangle(10, 20, 44, 44);
        var control = new PaddedControl(bounds, 0);

        control.BoundsContainCursor(x, y).Should().Be(bounds.Contains(x, y));
    }

    [Fact]
    public void BoundsContainCursor_GrowsTheRectOnEverySide()
    {
        var control = new PaddedControl(new Rectangle(10, 20, 44, 44), 3);

        control.BoundsContainCursor(7, 40).Should().BeTrue();
        control.BoundsContainCursor(6, 40).Should().BeFalse();

        control.BoundsContainCursor(56, 40).Should().BeTrue();
        control.BoundsContainCursor(57, 40).Should().BeFalse();

        control.BoundsContainCursor(30, 17).Should().BeTrue();
        control.BoundsContainCursor(30, 16).Should().BeFalse();

        control.BoundsContainCursor(30, 66).Should().BeTrue();
        control.BoundsContainCursor(30, 67).Should().BeFalse();
    }

    [Theory]
    [InlineData(5, 5, true)]
    [InlineData(4, 5, false)]
    [InlineData(5, 4, false)]
    [InlineData(14, 14, true)]
    [InlineData(15, 14, false)]
    public void IsPointInPaddedBounds_WithoutPadding_MatchesRectangleContains(int x, int y, bool expected)
    {
        var bounds = new Rectangle(5, 5, 10, 10);

        SelectedObject.IsPointInPaddedBounds(bounds, x, y, 0).Should().Be(expected);
        SelectedObject.IsPointInPaddedBounds(bounds, x, y, 0).Should().Be(bounds.Contains(x, y));
    }

    [Fact]
    public void IsPointInPaddedBounds_GrowsTheRectOnEverySide()
    {
        var bounds = new Rectangle(5, 5, 10, 10);

        SelectedObject.IsPointInPaddedBounds(bounds, 3, 10, 2).Should().BeTrue();
        SelectedObject.IsPointInPaddedBounds(bounds, 2, 10, 2).Should().BeFalse();

        SelectedObject.IsPointInPaddedBounds(bounds, 16, 10, 2).Should().BeTrue();
        SelectedObject.IsPointInPaddedBounds(bounds, 17, 10, 2).Should().BeFalse();

        SelectedObject.IsPointInPaddedBounds(bounds, 10, 3, 2).Should().BeTrue();
        SelectedObject.IsPointInPaddedBounds(bounds, 10, 2, 2).Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(50, 50)]
    [InlineData(Profile.MaxItemClickPadding, Profile.MaxItemClickPadding)]
    [InlineData(Profile.MaxItemClickPadding + 1, Profile.MaxItemClickPadding)]
    [InlineData(int.MaxValue, Profile.MaxItemClickPadding)]
    [InlineData(-1, 0)]
    [InlineData(int.MinValue, 0)]
    public void ItemClickPadding_IsClampedToWhatTheHitTestsCanHold(int assigned, int expected)
    {
        var profile = new Profile
        {
            ItemClickPaddingContainers = assigned,
            ItemClickPaddingGround = assigned
        };

        profile.ItemClickPaddingContainers.Should().Be(expected);
        profile.ItemClickPaddingGround.Should().Be(expected);
    }

    [Fact]
    public void ItemClickPadding_StaysWithinAByte()
    {
        Profile.MaxItemClickPadding.Should().BeLessThanOrEqualTo(byte.MaxValue);
    }
}
