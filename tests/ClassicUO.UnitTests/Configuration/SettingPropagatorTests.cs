#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClassicUO.Common;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.UI.Gumps;
using FluentAssertions;
using Microsoft.Xna.Framework;
using Xunit;

namespace ClassicUO.UnitTests.Configuration;

/// <summary>
/// Covers targeted propagation of one profile setting into other characters' profile.json files and
/// the default template.
/// </summary>
public class SettingPropagatorTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"setting-propagator-tests-{Guid.NewGuid():N}"
    );

    private static ProfileSetting Setting(string propertyName) =>
        ProfileSetting.TryCreate(typeof(Profile).GetProperty(propertyName))!;

    [Fact]
    public void Expression_Accessor_Descriptor_Resolves_Json_Name_From_Profile_Metadata()
    {
        var profile = new Profile();
        var accessor = new Accessor<bool>(() => profile.AlwaysRun);

        ProfileSetting? setting = ProfileSetting.TryCreate(accessor.Member);

        setting.Should().NotBeNull();
        setting!.JsonPropertyName.Should().Be("always_run");
    }

    [Fact]
    public void Ignored_Profile_Member_Has_No_Setting_Descriptor()
    {
        MemberInfo? username = typeof(Profile).GetProperty(nameof(Profile.Username));

        ProfileSetting.TryCreate(username).Should().BeNull();
    }

    [Fact]
    public void Serialization_Uses_Property_Converter_And_Enum_Metadata()
    {
        ProfileSetting bounds = Setting(nameof(Profile.WindowClientBounds));
        JsonNode? pointNode = bounds.SerializeValue(new Point(12, 34));

        pointNode!["X"]!.GetValue<int>().Should().Be(12);
        pointNode["Y"]!.GetValue<int>().Should().Be(34);

        ProfileSetting style = Setting(nameof(Profile.StatusGumpStyle));
        JsonNode? enumNode = style.SerializeValue(StatusGumpStyle.ModernHorizontal);

        enumNode!.GetValue<int>().Should().Be((int)StatusGumpStyle.ModernHorizontal);
    }

    [Fact]
    public void Account_Target_Updates_Only_Other_Characters_On_The_Current_Account_And_Server()
    {
        var workspace = new Workspace(_root);
        workspace.AddCharacter("acctA", "server1", "char2", true);
        workspace.AddCharacter("acctA", "server1", "empty", null);
        workspace.AddCharacter("acctA", "server2", "char3", true);
        workspace.AddCharacter("acctB", "server1", "char4", true);
        workspace.AddCharacter("acctB", "server2", "char5", true);

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.Account
        );

        result.Applied.Should().Be(1);
        result.SkippedMissing.Should().Be(1);
        workspace.ReadBool("acctA", "server1", "current", "always_run").Should().BeTrue();
        workspace.ReadBool("acctA", "server1", "char2", "always_run").Should().BeFalse();
        workspace.ReadBool("acctA", "server2", "char3", "always_run").Should().BeTrue();
        workspace.ReadBool("acctB", "server1", "char4", "always_run").Should().BeTrue();
        workspace.ReadBool("acctB", "server2", "char5", "always_run").Should().BeTrue();
        File.Exists(Path.Combine(_root, "acctA", "server1", "empty", "profile.json")).Should().BeFalse();
    }

    [Fact]
    public void Server_Target_Updates_Every_Account_On_The_Current_Server()
    {
        var workspace = new Workspace(_root);
        workspace.AddCharacter("acctA", "server1", "char2", true);
        workspace.AddCharacter("acctA", "server2", "char3", true);
        workspace.AddCharacter("acctB", "server1", "char4", true);
        workspace.AddCharacter("acctB", "server2", "char5", true);

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.Server
        );

        result.Applied.Should().Be(2);
        workspace.ReadBool("acctA", "server1", "char2", "always_run").Should().BeFalse();
        workspace.ReadBool("acctA", "server2", "char3", "always_run").Should().BeTrue();
        workspace.ReadBool("acctB", "server1", "char4", "always_run").Should().BeFalse();
        workspace.ReadBool("acctB", "server2", "char5", "always_run").Should().BeTrue();
    }

    [Fact]
    public void All_Target_Updates_Every_Other_Character_And_Skips_Folders_Without_A_Profile()
    {
        var workspace = new Workspace(_root);
        workspace.AddCharacter("acctA", "server1", "char2", true);
        workspace.AddCharacter("acctA", "server1", "empty", null);
        workspace.AddCharacter("acctA", "server2", "char3", true);
        workspace.AddCharacter("acctB", "server1", "char4", true);
        workspace.AddCharacter("acctB", "server2", "char5", true);

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.All
        );

        result.Applied.Should().Be(4);
        result.SkippedMissing.Should().Be(1);
        workspace.ReadBool("acctA", "server1", "current", "always_run").Should().BeTrue();
        workspace.ReadBool("acctA", "server1", "char2", "always_run").Should().BeFalse();
        workspace.ReadBool("acctA", "server2", "char3", "always_run").Should().BeFalse();
        workspace.ReadBool("acctB", "server1", "char4", "always_run").Should().BeFalse();
        workspace.ReadBool("acctB", "server2", "char5", "always_run").Should().BeFalse();
        File.Exists(Path.Combine(_root, "acctA", "server1", "empty", "profile.json")).Should().BeFalse();
    }

    [Fact]
    public void Patching_One_Property_Preserves_Other_And_Unknown_Fields()
    {
        var workspace = new Workspace(_root);
        string target = workspace.CreateFolder("acctA", "server1", "char2");
        File.WriteAllText(
            Path.Combine(target, "profile.json"),
            """{"always_run":true,"speech_delay":42,"options_font":"Roboto-Regular","unknown_future":{"keep":[1,2]},"another_unknown":"x"}"""
        );

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.Account
        );

        result.Applied.Should().Be(1);
        JsonObject document = JsonNode.Parse(File.ReadAllText(Path.Combine(target, "profile.json")))!.AsObject();
        document["always_run"]!.GetValue<bool>().Should().BeFalse();
        document["speech_delay"]!.GetValue<int>().Should().Be(42);
        document["options_font"]!.GetValue<string>().Should().Be("Roboto-Regular");
        document["unknown_future"]!["keep"]!.AsArray().Select(node => node!.GetValue<int>())
            .Should().Equal(1, 2);
        document["another_unknown"]!.GetValue<string>().Should().Be("x");
    }

    [Fact]
    public void Point_Property_Uses_Its_Profile_Converter_When_Patching()
    {
        var workspace = new Workspace(_root);
        string target = workspace.CreateFolder("acctA", "server1", "char2");
        File.WriteAllText(
            Path.Combine(target, "profile.json"),
            """{"window_client_bounds":{"X":1,"Y":2},"unknown":true}"""
        );

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.WindowClientBounds)),
            new Point(320, 240),
            ProfileApplyTarget.Account
        );

        result.Applied.Should().Be(1);
        JsonObject document = JsonNode.Parse(File.ReadAllText(Path.Combine(target, "profile.json")))!.AsObject();
        document["window_client_bounds"]!["X"]!.GetValue<int>().Should().Be(320);
        document["window_client_bounds"]!["Y"]!.GetValue<int>().Should().Be(240);
        document["unknown"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public void Corrupt_Target_Is_Reported_And_Left_Untouched_While_Healthy_Targets_Update()
    {
        const string corrupt = "{ not valid json";
        var workspace = new Workspace(_root);
        string badFolder = workspace.CreateFolder("acctA", "server1", "bad");
        File.WriteAllText(Path.Combine(badFolder, "profile.json"), corrupt);
        workspace.AddCharacter("acctA", "server1", "good", true);

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.Account
        );

        result.Applied.Should().Be(1);
        result.SkippedFailed.Should().Be(1);
        File.ReadAllText(Path.Combine(badFolder, "profile.json")).Should().Be(corrupt);
        Directory.Exists(Path.Combine(badFolder, Constants.BACKUP_FOLDER)).Should().BeFalse();
        workspace.ReadBool("acctA", "server1", "good", "always_run").Should().BeFalse();
    }

    [Fact]
    public void Unbindable_Target_Is_Reported_And_Left_Untouched()
    {
        const string invalid = """{"always_run":true,"speech_delay":"not-a-number","unknown":1}""";
        var workspace = new Workspace(_root);
        string targetFolder = workspace.CreateFolder("acctA", "server1", "badtype");
        string targetPath = Path.Combine(targetFolder, "profile.json");
        File.WriteAllText(targetPath, invalid);

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.Account
        );

        result.Applied.Should().Be(0);
        result.SkippedFailed.Should().Be(1);
        File.ReadAllText(targetPath).Should().Be(invalid);
    }

    [Fact]
    public void Discovery_Failures_Count_Only_For_Scopes_They_Can_Affect()
    {
        var current = new Profile { Username = "acctA", ServerName = "server1" };
        var otherAccount = new ProfileFolderFailure("/profiles/acctB", "acctB", null);
        var otherServer = new ProfileFolderFailure("/profiles/acctA/server2", "acctA", "server2");
        var currentServer = new ProfileFolderFailure("/profiles/acctA/server1", "acctA", "server1");

        ProfileLocations.AffectsAccount(otherAccount, current).Should().BeFalse();
        ProfileLocations.AffectsServer(otherAccount, current).Should().BeTrue();
        ProfileLocations.AffectsAccount(otherServer, current).Should().BeFalse();
        ProfileLocations.AffectsServer(otherServer, current).Should().BeFalse();
        ProfileLocations.AffectsAccount(currentServer, current).Should().BeTrue();
        ProfileLocations.AffectsServer(currentServer, current).Should().BeTrue();
    }

    [Fact]
    public void Locked_Target_Is_Skipped_As_In_Use_And_Left_Untouched()
    {
        var workspace = new Workspace(_root);
        workspace.AddCharacter("acctA", "server1", "char2", true);
        string targetPath = Path.Combine(_root, "acctA", "server1", "char2", "profile.json");

        ProfileSessionLock.TryAcquire(targetPath, out ProfileSessionLock? owned)
            .Should().Be(ProfileSessionLockOutcome.Acquired);
        owned.Should().NotBeNull();

        using (owned)
        {
            PropagationResult blocked = SettingPropagator.Apply(
                workspace.Current,
                _root,
                workspace.CurrentFolder,
                Setting(nameof(Profile.AlwaysRun)),
                false,
                ProfileApplyTarget.Account
            );

            blocked.Applied.Should().Be(0);
            blocked.SkippedInUse.Should().Be(1);
            workspace.ReadBool("acctA", "server1", "char2", "always_run").Should().BeTrue();
        }

        PropagationResult afterRelease = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.Account
        );

        afterRelease.Applied.Should().Be(1);
        workspace.ReadBool("acctA", "server1", "char2", "always_run").Should().BeFalse();
    }

    [Fact]
    public void Missing_Default_Is_Materialized_As_A_Full_Profile()
    {
        var workspace = new Workspace(_root);

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.Default
        );

        result.Applied.Should().Be(1);
        string defaultPath = Path.Combine(_root, "default.json");
        File.Exists(defaultPath).Should().BeTrue();
        string json = File.ReadAllText(defaultPath);
        JsonObject document = JsonNode.Parse(json)!.AsObject();
        document["always_run"]!.GetValue<bool>().Should().BeFalse();
        document["speech_delay"]!.GetValue<int>().Should().Be(100);
        document["window_client_bounds"]!["X"]!.GetValue<int>().Should().Be(600);
    }

    [Fact]
    public void Backup_Loading_Recovers_A_Rotated_Default_Template()
    {
        string defaultPath = Path.Combine(_root, "default.json");
        string backupDir = Path.Combine(_root, Constants.BACKUP_FOLDER);
        Directory.CreateDirectory(backupDir);
        File.WriteAllText(Path.Combine(backupDir, "default.json.1"), """{"always_run":false}""");

        JsonSave<Profile>.TryLoadFromBackups(defaultPath, out Profile? recovered).Should().BeTrue();

        recovered.Should().NotBeNull();
        recovered!.AlwaysRun.Should().BeFalse();
    }



    [Fact]
    public void Missing_Main_Profile_Recovers_Newest_Backup_And_Patches_It()
    {
        var workspace = new Workspace(_root);
        string target = workspace.CreateFolder("acctA", "server1", "char2");
        string backupDir = Path.Combine(target, Constants.BACKUP_FOLDER);
        Directory.CreateDirectory(backupDir);
        File.WriteAllText(
            Path.Combine(backupDir, "profile.json.1"),
            """{"always_run":true,"speech_delay":77,"unknown_keep":"kept"}"""
        );
        File.WriteAllText(Path.Combine(backupDir, "profile.json.2"), """{"always_run":true,"speech_delay":11}""");

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.Account
        );

        result.Applied.Should().Be(1);
        JsonObject document = JsonNode.Parse(File.ReadAllText(Path.Combine(target, "profile.json")))!.AsObject();
        document["always_run"]!.GetValue<bool>().Should().BeFalse();
        document["speech_delay"]!.GetValue<int>().Should().Be(77);
        document["unknown_keep"]!.GetValue<string>().Should().Be("kept");
    }

    [Fact]
    public void Missing_Default_Main_Recovers_Rotated_Template_Before_Creating_A_Fresh_One()
    {
        var workspace = new Workspace(_root);
        string defaultPath = Path.Combine(_root, "default.json");
        string backupDir = Path.Combine(_root, Constants.BACKUP_FOLDER);
        Directory.CreateDirectory(backupDir);
        File.WriteAllText(
            Path.Combine(backupDir, "default.json.1"),
            """{"always_run":true,"speech_delay":42,"future_field":{"keep":true}}"""
        );

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.Default
        );

        result.Applied.Should().Be(1);
        JsonObject document = JsonNode.Parse(File.ReadAllText(defaultPath))!.AsObject();
        document["always_run"]!.GetValue<bool>().Should().BeFalse();
        document["speech_delay"]!.GetValue<int>().Should().Be(42);
        document["future_field"]!["keep"]!.GetValue<bool>().Should().BeTrue();
        document.Count.Should().Be(3);
    }

    [Fact]
    public void Existing_Default_Patches_Only_The_Property_And_Preserves_Unknown_Fields()
    {
        var workspace = new Workspace(_root);
        string defaultPath = Path.Combine(_root, "default.json");
        File.WriteAllText(
            defaultPath,
            """{"always_run":true,"speech_delay":42,"future_field":{"keep":true}}"""
        );

        PropagationResult result = SettingPropagator.Apply(
            workspace.Current,
            _root,
            workspace.CurrentFolder,
            Setting(nameof(Profile.AlwaysRun)),
            false,
            ProfileApplyTarget.Default
        );

        result.Applied.Should().Be(1);
        JsonObject document = JsonNode.Parse(File.ReadAllText(defaultPath))!.AsObject();
        document["always_run"]!.GetValue<bool>().Should().BeFalse();
        document["speech_delay"]!.GetValue<int>().Should().Be(42);
        document["future_field"]!["keep"]!.GetValue<bool>().Should().BeTrue();
        document.Count.Should().Be(3);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Best-effort cleanup for test isolation.
        }
    }

    private sealed class Workspace
    {
        private readonly string _root;

        public Workspace(string root)
        {
            _root = root;
            CurrentFolder = CreateFolder("acctA", "server1", "current");
            File.WriteAllText(Path.Combine(CurrentFolder, "profile.json"), """{"always_run":true}""");
            Current = new Profile
            {
                Username = "acctA",
                ServerName = "server1",
                CharacterName = "current"
            };
        }

        public Profile Current { get; }

        public string CurrentFolder { get; }

        public string CreateFolder(string account, string server, string character)
        {
            string folder = Path.Combine(_root, account, server, character);
            Directory.CreateDirectory(folder);
            return folder;
        }

        public string AddCharacter(string account, string server, string character, bool? alwaysRun)
        {
            string folder = CreateFolder(account, server, character);

            if (alwaysRun is bool value)
                File.WriteAllText(
                    Path.Combine(folder, "profile.json"),
                    $$"""{"always_run":{{(value ? "true" : "false")}}}"""
                );

            return folder;
        }

        public bool ReadBool(string account, string server, string character, string propertyName)
        {
            string path = Path.Combine(_root, account, server, character, "profile.json");
            JsonObject document = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            return document[propertyName]!.GetValue<bool>();
        }
    }
}
