namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private const int BellSize = 8;
    private const string BellPath = "Metadata/Effects/Spells/monk_bell/tempest_bell";
    private sealed record TempestBell(uint Id, (int X, int Y) Cell, AttackUse Use, int Hits, double Next);
    private TempestBell? _bell;

    private byte[] RemoveBell(TempestBell bell)
    {
        if (_held?.Target == bell.Id) _held = null;
        _bell = null;
        return InstanceProtocolPoe2.RemoveObject(bell.Id);
    }

    private IEnumerable<byte[]> PlaceBell(AttackUse use, (int X, int Y) cell, double now)
    {
        int hits = use.Value(0, "bell_hit_limit");
        double seconds = use.Value(0, "base_skill_effect_duration") * use.Modifiers.DurationMultiplier / 1000;
        if (hits <= 0 || seconds <= 0) yield break;
        if (_bell is { } previous) yield return RemoveBell(previous);
        uint id = NewObjectId();
        _bell = new(id, cell, use, hits, now);
        Schedule(now + seconds, _ => _bell is { } current && current.Id == id ? [RemoveBell(current)] : []);
        yield return InstanceProtocolPoe2.CreateObject(id, InstanceEntities.ObjectTypeHash(BellPath),
            MonsterObjectPoe2.BellBlob(cell.X, cell.Y, PlayerId));
    }

    private IEnumerable<byte[]> StrikeBell((int X, int Y) at, double radius, double now)
    {
        if (_bell is not { } bell || now < bell.Next || Distance(at, bell.Cell) > radius + BellSize
            || bell.Use.Combat?.Hits is not [_, var wave, ..]) yield break;
        var use = bell.Use;
        _bell = bell with { Hits = bell.Hits - 1, Next = now + use.Value(2, "bell_shockwave_cooldown_ms") / 1000.0 };
        var from = Walk.Cell(now);
        yield return InstanceSkillsPoe2.ActionHit(PlayerId, bell.Id, InstanceSkillsPoe2.MeleeHitFlags,
            InstanceSkillsPoe2.HitAngle(bell.Cell.X - from.X, bell.Cell.Y - from.Y));
        var (min, max) = AttacksPoe2.Damage(use.Weapon, wave);
        double range = AreaCells(wave.Radius) + AreaSlack;
        for (int i = 0; i < _monsters.Count; i++)
            if (_monsterLife[i] > 0 && Distance(bell.Cell, MonsterCell(i, now)) <= range)
                foreach (var msg in HitMonster(i, min, max, wave.Stun, bell.Cell, true, now, use, 2))
                    yield return msg;
        if (_bell is { Hits: 0 } broken) yield return RemoveBell(broken);
    }
}
