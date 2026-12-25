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

        ProfileSessionLockOutcome outcome = ProfileSessionLock.TryAcquire(ProfilePath, out ProfileSessionLock? first);
        outcome.Should().Be(ProfileSessionLockOutcome.Acquired);
        first.Should().NotBeNull();

        try
        {
            ProfileSessionLock.IsLocked(ProfilePath).Should().BeTrue();

            ProfileSessionLockOutcome second = ProfileSessionLock.TryAcquire(
                ProfilePath,
                out ProfileSessionLock? contended
            );
            second.Should().Be(ProfileSessionLockOutcome.InUse);
            contended.Should().BeNull();
        }
        finally
        {
            first!.Dispose();
        }

        ProfileSessionLock.IsLocked(ProfilePath).Should().BeFalse();

        ProfileSessionLock.TryAcquire(ProfilePath, out ProfileSessionLock? reacquired)
            .Should().Be(ProfileSessionLockOutcome.Acquired);
        reacquired!.Dispose();
    }

    [Fact]
    public void A_Leftover_Lock_File_Without_A_Live_Owner_Does_Not_Lock()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(ProfileSessionLock.GetLockPath(ProfilePath), string.Empty);

        ProfileSessionLock.IsLocked(ProfilePath).Should().BeFalse();
    }

    [Fact]
    public void Lock_Open_Failure_Is_Reported_As_Failed_Not_In_Use()
    {
        string notADirectory = Path.Combine(_directory, "blocked");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(notADirectory, "not a folder");
        string impossibleProfile = Path.Combine(notADirectory, "profile.json");

        ProfileSessionLockOutcome outcome = ProfileSessionLock.TryAcquire(
            impossibleProfile,
            out ProfileSessionLock? ownership
        );

        outcome.Should().Be(ProfileSessionLockOutcome.Failed);
        ownership.Should().BeNull();
    }

    [Fact]
    public void Acquire_Times_Out_As_InUse_While_Another_Owner_Holds_The_Profile()
    {
        Directory.CreateDirectory(_directory);
        ProfileSessionLock.TryAcquire(ProfilePath, out ProfileSessionLock? held)
            .Should().Be(ProfileSessionLockOutcome.Acquired);

        try
        {
            ProfileSessionLockOutcome outcome = ProfileSessionLock.Acquire(
                ProfilePath,
                TimeSpan.FromMilliseconds(50),
                out ProfileSessionLock? ownership
            );

            outcome.Should().Be(ProfileSessionLockOutcome.InUse);
            ownership.Should().BeNull();
        }
        finally
        {
            held!.Dispose();
        }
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
