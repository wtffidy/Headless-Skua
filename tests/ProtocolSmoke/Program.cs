using HeadlessSkua.Protocol;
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
        await using AqwProtocolSession session = new();
        using VirtualFlashUtil flash = new(session);
        IFlashUtil flashInterface = flash;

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

        Console.WriteLine("VibeSkua 2.1.7 protocol adapter smoke test passed.");
        return 0;
    }
}
