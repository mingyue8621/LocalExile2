using System.Text.Json;
using GameServer.Modding;
using GameServer.Core.World;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

public class DropModsTests
{
    [Fact]
    public void Loaded_hooks_scale_monster_bonuses_but_do_not_leak_into_chests_or_other_profiles()
    {
        var active = DropMods.Parse("""{"itemquantity":{"multiplier":3},"itemrarity":{"multiplier":2},"autoidentify":{"magic":true,"rare":false,"unique":true}}""");
        var c = new Poe2DropContext(2, ItemQuantity: 50, ItemRarity: 25);
        Assert.Equal(c with { ItemQuantity = 350, ItemRarity = 150 }, active.Apply(c));
        var chest = c with { Source = Poe2DropSource.Chest };
        Assert.Equal(chest, active.Apply(chest));
        var magic = new Item(1, [], 0) { Rarity = ItemRarity.Magic, Identified = false };
        Assert.True(active.Prepare(magic).Identified);
        Assert.True(active.Prepare(magic with { Rarity = ItemRarity.Unique }).Identified);
        Assert.False(active.Prepare(magic with { Rarity = ItemRarity.Rare }).Identified);
        Assert.Equal(c, DropMods.Parse("{}").Apply(c));
        Assert.Same(magic, DropMods.Empty.Prepare(magic));
        Assert.Throws<JsonException>(() => DropMods.Parse("""{"itemquantity":{"multiplier":101}}"""));
    }
}
