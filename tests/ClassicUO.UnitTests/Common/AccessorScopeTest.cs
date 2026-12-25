using ClassicUO.Common;
using ClassicUO.Configuration;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Common
{
    public class AccessorScopeTest
    {
        [Fact]
        public void Expression_Accessor_Detects_Global_From_ProfileManager()
        {
            var accessor = new Accessor<bool>(() => ProfileManager.GlobalSettings.AutoCloseDoors);

            accessor.Scope.Should().Be(SettingsScope.Global);
        }

        [Fact]
        public void Expression_Accessor_Detects_Global_From_Settings()
        {
            var accessor = new Accessor<bool>(() => Settings.GlobalSettings.AutoLogin);

            accessor.Scope.Should().Be(SettingsScope.Global);
        }

        [Fact]
        public void Expression_Accessor_Detects_Server()
        {
            var accessor = new Accessor<ushort>(() => ProfileManager.ServerSettings.TurnDelay);

            accessor.Scope.Should().Be(SettingsScope.Server);
        }

        [Fact]
        public void Expression_Accessor_Detects_Account()
        {
            var accessor = new Accessor<int>(() => ProfileManager.AccountSettings.BandageAgentDistance);

            accessor.Scope.Should().Be(SettingsScope.Account);
        }

        [Fact]
        public void Expression_Accessor_Leaves_Custom_Bindings_Unscoped()
        {
            bool value = false;
            var accessor = new Accessor<bool>(() => value);

            accessor.Scope.Should().BeNull();
        }

        [Fact]
        public void Lambda_Accessor_Keeps_Explicit_Scope()
        {
            var accessor = new Accessor<bool>(() => false, _ => { }, SettingsScope.Server);

            accessor.Scope.Should().Be(SettingsScope.Server);
            accessor.Member.Should().BeNull();
        }

        [Fact]
        public void Expression_Accessor_Exposes_Bound_Member()
        {
            var profile = new Profile();
            var accessor = new Accessor<bool>(() => profile.AlwaysRun);

            accessor.Member.Should().Be(typeof(Profile).GetProperty(nameof(Profile.AlwaysRun)));
        }
    }
}
