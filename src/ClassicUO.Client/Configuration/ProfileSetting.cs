#nullable enable

using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace ClassicUO.Configuration;

/// <summary>
/// Resolves one <see cref="Profile"/> member through the source-generated
/// <see cref="ProfileJsonContext"/> metadata, keeping the on-disk name and value encoding authoritative.
/// </summary>
internal sealed class ProfileSetting
{
    private static readonly ConcurrentDictionary<MemberInfo, ProfileSetting?> Cache = new();

    private readonly JsonPropertyInfo _property;

    /// <summary>The bound CLR member on <see cref="Profile"/>.</summary>
    public MemberInfo Member { get; }

    /// <summary>The JSON property name emitted by <see cref="ProfileJsonContext"/>.</summary>
    public string JsonPropertyName => _property.Name;

    /// <summary>The CLR type of the setting's value.</summary>
    public Type ValueType => _property.PropertyType;

    private ProfileSetting(MemberInfo member, JsonPropertyInfo property)
    {
        Member = member;
        _property = property;
    }

    /// <summary>
    /// Returns the profile setting descriptor for <paramref name="member"/>, or <see langword="null"/>
    /// when the member is absent, ignored by serialization, or not part of the profile document.
    /// </summary>
    /// <param name="member">The member exposed by an expression-bound accessor.</param>
    /// <returns>The descriptor, or <see langword="null"/> when the member has no serialized JSON property.</returns>
    public static ProfileSetting? TryCreate(MemberInfo? member)
    {
        if (member == null)
            return null;

        return Cache.GetOrAdd(member, static candidate => Find(candidate));
    }

    /// <summary>
    /// Serializes <paramref name="value"/> through the profile's JSON metadata, so property converters,
    /// enums, naming policy, and null handling match a normal profile save.
    /// </summary>
    /// <param name="value">The value to serialize.</param>
    /// <returns>A detached JSON node for the property value.</returns>
    public JsonNode? SerializeValue(object? value)
    {
        JsonSerializerOptions options = ProfileJsonContext.DefaultToUse.Options;

        if (_property.CustomConverter is { } converter)
        {
            options = new JsonSerializerOptions(options);
            options.Converters.Add(converter);
        }

        return JsonSerializer.SerializeToNode(value, _property.PropertyType, options);
    }

    /// <summary>Applies <paramref name="value"/> to <paramref name="profile"/> through the metadata setter.</summary>
    /// <param name="profile">The in-memory profile to update.</param>
    /// <param name="value">The value to apply.</param>
    public void ApplyTo(Profile profile, object? value) => _property.Set!(profile, value);

    private static ProfileSetting? Find(MemberInfo member)
    {
        foreach (JsonPropertyInfo property in ProfileJsonContext.DefaultToUse.Profile.Properties)
        {
            if (!Equals(property.AttributeProvider, member))
                continue;

            // Source-generated metadata still lists [JsonIgnore] properties, but without accessors.
            if (property.IsExtensionData || property.Get == null || property.Set == null)
                return null;

            return new ProfileSetting(member, property);
        }

        return null;
    }
}
