using System.Text.Json;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Modding;

// Narrow compatibility surface for the three build-time LocalExile drop modules.
// Registration is scoped to construction. Sessions use a read-only set of callbacks.
public interface IMod { void Load(IModContext mod); }
public interface IModContext
{
    Manifest Manifest { get; }
    T Settings<T>();
    void Log(string text);
}
public record Manifest(string Id);
public sealed class DropFactors
{
    public double Quantity = 1, Rarity = 1;
}
public static class GameEvents
{
    [ThreadStatic] internal static DropMods? Loading;
    public static class Drops
    {
        public static void Add(string id, Action<DropFactors> handler) => handler(Loading!.Factors);
    }
    public static class GroundItemPreparing
    {
        public static void Add(string id, Func<object?, Item, Item> handler) => Loading!.Identify = handler;
    }
}

public sealed class DropMods
{
    internal readonly DropFactors Factors = new();
    internal Func<object?, Item, Item>? Identify;
    public static readonly DropMods Empty = new();
    private DropMods() { }
    sealed record Context(Manifest Manifest, JsonElement Data) : IModContext
    {
        public T Settings<T>() => Data.Deserialize<T>(JsonSerializerOptions.Web)!;
        public void Log(string text) => Console.WriteLine($"[mods] {text}");
    }

    public static DropMods Load(string path)
    {
        if (!File.Exists(path)) return Empty;
        try { return Parse(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[mods] {ex.Message} — disabled");
            return Empty;
        }
    }

    public static DropMods Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException("Expected a mod settings object.");
        var mods = new DropMods();
        GameEvents.Loading = mods;
        try
        {
            Register("itemquantity", new LocalExile.Mods.ItemQuantity.ItemQuantityMod());
            Register("itemrarity", new LocalExile.Mods.ItemRarity.ItemRarityMod());
            Register("autoidentify", new AutoIdentify());
            return mods;
        }
        finally { GameEvents.Loading = null; }

        void Register(string id, IMod module)
        {
            if (!root.TryGetProperty(id, out var data)) return;
            if (data.ValueKind != JsonValueKind.Object) throw new JsonException(id);
            if (id != "autoidentify" && (!data.TryGetProperty("multiplier", out var n) ||
                n.ValueKind != JsonValueKind.Number || !n.TryGetDouble(out var value) || value is < 1 or > 100))
                throw new JsonException($"Invalid {id} multiplier");
            module.Load(new Context(new(id), data));
        }
    }

    public Poe2DropContext Apply(Poe2DropContext c) => c.Source == Poe2DropSource.Chest ? c : c with
    {
        ItemQuantity = Scale(c.ItemQuantity, Factors.Quantity),
        ItemRarity = Scale(c.ItemRarity, Factors.Rarity)
    };
    static int Scale(int bonus, double factor) => (int)Math.Clamp(Math.Round((100d + bonus) * factor - 100), int.MinValue, int.MaxValue);
    public Item Prepare(Item item) => Identify?.Invoke(null, item) ?? item;
}
