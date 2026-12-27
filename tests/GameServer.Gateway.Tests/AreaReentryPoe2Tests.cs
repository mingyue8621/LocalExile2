using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Gateway.Tests;

public class AreaReentryPoe2Tests
{
    [Fact]
    public async Task Failed_mausoleum_generation_uses_the_same_safe_seed_for_the_packet_and_layout()
    {
        var area = Poe2Areas.ById("G1_8")!;
        Assert.True(Poe2Areas.FreshLayout(area.Hash));
        Assert.False(Poe2Areas.FreshLayout(Poe2Areas.ById("G1_town")!.Hash));
        var missing = new ServerLevelsPoe2.AreaData("none", null, 0, 0, null, new Dictionary<string, int>());
        var fallback = missing with { Source = "fallback" };
        var attempts = new List<uint>();
        var choice = await Program.CampaignLayout(area.Hash, 70000, Task.FromResult(missing), (_, seed) =>
        {
            attempts.Add(seed);
            return Task.FromResult(seed == 3 ? fallback : missing);
        });
        Assert.Equal([70001u, 70002u, 3u], attempts);
        Assert.Same(fallback, choice.Layout);
        Assert.Equal(3u, choice.Seed);
    }

    [Fact]
    public void Ordinary_reentry_keeps_kills_but_preserves_dormant_and_hidden_monsters()
    {
        string key = Guid.NewGuid().ToString();
        Poe2Monster Monster(int x) => new("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(x, 200, 1, MonsterObjectPoe2.BaseComponents));
        var first = Program.Poe2InstanceMonstersFor("test", key, () =>
            [Monster(202), Monster(280) with { Dormant = true },
             Monster(290) with { Emerge = new("Emerge", 16641, 257, Hidden: true) }]);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, 58,
            Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch))), monsters: first.Monsters, random: new Random(1));
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
        session.Handle(Convert.FromHexString($"01A500{Poe2StartingSkills.PunchId:X8}0400FF08{session.MonsterId(0):X8}000000CA000000C8"), 0);
        session.Handle(Convert.FromHexString("01AC00"), 0);
        for (int tick = 1; tick <= 40; tick++) session.Tick(tick / 30.0);
        Assert.Equal(0, session.MonsterLife(0));
        Assert.True(session.IsDormant(1));
        Assert.True(session.IsWaitingToEmerge(2));
        Program.Poe2SaveInstanceKills(first.Visit, session);
        var next = Program.Poe2InstanceMonstersFor("test", key, () => throw new InvalidOperationException("Rerolled"));
        Assert.Equal([280, 290], next.Monsters.Select(m => m.Object.GridX));
        Program.Poe2LeaveInstance(first.Visit, session);
        Program.Poe2LeaveInstance(next.Visit, new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, 58), monsters: next.Monsters));
    }
}
