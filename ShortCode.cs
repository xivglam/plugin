using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Xivglam;

internal sealed class ShortCoder
{
    private const string Digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
    private const int Check = 61;

    private readonly List<(int Start, int Size, int Total)> steps = [];
    private BigInteger number;
    private int sum;

    private ShortCoder(bool reads, BigInteger number)
    {
        Reads = reads;
        this.number = number;
    }

    public bool Reads { get; }

    public static string? Find(string? text, char letter, string first)
    {
        var match = Regex.Match(text ?? string.Empty, @"(?:^|[^A-Za-z0-9_])" + first + @"\.([A-Za-z0-9_-]+)", RegexOptions.CultureInvariant);
        if (!match.Success)
            match = Regex.Match(text ?? string.Empty, @"(?:^|[^A-Za-z0-9_./-]|[^/]/)" + letter + @"\.([A-Za-z0-9_-]{3,})(?![A-Za-z0-9_-]|\.[A-Za-z0-9])", RegexOptions.CultureInvariant);
        return match.Success ? match.Groups[1].Value : null;
    }

    public static bool IsShort(string code) => code.Length > 0 && code[0] != 'A';

    public static string Write(Action<ShortCoder> describe)
    {
        var io = new ShortCoder(false, BigInteger.Zero);
        describe(io);
        BigInteger x = 1 + io.sum;
        for (var i = io.steps.Count - 1; i >= 0; i--)
        {
            var (start, size, total) = io.steps[i];
            x = BigInteger.DivRem(x, size, out var rest) * total + rest + start;
        }

        var text = new StringBuilder();
        while (!x.IsZero)
        {
            x = BigInteger.DivRem(x, 64, out var digit);
            text.Insert(0, Digits[(int)digit]);
        }

        return text.ToString();
    }

    public static T Read<T>(string text, Func<ShortCoder, T> describe)
    {
        if (text.Length > 400) throw new FormatException();
        var x = BigInteger.Zero;
        foreach (var c in text)
        {
            var digit = Digits.IndexOf(c);
            if (digit < 0) throw new FormatException();
            x = x * 64 + digit;
        }

        var io = new ShortCoder(true, x);
        var value = describe(io);
        if (io.number != 1 + io.sum) throw new FormatException();
        return value;
    }

    public int Pick(int[] weights, int value)
    {
        var total = weights.Sum();
        var start = 0;
        if (Reads)
        {
            number = BigInteger.DivRem(number, total, out var rest);
            var place = (int)rest;
            for (value = 0; place - start >= weights[value]; value++) start += weights[value];
            number = number * weights[value] + place - start;
        }
        else
        {
            for (var i = 0; i < value; i++) start += weights[i];
            steps.Add((start, weights[value], total));
        }

        sum = (sum * 31 + value) % Check;
        return value;
    }

    public int Number(int count, int value)
    {
        if (Reads)
        {
            number = BigInteger.DivRem(number, count, out var rest);
            value = (int)rest;
        }
        else
        {
            if (value < 0 || value >= count) throw new ArgumentOutOfRangeException(nameof(value));
            steps.Add((value, 1, count));
        }

        sum = (int)((sum * 31L + value) % Check);
        return value;
    }

    public bool Flag(int yes, int all, bool value) => Pick([all - yes, yes], value ? 1 : 0) == 1;

    public int Within(int min, int max, int value)
    {
        if (Flag(255, 256, value >= min && value <= max)) return min + Number(max - min + 1, value - min);
        var v = Number(65536, value & 65535);
        return min < 0 && v > 32767 ? v - 65536 : v;
    }

    public sealed class PartTable(int[][] lists, int[] presets)
    {
        public readonly int[][] Lists = lists;
        public readonly int[][] Presets = presets.Chunk(lists.Length).ToArray();
    }

    public static int[] Ids(string text) => text.Chunk(2).Select(two => Digits.IndexOf(two[0]) * 64 + Digits.IndexOf(two[1])).ToArray();

    public int[] Parts(PartTable table, int[] values)
    {
        var result = new int[table.Lists.Length];
        var hits = 0;
        var misses = 0;
        for (var p = 0; p < result.Length; p++)
        {
            var ids = table.Lists[p];
            var n = ids.Length;
            var weights = new int[n + 1];
            Array.Fill(weights, 4);
            weights[n] = (n + 7) / 8;
            if (p > 0) weights[0] += 2 * n;

            var votes = new List<int[][]>();
            for (var i = 0; i < p; i++)
            {
                if (result[i] == table.Lists[i][0]) continue;
                var some = table.Presets.Where(preset => preset[i] == result[i]).ToArray();
                if (some.Length > 0) votes.Add(some);
            }

            var liked = new HashSet<int>();
            var share = votes.Count > 0 ? 6 * n * (1 + 2 * hits) / (1 + misses) / votes.Count : 0;
            foreach (var some in votes)
            foreach (var preset in some)
            {
                var k = Array.IndexOf(ids, preset[p]);
                liked.Add(k);
                weights[k] += share / some.Length;
            }

            var value = Reads ? 0 : values[p];
            var at = Array.IndexOf(ids, value);
            at = Pick(weights, Reads ? 0 : at < 0 ? n : at);
            if (votes.Count > 0)
            {
                if (liked.Contains(at)) hits++;
                else misses++;
            }

            var last = ids[n - 1];
            result[p] = at < n ? ids[at]
                : Flag(7, 8, value > last && value <= last + 256) ? last + 1 + Number(256, value - last - 1)
                : Number(65536, value);
        }

        return result;
    }

    private static readonly (int First, int Count)[] Kinds =
        [(0, 0), (97, 26), (65, 26), (32, 1), (48, 10), (0, 0), (0xA0, 0x1B0), (0x3000, 0x100), (0x4E00, 0x5200), (0xAC00, 0x2BA4), (0, 0x110000)];

    private const string Signs = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";

    private static readonly int[][] After =
    [
        [4, 30, 60, 1, 8, 6, 2, 4, 4, 3, 2],
        [22, 170, 4, 32, 2, 6, 3, 1, 1, 1, 1],
        [14, 90, 34, 16, 5, 5, 3, 1, 1, 1, 1],
        [30, 14, 14, 30, 60, 20, 2, 2, 2, 2, 2],
        [30, 10, 4, 14, 4, 8, 16, 60, 60, 60, 10],
    ];

    private const string Pairs =
        "26776574737879362988666455952494358429239329638222628252822972872292273772225274259354823542722773633253"
        + "75686563524768552987455552833287439227438227566224429533946882384683277472225293229232922545822637722262"
        + "75777572225769752788462423933373338333338335638333338532933693562673257572327284479542825852842466642262"
        + "96228323822464872352622242857895938455467344886334546667456363677977298776744392249228822843872877722242"
        + "42224222522522422222922222956794649265678536776542727472822872766477427972524284529338822633842777625263"
        + "77778574756889562998324434822292227222236222223222329533922892565783287522225285749544944544795458544444"
        + "966696646267778928987562248433943574433483343383534488988888657887784898667355";

    private static readonly int[][] Letters = Pairs.Chunk(26).Select(row => row.Select(figure => 1 << (figure - '0')).ToArray()).ToArray();

    private static int KindOf(int code)
    {
        if (code is > 32 and < 127 && Signs.Contains((char)code)) return 5;
        for (var k = 1; k < 10; k++)
            if (code >= Kinds[k].First && code < Kinds[k].First + Kinds[k].Count) return k;
        return 10;
    }

    public string Name(int maxBytes, string value)
    {
        var given = value.EnumerateRunes().ToArray();
        var text = new StringBuilder();
        var bytes = 0;
        var before = 0;
        var letter = 26;
        for (var n = 0; ; n++)
        {
            var code = !Reads && n < given.Length && bytes + given[n].Utf8SequenceLength <= maxBytes ? given[n].Value : -1;
            var kind = Pick(After[before], code < 0 ? 0 : KindOf(code));
            if (kind == 0) return text.ToString();

            var (first, count) = Kinds[kind];
            if (kind < 3)
            {
                letter = Pick(Letters[kind == 2 ? 26 : letter], code - first);
                code = first + letter;
            }
            else
            {
                code = kind == 5 ? Signs[Number(Signs.Length, code < 0 ? 0 : Signs.IndexOf((char)code))] : first + Number(count, code - first);
                letter = 26;
            }

            before = kind switch { 1 => 1, 2 => 2, 3 => 0, 4 or 5 => 3, _ => 4 };
            if (!Rune.TryCreate(code, out var rune)) throw new FormatException();
            bytes += rune.Utf8SequenceLength;
            if (bytes > maxBytes) throw new FormatException();
            text.Append(rune.ToString());
        }
    }
}
