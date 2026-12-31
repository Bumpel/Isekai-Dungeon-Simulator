using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace IsekaiSim;

/// <summary>
/// Finds ways by flooding the map. One tile is one bit, so a single step of the flood handles hundreds of tiles at once.
/// The bits are stored in columns: a column is 64 tiles wide and has one number per row, and four rows are worked on together.
/// </summary>
public sealed partial class World
{
    [NotSaved] private ulong[] _open = [], _seen = [], _front = [], _next = [];
    /// <summary>Whether the bits of a floor in _open are up to date. They are made again for every search, because rock can change at any time.</summary>
    [NotSaved] private bool[] _openReady = [];
    /// <summary>The front after every step of the last flood that was kept: its bits, and for each step where they begin and the rows they cover.</summary>
    [NotSaved] private ulong[] _waves = [];
    [NotSaved] private List<(int At, int Low, int High)> _waveRows = [];

    /// <summary>
    /// Shortest way as a list of tiles from end to start, or null. Gives exactly the result of WalkOutward, only faster:
    /// among all shortest ways that one finds the way whose first step comes first in Dirs, then its second step, and so on.
    /// </summary>
    private List<int>? FindPath(int x0, int y0, int x1, int y1, int limit)
    {
        int start = y0 * W + x0, end = y1 * W + x1;
        if (start == end || limit <= 0) return WalkOutward(start, end, limit);
        int columns = (W + 63) / 64, size = columns * (H + 8);
        if (_open == null || _open.Length != size)
        {
            (_open, _seen, _front, _next, _openReady) = (new ulong[size], new ulong[size], new ulong[size], new ulong[size], new bool[Floors.Count]);
            (_waves, _waveRows) = ([], []); // null after loading
        }
        Array.Clear(_openReady);

        int steps = Flood(start, end, limit, keep: false, out int reached);
        if (steps < 0) return null;
        // The limit counts tiles in the order of walking. If it ends among the last ones, only walking can tell.
        if (reached > limit) return WalkOutward(start, end, limit);

        // The flood from the other side tells how far every tile is from the end.
        Flood(end, start, int.MaxValue, keep: true, out _);
        var path = new List<int>(steps + 1);
        CollectionsMarshal.SetCount(path, steps);
        var way = CollectionsMarshal.AsSpan(path);
        for (int left = steps - 1, p = start; left >= 0; left--)
        {
            int next = -1;
            foreach (var (dx, dy) in Dirs)
                if (InWave(left, p + dy * W + dx)) { next = p + dy * W + dx; break; }
            way[left] = p = next >= 0 ? next : _link[p] - 1; // stairs come last
        }
        return path;
    }

    private bool InWave(int step, int tile)
    {
        var (at, low, high) = _waveRows[step];
        int x = tile % W, y = tile / W;
        return y >= low && y <= high && (_waves[at + (x >> 6) * (high - low + 1) + y - low] >> x & 1) != 0;
    }

    /// <summary>Spreads in all directions until it meets the goal, and returns the number of steps, or -1 if it cannot be reached or the limit of tiles is used up before.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // without this the first thousands of searches would be very slow
    private int Flood(int from, int goal, int limit, bool keep, out int reached)
    {
        int columns = (W + 63) / 64, rows = H + 8, low = from / W, high = low;
        var (open, seen, front, next, links) = (_open, _seen, _front, _next, _link);
        Array.Clear(seen);
        Array.Clear(front);
        Array.Clear(next);
        void Set(ulong[] bits, int tile) => bits[(tile % W >> 6) * rows + tile / W] |= 1UL << tile % W;
        bool Has(ulong[] bits, int tile) => (bits[(tile % W >> 6) * rows + tile / W] >> tile % W & 1) != 0;
        Set(front, from);
        Set(seen, from);
        reached = 1;
        _waveRows.Clear();
        int used = 0;
        for (int step = 0; ; step++)
        {
            if (keep)
            {
                int count = high - low + 1;
                if (_waves.Length < used + columns * count) Array.Resize(ref _waves, (used + columns * count) * 2);
                _waveRows.Add((used, low, high));
                for (int k = 0; k < columns; k++, used += count) Array.Copy(front, k * rows + low, _waves, used, count);
            }
            if (Has(seen, goal)) return step;
            if (reached >= limit) return -1;
            int before = reached, wasLow = low, wasHigh = high;
            (low, high) = (Math.Max(1, low - 1), Math.Min(H - 2, high + 1));
            for (int z = FloorOf(low); z <= FloorOf(high); z++) if (!_openReady[z]) ReadOpen(z);
            for (int k = 0; k < columns; k++)
                // Rows behind the last one do no harm: nothing is near them, and the arrays have room for them.
                for (int r = low, at = k * rows + low; r <= high; r += 4, at += 4)
                {
                    var near = Rows(front, at);
                    var bits = near | near << 1 | near >>> 1;
                    if (k > 0) bits |= Rows(front, at - rows) >>> 63;
                    if (k < columns - 1) bits |= Rows(front, at + rows) << 63;
                    bits &= Vector256.Create(open, at) & ~Vector256.Create(seen, at);
                    bits.CopyTo(next, at);
                    if (bits == Vector256<ulong>.Zero) continue;
                    (bits | Vector256.Create(seen, at)).CopyTo(seen, at);
                    reached += BitOperations.PopCount(bits[0]) + BitOperations.PopCount(bits[1]) + BitOperations.PopCount(bits[2]) + BitOperations.PopCount(bits[3]);
                }
            foreach (int stair in StairTiles)
            {
                if (stair / W < wasLow || stair / W > wasHigh || !Has(front, stair)) continue;
                int other = links[stair] - 1;
                if (Has(seen, other)) continue;
                Set(next, other);
                Set(seen, other);
                reached++;
                (low, high) = (Math.Min(low, other / W), Math.Max(high, other / W));
            }
            if (reached == before) return -1;
            (front, next) = (next, front);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<ulong> Rows(ulong[] bits, int at) => Vector256.Create(bits, at - 1) | Vector256.Create(bits, at) | Vector256.Create(bits, at + 1);
    }

    /// <summary>Turns the rock of one floor into bits.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void ReadOpen(int floor)
    {
        _openReady[floor] = true;
        int rows = H + 8, w = W;
        ReadOnlySpan<byte> rock = MemoryMarshal.AsBytes(Rock.AsSpan());
        for (int y = floor * FloorHeight; y < (floor + 1) * FloorHeight; y++)
            for (int k = 0; k * 64 < w; k++)
            {
                ulong bits = 0;
                for (int x = k * 64; x < Math.Min(w, k * 64 + 64); )
                {
                    int tile = y * w + x;
                    if (x + 32 <= w) { bits |= (ulong)Vector256.Equals(Vector256.Create(rock.Slice(tile, 32)), Vector256<byte>.Zero).ExtractMostSignificantBits() << x; x += 32; }
                    else if (x + 16 <= w) { bits |= (ulong)Vector128.Equals(Vector128.Create(rock.Slice(tile, 16)), Vector128<byte>.Zero).ExtractMostSignificantBits() << x; x += 16; }
                    else { bits |= (rock[tile] == 0 ? 1UL : 0) << x; x++; }
                }
                _open[k * rows + y] = bits;
            }
    }
}
