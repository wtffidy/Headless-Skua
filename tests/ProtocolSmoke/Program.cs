using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HeadlessSkua;
using HeadlessSkua.Protocol;
using Skua.Core.Models;
using Newtonsoft.Json.Linq;
using Skua.Core.Interfaces;
using Skua.Core.Models.Items;

namespace HeadlessSkua.ProtocolSmoke;

internal static class Program
{
    /// <summary>
    /// Verifies the protocol adapter methods introduced or used by VibeSkua 2.1.7 without a live AQW connection.
    /// </summary>
    /// <returns>A zero exit code when the adapter contracts pass.</returns>
    private static async Task<int> Main()
    {
        string dataRoot = Path.Combine(Path.GetTempPath(), $"HeadlessSkuaProfileSmoke_{Guid.NewGuid():N}");
        Environment.SetEnvironmentVariable(ClientFileSources.DataDirVariable, dataRoot);

        Directory.CreateDirectory(ClientFileSources.SkuaScriptsDIR);
        Directory.CreateDirectory(ClientFileSources.SkuaOptionsDIR);
        string scriptPath = Path.Combine(ClientFileSources.SkuaScriptsDIR, "ProfileSmoke.cs");
        File.WriteAllText(scriptPath, "// profile smoke test");

        await using AqwProtocolSession session = new();
        using VirtualFlashUtil flash = new(session);
        IFlashUtil flashInterface = flash;
        session.State.Username = "SmokeAccount";

        HeadlessScriptOptionProfileResolver profileResolver = new(flash);
        string scriptKey = Path.GetFileName(scriptPath);
        string storage = "Profile_ProfileSmoke_12345678";
        string accountHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("SMOKEACCOUNT")))[..16];
        string selectionKey = $"{accountHash}|{scriptKey}";
        string profilesPath = Path.Combine(ClientFileSources.SkuaOptionsDIR, "script_option_profiles.json");
        string profilesJson = JsonSerializer.Serialize(new
        {
            Scripts = new Dictionary<string, object[]>
            {
                [scriptKey] = new object[]
                {
                    new { Name = "Farm profile", Storage = storage }
                }
            },
            Selections = new Dictionary<string, string>
            {
                [selectionKey] = storage
            }
        });
        File.WriteAllText(profilesPath, profilesJson);

        if (profileResolver.CurrentAccount != "SmokeAccount"
            || profileResolver.GetStorage(scriptPath) != storage
            || profileResolver.GetName(scriptPath, storage) != "Farm profile"
            || profileResolver.CanUse(scriptPath, storage) != true)
            throw new InvalidOperationException("The headless resolver did not load the account's saved script profile.");

        File.WriteAllText(profilesPath, "{\"Scripts\":{},\"Selections\":{}}");
        if (profileResolver.GetStorage(scriptPath) is not null || profileResolver.CanUse(scriptPath, storage) != false)
            throw new InvalidOperationException("The headless resolver did not reject a profile that no longer exists.");

        JArray? values = flashInterface.GetGameObjects("world.strMapName", "world.myAvatar.objData.intHP");
        if (values is null || values.Count != 2
            || values[0]?.Value<string>() != "battleon"
            || values[1]?.Value<int>() != 1000)
            throw new InvalidOperationException("IFlashUtil.GetGameObjects did not preserve ordered path values.");

        string? firstSnapshot = flash.Call("getListIfChanged", "world.myAvatar.items", "items", string.Empty);
        int separator = firstSnapshot?.IndexOf('|') ?? -1;
        if (separator <= 0)
            throw new InvalidOperationException("The initial getListIfChanged call did not return a stamped snapshot.");

        string stamp = firstSnapshot![..separator];
        string? unchangedSnapshot = flash.Call("getListIfChanged", "world.myAvatar.items", "items", stamp);
        if (unchangedSnapshot != "=")
            throw new InvalidOperationException("An unchanged list did not return the expected cache marker.");

        session.State.Inventory.Add(new InventoryItem
        {
            ID = 314,
            Name = "Protocol Smoke Item",
            Quantity = 1
        });

        string? changedSnapshot = flash.Call("getListIfChanged", "world.myAvatar.items", "items", stamp);
        int changedSeparator = changedSnapshot?.IndexOf('|') ?? -1;
        if (changedSeparator <= 0 || changedSnapshot == "=")
            throw new InvalidOperationException("A changed list did not return a fresh stamped snapshot.");

        JArray changedItems = JArray.Parse(changedSnapshot![(changedSeparator + 1)..]);
        if (changedItems.Count != 1 || changedItems[0]?["ItemID"]?.Value<int>() != 314)
            throw new InvalidOperationException("The changed list snapshot did not contain the updated item.");

        Console.WriteLine("VibeSkua 2.1.7 protocol and account-profile smoke tests passed.");
        return 0;
    }
}
