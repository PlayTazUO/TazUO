#nullable enable

using System;
using System.IO;
using ClassicUO.Configuration;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Configuration;

/// <summary>
/// Covers the per-profile ownership hold used to keep another client from patching a loaded profile.
/// </summary>
public class ProfileSessionLockTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        $"profile-session-lock-tests-{Guid.NewGuid():N}"
    );

    private string ProfilePath => Path.Combine(_directory, "profile.json");

    [Fact]
    public void A_Profile_Can_Be_Owned_Once_And_Is_Released_On_Dispose()
    {
        Directory.CreateDirectory(_directory);

        using (ProfileSessionLock? first = ProfileSessionLock.TryAcquire(ProfilePath))
        {
            first.Should().NotBeNull();
            ProfileSessionLock.IsLocked(ProfilePath).Should().BeTrue();

            using ProfileSessionLock? second = ProfileSessionLock.TryAcquire(ProfilePath);
            second.Should().BeNull();
        }

        ProfileSessionLock.IsLocked(ProfilePath).Should().BeFalse();

        using ProfileSessionLock? reacquired = ProfileSessionLock.TryAcquire(ProfilePath);
        reacquired.Should().NotBeNull();
    }

    [Fact]
    public void A_Leftover_Lock_File_Without_A_Live_Owner_Does_Not_Lock()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(ProfileSessionLock.GetLockPath(ProfilePath), string.Empty);

        ProfileSessionLock.IsLocked(ProfilePath).Should().BeFalse();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // Best-effort cleanup for test isolation.
        }
    }
}
