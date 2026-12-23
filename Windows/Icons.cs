using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;

namespace Xivglam.Windows;

internal sealed partial class LineIcon
{
    private const float Stroke = 1.6f / 20f;
    private const float ArcStep = MathF.PI / 14f;

    private readonly List<(Vector2[] Points, bool Closed)> lines = [];

    public LineIcon(float box, string path)
    {
        var tokens = Token().Matches(path);
        var next = 0;
        var at = Vector2.Zero;
        var start = Vector2.Zero;
        var line = new List<Vector2>();

        float Number() => float.Parse(tokens[next++].ValueSpan, CultureInfo.InvariantCulture);
        bool HasNumber() => next < tokens.Count && !char.IsLetter(tokens[next].ValueSpan[0]);
        void Finish(bool closed)
        {
            if (closed && line.Count > 2 && Vector2.Distance(line[0], line[^1]) < 0.01f) line.RemoveAt(line.Count - 1);
            if (line.Count > 1) lines.Add(([.. line.ConvertAll(p => p / box - new Vector2(0.5f))], closed));
            line.Clear();
        }

        while (next < tokens.Count)
        {
            var letter = tokens[next++].ValueSpan[0];
            var relative = char.IsLower(letter);
            Vector2 Point()
            {
                var point = new Vector2(Number(), Number());
                return relative ? at + point : point;
            }

            switch (char.ToUpperInvariant(letter))
            {
                case 'M':
                    Finish(false);
                    start = at = Point();
                    line.Add(at);
                    while (HasNumber()) line.Add(at = Point());
                    break;
                case 'L':
                    while (HasNumber()) line.Add(at = Point());
                    break;
                case 'H':
                    at.X = Number() + (relative ? at.X : 0);
                    line.Add(at);
                    break;
                case 'V':
                    at.Y = Number() + (relative ? at.Y : 0);
                    line.Add(at);
                    break;
                case 'A':
                    while (HasNumber())
                    {
                        var radius = Number();
                        next += 2;
                        var large = Number() != 0;
                        var clockwise = Number() != 0;
                        var to = Point();
                        AddArc(line, at, to, radius, large, clockwise);
                        at = to;
                    }

                    break;
                case 'Z':
                    Finish(true);
                    at = start;
                    break;
            }
        }

        Finish(false);
    }

    public void Draw(ImDrawListPtr draw, Vector2 centre, float size, uint colour)
    {
        var thickness = MathF.Max(1f, size * Stroke);
        foreach (var (points, closed) in lines)
        {
            if (points.Length == 2 && Vector2.Distance(points[0], points[1]) < Stroke / 2)
            {
                draw.AddCircleFilled(centre + points[0] * size, thickness * 0.65f, colour, 10);
                continue;
            }

            foreach (var point in points) draw.PathLineTo(centre + point * size);
            draw.PathStroke(colour, closed ? ImDrawFlags.Closed : ImDrawFlags.None, thickness);
        }
    }

    private static void AddArc(List<Vector2> line, Vector2 from, Vector2 to, float radius, bool large, bool clockwise)
    {
        var half = (from - to) / 2;
        var distance = half.LengthSquared();
        if (distance < 1e-6f) return;
        radius = MathF.Max(radius, MathF.Sqrt(distance));
        var offset = MathF.Sqrt(MathF.Max(0, radius * radius / distance - 1)) * (large == clockwise ? -1 : 1);
        var centre = new Vector2(half.Y, -half.X) * offset;
        var first = MathF.Atan2(half.Y - centre.Y, half.X - centre.X);
        var turn = MathF.Atan2(-half.Y - centre.Y, -half.X - centre.X) - first;
        if (clockwise && turn < 0) turn += MathF.Tau;
        if (!clockwise && turn > 0) turn -= MathF.Tau;
        centre += (from + to) / 2;
        var steps = Math.Max(2, (int)MathF.Ceiling(MathF.Abs(turn) / ArcStep));
        for (var i = 1; i < steps; i++)
        {
            var angle = first + turn * i / steps;
            line.Add(centre + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius);
        }

        line.Add(to);
    }

    [GeneratedRegex(@"[A-Za-z]|-?(?:\d+\.?\d*|\.\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex Token();
}

internal static class Icons
{
    public static readonly LineIcon Undo = new(20, "M7.5 4.5 3.5 8.5l4 4M4 8.5h7.5a4.5 4.5 0 0 1 0 9H9");
    public static readonly LineIcon Copy = new(24, "M10.5 8.5h7a2 2 0 0 1 2 2v7a2 2 0 0 1 -2 2h-7a2 2 0 0 1 -2 -2v-7a2 2 0 0 1 2 -2zM15.5 8.5V6a1.5 1.5 0 0 0 -1.5 -1.5H6A1.5 1.5 0 0 0 4.5 6v8A1.5 1.5 0 0 0 6 15.5h2.5");
    public static readonly LineIcon Paste = new(24, "M9 5H6.5A1.5 1.5 0 0 0 5 6.5v12A1.5 1.5 0 0 0 6.5 20h11a1.5 1.5 0 0 0 1.5 -1.5v-12A1.5 1.5 0 0 0 17.5 5H15M10 3.5h4a1 1 0 0 1 1 1v1a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1v-1a1 1 0 0 1 1 -1zM8.5 11.5h7M8.5 15.5h4.5");
    public static readonly LineIcon Import = new(24, "M5.5 8.5V5A1.5 1.5 0 0 1 7 3.5h6.5l5 5V19a1.5 1.5 0 0 1 -1.5 1.5H7A1.5 1.5 0 0 1 5.5 19v-3M13.5 3.5v5h5M2.5 12.2h9M8.8 9.4l2.8 2.8 -2.8 2.8");
    public static readonly LineIcon Edit = new(24, "M4.5 19.5l1 -4.2L15.8 5a2.26 2.26 0 0 1 3.2 3.2L8.7 18.5zM13.8 7l3.2 3.2");
    public static readonly LineIcon Save = new(24, "M12 4v10.5M7.5 10l4.5 4.5 4.5 -4.5M5 19h14");
    public static readonly LineIcon List = new(24, "M4 6.5h16M4 12h16M4 17.5h10");
    public static readonly LineIcon Grid = new(20, "M5 2.5h10a1 1 0 0 1 1 1v13a1 1 0 0 1 -1 1H5a1 1 0 0 1 -1 -1v-13a1 1 0 0 1 1 -1zM8 2.5v15M12 2.5v15M4 7.5h12M4 12.5h12");
    public static readonly LineIcon Link = new(24, "M9.8 14.2a3.9 3.9 0 0 0 5.5 0l3.6 -3.6a3.9 3.9 0 0 0 -5.5 -5.5l-1.6 1.6M14.2 9.8a3.9 3.9 0 0 0 -5.5 0l-3.6 3.6a3.9 3.9 0 0 0 5.5 5.5l1.6 -1.6");
    public static readonly LineIcon Tag = new(24, "M4.5 6v5.3a1.7 1.7 0 0 0 .5 1.2l7.3 7.3a1.7 1.7 0 0 0 2.4 0l5.1 -5.1a1.7 1.7 0 0 0 0 -2.4L12.5 5a1.7 1.7 0 0 0 -1.2 -.5H6A1.5 1.5 0 0 0 4.5 6zM8.7 8.7h.1");
    public static readonly LineIcon Tags = new(24, "M3 6.4v4.8a1.6 1.6 0 0 0 .5 1.1l6.4 6.4a1.6 1.6 0 0 0 2.3 0l4.6 -4.6a1.6 1.6 0 0 0 0 -2.3L10.4 5.4a1.6 1.6 0 0 0 -1.1 -.5H4.5A1.5 1.5 0 0 0 3 6.4zM14.2 5.4l6.2 6.2a1.9 1.9 0 0 1 0 2.7l-4.6 4.6M6.9 8.8h.1");
    public static readonly LineIcon Plus = new(24, "M12 5.5v13M5.5 12h13");
    public static readonly LineIcon Cross = new(24, "M6.5 6.5l11 11M17.5 6.5l-11 11");
    public static readonly LineIcon Warning = new(20, "M10 2.8 18.2 17H1.8zM10 8v4.2M10 14.6v.1");
    public static readonly LineIcon Picture = new(24, "M3 18.5 9 9l4 6 2.5 -3.5L21 18.5zM15 6.5a2 2 0 0 1 4 0a2 2 0 0 1 -4 0z");
    public static readonly LineIcon Chevron = new(12, "M2.5 4.5 6 8l3.5 -3.5");
}
