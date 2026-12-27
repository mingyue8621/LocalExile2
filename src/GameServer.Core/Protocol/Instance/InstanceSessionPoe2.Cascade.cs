using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    // The last spike has a rectangular footprint along the cast direction.
    private sealed record SpikeLine((int X, int Y) Centre, double X, double Y, double HalfLength, double HalfWidth)
    {
        public bool Contains((int X, int Y) at)
        {
            double dx = at.X - Centre.X, dy = at.Y - Centre.Y;
            return Math.Abs(dx * X + dy * Y) <= HalfLength && Math.Abs(dx * Y - dy * X) <= HalfWidth;
        }
    }

    private bool BeginCascade(AttackUse use, Poe2Gems.Hit hit, (int X, int Y) from, (int X, int Y) aim,
        double contact, double end)
    {
        if (use.Count < 2 || aim == (0, 0) || use.Own(1, "glacial_cascade_attack_final_spike_rect_length") is not > 0)
            return false;
        int count = use.Value(0, "upheaval_number_of_spikes");
        double start = AreaCells(use.Value(0, "cascade_attack_starting_distance_offset"));
        double distance = AreaCells(use.Value(0, "cascade_attack_base_total_distance"));
        if (count is < 2 or > 128 || distance <= start || hit.Radius <= 0) return false;
        double length = Math.Sqrt((double)aim.X * aim.X + (double)aim.Y * aim.Y);
        double x = aim.X / length, y = aim.Y / length;
        double exponent = use.Value(0, "cascade_attack_ease_in_exponent_%") / 100.0;
        double growth = use.Value(0, "cascade_attack_radius_per_stage_+1_per_100") / 100.0;
        var (min, max) = AttacksPoe2.Damage(use.Weapon, hit);
        // One clip contact launches the entire wave. The tables give spacing but no
        // per-spike timer, so distribute releases over the remaining recovery.
        double checkedTo = 0;
        for (int k = 0; k < count; k++)
        {
            double t = (double)k / (count - 1);
            double along = start + (distance - start) * Math.Pow(t, exponent > 0 ? exponent : 1);
            (int X, int Y) Cell(double d) => ((int)Math.Round(from.X + x * d), (int)Math.Round(from.Y + y * d));
            if (_walkable is not null)
                while (checkedTo < along)
                {
                    checkedTo = Math.Min(along, checkedTo + 0.5);
                    var cell = Cell(checkedTo);
                    if (!_walkable(cell.X, cell.Y)) return true;
                }
            var centre = Cell(along);
            bool last = k == count - 1;
            double radius = AreaCells(hit.Radius + k * growth) + AreaSlack;
            SpikeLine? line = null;
            if (last)
            {
                (min, max) = use.Damage(1);
                double half = AreaCells(use.Value(1, "glacial_cascade_attack_final_spike_rect_length")) / 2;
                double width = AreaCells(use.Value(1, "active_skill_base_area_of_effect_radius") * use.Modifiers.RadiusMultiplier);
                line = new(centre, x, y, half + AreaSlack, width + AreaSlack);
                radius = line.HalfLength + line.HalfWidth;
            }
            _skillHits.Add(new(contact + t * Math.Max(0, end - contact), centre, null, radius, false,
                min, max, hit.Stun, null, 0, Released: contact, Use: use, Set: last ? 1 : 0, Line: line));
        }
        return true;
    }
}
