#nullable enable

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Skua.Core.Interfaces;
using Skua.Core.Models;

namespace HeadlessSkua;

/// <summary>
/// Resolves VibeSkua's saved per-account script-option profiles without depending on the Avalonia application.
/// The Manager remains responsible for editing the shared profiles file.
/// </summary>
public sealed class HeadlessScriptOptionProfileResolver : IScriptOptionProfileResolver
{
    private const string ProfilesFileName = "script_option_profiles.json";
    private const string ProfileStoragePrefix = "Profile_";
    private const string NoLegacyOwner = string.Empty;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly ConcurrentDictionary<string, string> LegacyOwners = new(StringComparer.OrdinalIgnoreCase);

    private readonly IFlashUtil _flash;

    /// <summary>
    /// Creates a resolver that reads the current account from the headless game session.
    /// </summary>
    /// <param name="flash">The active protocol-backed Flash compatibility adapter.</param>
    public HeadlessScriptOptionProfileResolver(IFlashUtil flash)
    {
        _flash = flash;
    }

    /// <inheritdoc />
    public string? CurrentAccount
    {
        get
        {
            string? account = _flash.GetGameObject<string>("loginInfo.strUsername");
            if (string.IsNullOrWhiteSpace(account))
                account = _flash.GetGameObject<string>("world.myAvatar.objData.strUsername");

            return string.IsNullOrWhiteSpace(account) ? null : account.Trim();
        }
    }

    /// <inheritdoc />
    public string? GetStorage(string scriptPath)
    {
        string? account = CurrentAccount;
        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(scriptPath))
            return null;

        if (!TryRead(out ProfileData data))
            return null;

        string scriptKey = GetScriptKey(scriptPath);
        if (!TryGetSelection(data, account, scriptKey, out string? storage) || string.IsNullOrWhiteSpace(storage))
            return null;

        return FindProfiles(data, scriptKey)?.Any(profile =>
            profile.Storage.Equals(storage, StringComparison.OrdinalIgnoreCase)) == true
            ? storage
            : null;
    }

    /// <inheritdoc />
    public string GetName(string scriptPath, string storage)
    {
        if (string.IsNullOrWhiteSpace(scriptPath) || string.IsNullOrWhiteSpace(storage)
            || !TryRead(out ProfileData data))
            return storage;

        Profile? profile = FindProfiles(data, GetScriptKey(scriptPath))?.FirstOrDefault(item =>
            item.Storage.Equals(storage, StringComparison.OrdinalIgnoreCase));

        return string.IsNullOrWhiteSpace(profile?.Name) ? storage : profile.Name;
    }

    /// <inheritdoc />
    public bool? CanUse(string scriptPath, string storage)
    {
        if (string.IsNullOrWhiteSpace(storage) || !IsProfileStorage(storage))
            return true;

        if (!IsValidStorage(storage))
            return false;

        if (!TryRead(out ProfileData data))
            return null;

        return !string.IsNullOrWhiteSpace(scriptPath)
            && FindProfiles(data, GetScriptKey(scriptPath))?.Any(profile =>
                profile.Storage.Equals(storage, StringComparison.OrdinalIgnoreCase)) == true;
    }

    /// <summary>
    /// Builds the same script key used by VibeSkua's profile store.
    /// Scripts inside the shared Scripts folder use a relative path; external scripts use their full path.
    /// </summary>
    /// <param name="scriptPath">The path to the script.</param>
    /// <returns>The profile-store key for the script.</returns>
    internal static string GetScriptKey(string scriptPath)
    {
        if (string.IsNullOrWhiteSpace(scriptPath))
            return string.Empty;

        string fullPath = Path.GetFullPath(scriptPath);
        string scriptsRoot = Path.GetFullPath(ClientFileSources.SkuaScriptsDIR);
        string relativePath = Path.GetRelativePath(scriptsRoot, fullPath);

        bool insideScripts = !Path.IsPathRooted(relativePath)
            && !string.Equals(relativePath, "..", StringComparison.Ordinal)
            && !relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

        return (insideScripts ? relativePath : fullPath).Replace('\\', '/');
    }

    /// <summary>
    /// Reads the shared profile file. A missing file is a readable empty profile set; malformed or inaccessible
    /// files return false so callers can distinguish an unknown profile from a deleted one.
    /// </summary>
    /// <param name="data">The normalized profile data.</param>
    /// <returns>True when the file could be read, including when it does not exist.</returns>
    private static bool TryRead(out ProfileData data)
    {
        string filePath = Path.Combine(ClientFileSources.SkuaOptionsDIR, ProfilesFileName);

        try
        {
            if (!File.Exists(filePath))
            {
                data = new ProfileData();
                return true;
            }

            using FileStream stream = new(filePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            ProfileData? loaded = JsonSerializer.Deserialize<ProfileData>(stream, JsonOptions);
            data = loaded is null ? new ProfileData() : Normalize(loaded);
            return true;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.WriteLine($"[ScriptOptionProfiles] Could not read {filePath}: {exception.Message}");
            data = new ProfileData();
            return false;
        }
    }

    /// <summary>
    /// Restores case-insensitive keys and ignores invalid option-storage names, matching the Manager's reader.
    /// </summary>
    /// <param name="loaded">The deserialized profile data.</param>
    /// <returns>A normalized profile-data snapshot.</returns>
    private static ProfileData Normalize(ProfileData loaded)
    {
        ProfileData normalized = new();

        foreach (KeyValuePair<string, List<Profile>?> entry in loaded.Scripts ?? new())
        {
            if (string.IsNullOrWhiteSpace(entry.Key))
                continue;

            List<Profile> profiles = new();
            foreach (Profile? profile in entry.Value ?? new())
            {
                if (profile is null || !IsValidStorage(profile.Storage))
                    continue;

                if (profiles.Any(existing => existing.Storage.Equals(profile.Storage, StringComparison.OrdinalIgnoreCase)))
                    continue;

                if (string.IsNullOrWhiteSpace(profile.Name))
                    profile.Name = profile.Storage;

                profiles.Add(profile);
            }

            normalized.Scripts[entry.Key] = profiles;
        }

        foreach (KeyValuePair<string, string?> entry in loaded.Selections ?? new())
            if (!string.IsNullOrWhiteSpace(entry.Value))
                normalized.Selections[entry.Key] = entry.Value;

        return normalized;
    }

    /// <summary>
    /// Finds profiles by the current script key, including an unambiguous legacy file-name-only key.
    /// </summary>
    /// <param name="data">The profile data snapshot.</param>
    /// <param name="scriptKey">The current script key.</param>
    /// <returns>The profiles for the script, or null when none are registered.</returns>
    private static List<Profile>? FindProfiles(ProfileData data, string scriptKey)
    {
        if (data.Scripts.TryGetValue(scriptKey, out List<Profile>? profiles))
            return profiles;

        return LegacyKeyFor(scriptKey) is { } legacyKey && data.Scripts.TryGetValue(legacyKey, out profiles)
            ? profiles
            : null;
    }

    /// <summary>
    /// Finds an account's selection using the same SHA-256 account key as VibeSkua.
    /// </summary>
    /// <param name="data">The profile data snapshot.</param>
    /// <param name="account">The current account name.</param>
    /// <param name="scriptKey">The current script key.</param>
    /// <param name="storage">The selected storage, when present.</param>
    /// <returns>True when the selection key exists.</returns>
    private static bool TryGetSelection(ProfileData data, string account, string scriptKey, out string? storage)
    {
        if (data.Selections.TryGetValue(SelectionKey(account, scriptKey), out storage))
            return true;

        string? legacyKey = LegacyKeyFor(scriptKey);
        return legacyKey is not null && data.Selections.TryGetValue(SelectionKey(account, legacyKey), out storage);
    }

    /// <summary>
    /// Creates VibeSkua's privacy-preserving account/script selection key.
    /// </summary>
    private static string SelectionKey(string account, string scriptKey)
    {
        string normalizedAccount = account.Trim().ToUpperInvariant();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalizedAccount));
        return $"{Convert.ToHexString(hash)[..16]}|{scriptKey}";
    }

    /// <summary>
    /// Resolves legacy file-name-only profile keys only when exactly one script owns that file name.
    /// </summary>
    /// <param name="scriptKey">The current script key.</param>
    /// <returns>The legacy key when this script is its unique owner; otherwise null.</returns>
    private static string? LegacyKeyFor(string scriptKey)
    {
        string fileName = Path.GetFileName(scriptKey);
        if (fileName.Length == 0 || string.Equals(fileName, scriptKey, StringComparison.OrdinalIgnoreCase))
            return null;

        string owner = LegacyOwners.GetOrAdd(fileName, FindLegacyOwner);
        return string.Equals(owner, scriptKey, StringComparison.OrdinalIgnoreCase) ? fileName : null;
    }

    /// <summary>
    /// Finds the sole script with a given file name below the shared Scripts folder.
    /// </summary>
    private static string FindLegacyOwner(string fileName)
    {
        try
        {
            string scriptsRoot = ClientFileSources.SkuaScriptsDIR;
            if (!Directory.Exists(scriptsRoot))
                return NoLegacyOwner;

            string[] matches = Directory.EnumerateFiles(scriptsRoot, "*", SearchOption.AllDirectories)
                .Where(path => string.Equals(Path.GetFileName(path), fileName, StringComparison.OrdinalIgnoreCase))
                .Take(2)
                .ToArray();

            return matches.Length == 1 ? GetScriptKey(matches[0]) : NoLegacyOwner;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"[ScriptOptionProfiles] Could not find the owner of {fileName}: {exception.Message}");
            return NoLegacyOwner;
        }
    }

    /// <summary>
    /// Checks that a profile storage resolves to a file directly inside the shared options directory.
    /// </summary>
    private static bool IsValidStorage(string? storage)
    {
        if (string.IsNullOrWhiteSpace(storage)
            || storage.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || storage.Trim('.', ' ').Length == 0)
            return false;

        try
        {
            string optionsRoot = Path.GetFullPath(ClientFileSources.SkuaOptionsDIR);
            string optionsFile = Path.GetFullPath(Path.Combine(optionsRoot, $"{storage}.cfg"));
            return string.Equals(Path.GetDirectoryName(optionsFile), optionsRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool IsProfileStorage(string storage) =>
        storage.StartsWith(ProfileStoragePrefix, StringComparison.OrdinalIgnoreCase);

    private sealed class ProfileData
    {
        public ProfileData() { }

        public Dictionary<string, List<Profile>?> Scripts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string?> Selections { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class Profile
    {
        public Profile() { }

        public string Name { get; set; } = string.Empty;
        public string Storage { get; set; } = string.Empty;
    }
}
