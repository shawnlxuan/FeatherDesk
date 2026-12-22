using DeskBox.Models;

namespace DeskBox.Services;

// Layout is calculated in whole physical pixels once per display transition.
// The reference never comes from a previously compressed projection.
internal static class AdaptiveWorkspace
{
    internal readonly record struct Card(string Id, WidgetSurfaceLayoutReference Source,
        bool SizeLocked = false, bool PositionLocked = false, bool Borrowed = false);
    internal readonly record struct Box(int X, int Y, int Width, int Height)
    {
        public int Right => X + Width;
        public int Bottom => Y + Height;
        public bool Intersects(Box other, int gap = 0) =>
            X < other.Right + gap && Right + gap > other.X &&
            Y < other.Bottom + gap && Bottom + gap > other.Y;
    }

    internal readonly record struct Options(double Minimum, double Maximum, int Gap)
    {
        public static Options Default => new(.75, 1.30, 8);
    }

    internal static Dictionary<string, Box> Arrange(
        IReadOnlyList<Card> cards, int width, int height, double dpi, Options options)
    {
        Dictionary<string, Box> result = new(StringComparer.Ordinal);
        if (cards.Count == 0 || width <= 0 || height <= 0) return result;
        int gap = (int)Math.Round(options.Gap * dpi);
        // Pinned locations and saved edits take precedence over borrowed cards.
        var ordered = cards.OrderBy(c => c.Borrowed)
            .ThenByDescending(c => c.PositionLocked)
            .ThenByDescending(c => c.SizeLocked)
            .ThenByDescending(c => Math.Abs(c.Source.FrameWidth * dpi - width) < 1 &&
                                   Math.Abs(c.Source.FrameHeight * dpi - height) < 1)
            .ThenBy(c => c.Source.PositionMarginX)
            .ThenBy(c => c.Source.PositionMarginY)
            .ThenBy(c => c.Id, StringComparer.Ordinal).ToArray();
        Dictionary<string, Box> preferred = new(StringComparer.Ordinal);
        foreach (var cohort in ordered.GroupBy(c => (c.Source.FrameWidth, c.Source.FrameHeight)))
        {
            double fw = Math.Max(1, cohort.Key.FrameWidth), fh = Math.Max(1, cohort.Key.FrameHeight);
            double scale = Math.Clamp(Math.Min(width / dpi / fw, height / dpi / fh), options.Minimum, options.Maximum);
            double k = scale * dpi;
            // One origin per authored frame avoids splitting a layout across mixed anchors.
            double left = cohort.Min(c => Left(c.Source)), top = cohort.Min(c => Top(c.Source));
            double right = fw - cohort.Max(c => Left(c.Source) + c.Source.Width);
            double bottom = fh - cohort.Max(c => Top(c.Source) + c.Source.Height);
            double dx = Offset(width - fw * k, left, right);
            double dy = Offset(height - fh * k, top, bottom);
            foreach (var c in cohort)
            {
                var s = c.Source;
                double factor = Math.Min(c.SizeLocked ? dpi : k,
                    Math.Min(width / Math.Max(1, s.Width), height / Math.Max(1, s.Height)));
                int w = Math.Clamp((int)Math.Round(s.Width * factor), Math.Min(width, (int)Math.Ceiling(20 * dpi)), width);
                int h = Math.Clamp((int)Math.Round(s.Height * factor), Math.Min(height, (int)Math.Ceiling(20 * dpi)), height);
                int x = (int)Math.Round(dx + Left(s) * k + (FarX(s) ? s.Width * k - w : 0));
                int y = (int)Math.Round(dy + Top(s) * k + (FarY(s) ? s.Height * k - h : 0));
                preferred[c.Id] = new(Math.Clamp(x, 0, width - w), Math.Clamp(y, 0, height - h), w, h);
            }
        }

        // Preserve even tight custom gaps when the authored composition already fits.
        if (TryPlace(ordered, preferred, result, width, height, 0, false)) return result;
        if (TryPlace(ordered, preferred, result, width, height, gap, true)) return result;
        if (TryPlace(ordered, preferred, result, width, height, 0, true)) return result;

        // When fragmented free space prevents local placement, pack in rows/columns.
        // Prefer the grid that gives the largest common scale, keeping each aspect ratio.
        int columns = 1;
        double best = -1;
        for (int n = 1; n <= ordered.Length; n++)
        {
            int rows = (ordered.Length + n - 1) / n;
            int cw = width / n, ch = height / rows;
            double fit = 1;
            foreach (var item in ordered)
            {
                Box b = preferred[item.Id];
                double ratio = Math.Min((double)cw / b.Width, (double)ch / b.Height);
                if (item.SizeLocked && ratio < 1) ratio *= .5;
                fit = Math.Min(fit, ratio);
            }
            if (fit > best) { best = fit; columns = n; }
        }
        int cellWidth = width / columns, cellHeight = height / ((ordered.Length + columns - 1) / columns);
        int pad = Math.Min(gap, Math.Min(cellWidth, cellHeight) / 12);
        int index = 0;
        foreach (var item in ordered.OrderBy(c => preferred[c.Id].Y).ThenBy(c => preferred[c.Id].X))
        {
            var box = preferred[item.Id];
            int space = item.SizeLocked ? 0 : pad;
            double ratio = Math.Min(1, Math.Min((double)(cellWidth - space) / box.Width,
                                              (double)(cellHeight - space) / box.Height));
            int w = Math.Max(1, (int)Math.Floor(box.Width * ratio));
            int h = Math.Max(1, (int)Math.Floor(box.Height * ratio));
            result[item.Id] = new(index % columns * cellWidth + (cellWidth - w) / 2,
                                 index / columns * cellHeight + (cellHeight - h) / 2, w, h);
            index++;
        }
        return result;
    }

    private static bool TryPlace(Card[] cards, Dictionary<string, Box> preferred,
        Dictionary<string, Box> result, int width, int height, int gap, bool relocate)
    {
        result.Clear();
        foreach (Card card in cards)
        {
            Box p = preferred[card.Id];
            if (Fits(p)) { result.Add(card.Id, p); continue; }
            if (!relocate || cards.Length > 96) return false;
            int mx = width - p.Width, my = height - p.Height;
            HashSet<int> xs = [0, p.X, mx], ys = [0, p.Y, my];
            foreach (Box b in result.Values)
            {
                xs.Add(Math.Clamp(b.X - gap - p.Width, 0, mx));
                xs.Add(Math.Clamp(b.Right + gap, 0, mx));
                ys.Add(Math.Clamp(b.Y - gap - p.Height, 0, my));
                ys.Add(Math.Clamp(b.Bottom + gap, 0, my));
            }
            long best = long.MaxValue;
            Box chosen = default;
            foreach (int x in xs)
            foreach (int y in ys)
            {
                long dx = x - p.X, dy = y - p.Y;
                long cost = dx * dx + dy * dy;
                if (cost >= best) continue;
                var candidate = p with { X = x, Y = y };
                if (Fits(candidate)) { chosen = candidate; best = cost; }
            }
            if (best == long.MaxValue) return false;
            result.Add(card.Id, chosen);
        }
        return true;

        bool Fits(Box box)
        {
            foreach (Box b in result.Values)
                if (box.Intersects(b, gap)) return false;
            return true;
        }
    }

    private static double Offset(double slack, double near, double far) =>
        Math.Abs(near - far) < 1 ? slack / 2 : near < far ? 0 : slack;
    private static bool FarX(WidgetSurfaceLayoutReference s) =>
        s.PositionAnchor is WidgetPositionAnchors.RightTop or WidgetPositionAnchors.RightBottom;
    private static bool FarY(WidgetSurfaceLayoutReference s) =>
        s.PositionAnchor is WidgetPositionAnchors.LeftBottom or WidgetPositionAnchors.RightBottom;
    private static double Left(WidgetSurfaceLayoutReference s) =>
        FarX(s) ? s.FrameWidth - s.PositionMarginX - s.Width : s.PositionMarginX;
    private static double Top(WidgetSurfaceLayoutReference s) =>
        FarY(s) ? s.FrameHeight - s.PositionMarginY - s.Height : s.PositionMarginY;
}
