using DeskBox.Models;

namespace DeskBox.Services;

// Layout is calculated in whole physical pixels once per display transition.
// The reference never comes from a previously compressed projection.
internal static class AdaptiveWorkspace
{
    // A null width means the capsule follows the projected panel width.
    internal readonly record struct Capsule(string Anchor, double? Width, double Height);
    internal readonly record struct Card(string Id, WidgetSurfaceLayoutReference Source,
        bool SizeLocked = false, bool PositionLocked = false, bool Borrowed = false,
        Capsule? Compact = null, bool FlexibleHeight = false);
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
                var (w, h) = PanelSize(c, width, height, dpi, options);
                int x = (int)Math.Round(dx + Left(s) * k + (FarX(s) ? s.Width * k - w : 0));
                int y = (int)Math.Round(dy + Top(s) * k + (FarY(s) ? s.Height * k - h : 0));
                if (c.Compact is { } capsule)
                {
                    bool rightEdge = FarX(capsule.Anchor), bottomEdge = FarY(capsule.Anchor);
                    int cw = capsule.Width is double logical ? Pixels(logical, dpi, width)
                        : Math.Clamp(w, Pixels(144, dpi, width), Pixels(1200, dpi, width));
                    int ch = Pixels(capsule.Height, dpi, height);
                    x = s.CompactPositionMarginX is double cx
                        ? (int)Math.Round(dx + (rightEdge ? fw - cx : cx) * k) - (rightEdge ? cw : 0)
                        : x + (rightEdge ? w - cw : 0);
                    y = s.CompactPositionMarginY is double cy
                        ? (int)Math.Round(dy + (bottomEdge ? fh - cy : cy) * k) - (bottomEdge ? ch : 0)
                        : y + (bottomEdge ? h - ch : 0);
                    w = cw;
                    h = ch;
                }
                preferred[c.Id] = new(Math.Clamp(x, 0, width - w), Math.Clamp(y, 0, height - h), w, h);
            }
        }

        // Preserve even tight custom gaps when the authored composition already fits.
        if (TryPlace(ordered, preferred, result, width, height, 0, false)) return result;
        // Resolve vertical pressure inside the original columns before searching for
        // free space elsewhere. Move a spanning overlay last, not all the cards under it.
        if (ordered.Length <= 96)
        {
            FitColumns(ordered, preferred, width, height, gap, options.Minimum);
            if (TryPlace(ordered, preferred, result, width, height, 0, false)) return result;
            ordered = ordered.OrderBy(c => c.Borrowed)
                .ThenByDescending(c => c.PositionLocked)
                .ThenByDescending(c => c.SizeLocked)
                .ThenByDescending(c => c.Compact.HasValue)
                .ThenBy(c => preferred.Values.Count(b => b.Intersects(preferred[c.Id]))).ToArray();
        }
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
            if (item.Compact.HasValue)
            {
                w = Math.Min(cellWidth, box.Width);
                h = Math.Min(cellHeight, box.Height);
            }
            result[item.Id] = new(index % columns * cellWidth + (cellWidth - w) / 2,
                                 index / columns * cellHeight + (cellHeight - h) / 2, w, h);
            index++;
        }
        return result;
    }

    private static int Pixels(double logical, double dpi, int limit) =>
        Math.Clamp((int)Math.Round(logical * dpi), 1, limit);

    private static (int Width, int Height) PanelSize(Card card, int width, int height, double dpi, Options options)
    {
        var s = card.Source;
        double k = Math.Clamp(Math.Min(width / dpi / Math.Max(1, s.FrameWidth),
            height / dpi / Math.Max(1, s.FrameHeight)), options.Minimum, options.Maximum);
        double factor = Math.Min(card.SizeLocked ? dpi : k * dpi,
            Math.Min(width / Math.Max(1, s.Width), height / Math.Max(1, s.Height)));
        return (Math.Max(Pixels(25, dpi, width), Pixels(s.Width, factor, width)),
            Math.Max(Pixels(25, dpi, height), Pixels(s.Height, factor, height)));
    }

    // Only visible footprints participate in collision checks. Persist a full-size
    // panel separately, so repeated collapse/display changes never shrink it to a strip.
    internal static Box ExpandedBounds(Card card, Box visible, int width, int height, double dpi, Options options)
    {
        if (card.Compact is not { } capsule) return visible;
        var (w, h) = PanelSize(card, width, height, dpi, options);
        int x = FarX(capsule.Anchor) ? visible.Right - w : visible.X;
        int y = FarY(capsule.Anchor) ? visible.Bottom - h : visible.Y;
        return new(Math.Clamp(x, 0, width - w), Math.Clamp(y, 0, height - h), w, h);
    }

    private static void FitColumns(Card[] cards, Dictionary<string, Box> boxes, int width, int height, int gap, double minScale)
    {
        List<List<Card>> columns = [];
        foreach (var c in cards.OrderBy(c => boxes[c.Id].X))
        {
            var b = boxes[c.Id];
            var column = columns.Find(col =>
            {
                var a = boxes[col[0].Id];
                int shared = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X);
                return shared >= .8 * Math.Max(a.Width, b.Width);
            });
            if (column == null) columns.Add([c]);
            else column.Add(c);
        }

        // In a short work area keep intact stacks beside each other. Collect
        // only the rows that no longer fit, then place them in a new column.
        List<Card> overflow = [];
        foreach (var column in columns)
        {
            if (column.Any(c => c.PositionLocked || c.Borrowed != column[0].Borrowed)) continue;
            var stack = column.OrderBy(c => boxes[c.Id].Y).ThenBy(c => Top(c.Source)).ToArray();
            var rects = stack.Select(c => boxes[c.Id]).ToArray();
            int start = rects[0].Y, end = rects.Max(b => b.Bottom);
            bool collision = false;
            for (int i = 1; i < rects.Length; i++)
                collision |= rects[i].Y < rects[i - 1].Bottom;

            // A wide capsule can cap several columns. Its height follows system
            // text scale, not the amount by which the desktop has shrunk.
            foreach (var c in cards)
            {
                if (c.Compact == null) continue;
                var cap = boxes[c.Id];
                if (cap.Width <= rects[0].Width * 1.2) continue;
                if (cap.Y <= start && cap.Intersects(rects[0]))
                {
                    start = Math.Max(start, cap.Bottom + gap);
                    collision = true;
                }
                if (cap.Bottom >= end && cap.Intersects(rects[^1]))
                {
                    end = Math.Min(end, cap.Y - gap);
                    collision = true;
                }
            }
            if (!collision || end <= start) continue;
            int count = stack.Length;
            int room = end - start;
            int required = rects.Sum(b => b.Height) + (count - 1) * gap;
            int[] allowance = new int[count];
            for (int i = 0; i < count; i++)
            {
                if (stack[i].FlexibleHeight && stack[i].Compact == null && !stack[i].SizeLocked)
                    allowance[i] = (int)Math.Floor(rects[i].Height * (1 - minScale));
            }
            int minimum = required - allowance.Sum();
            if (minimum > room && end == rects[^1].Bottom)
            {
                end = Math.Min(height, end + minimum - room);
                room = end - start;
            }
            while (minimum > room && count > 1 && stack[count - 1].Compact == null &&
                   !stack[count - 1].SizeLocked)
            {
                count--;
                required -= rects[count].Height + gap;
                minimum -= rects[count].Height + gap - allowance[count];
            }
            if (minimum > room) continue;
            if (count < stack.Length)
            {
                overflow.AddRange(stack.Skip(count));
                Array.Resize(ref rects, count);
            }
            // Prefer the scrollable viewport with the most room. Keep all
            // horizontal edges, the top of the first and bottom of the last row.
            int deficit = required - room;
            foreach (int i in Enumerable.Range(0, count).OrderByDescending(i => rects[i].Height))
            {
                if (deficit <= 0) break;
                int take = Math.Min(deficit, allowance[i]);
                rects[i] = rects[i] with { Height = rects[i].Height - take };
                deficit -= take;
            }
            // Backward limits keep later rows reachable. Forward placement stays
            // as close to each authored top as the remaining space permits.
            int limit = end;
            for (int i = rects.Length - 1; i >= 0; i--)
            {
                limit -= rects[i].Height;
                rects[i] = rects[i] with { Y = Math.Min(rects[i].Y, limit) };
                limit -= gap;
            }
            foreach (var (card, rect) in stack.Zip(rects))
            {
                var next = rect with { Y = Math.Max(rect.Y, start) };
                boxes[card.Id] = next;
                start = next.Bottom + gap;
            }
        }
        if (overflow.Count == 0) return;
        int left = boxes.Values.Min(b => b.X), right = boxes.Values.Max(b => b.Right);
        bool growLeft = left >= width - right;
        int edge = growLeft ? left - gap : right + gap;
        int y = Math.Min(gap, boxes.Values.Min(b => b.Y)), widest = 0;
        foreach (var card in overflow.OrderBy(c => Top(c.Source)).ThenBy(c => Left(c.Source)))
        {
            var b = boxes[card.Id];
            if (y + b.Height > height)
            {
                edge += (growLeft ? -1 : 1) * (widest + gap);
                y = 0;
                widest = 0;
            }
            int x = growLeft ? edge - b.Width : edge;
            if (x < 0 || x + b.Width > width) break;
            boxes[card.Id] = b with { X = x, Y = y };
            widest = Math.Max(widest, b.Width);
            y += b.Height + gap;
        }
    }

    private static bool TryPlace(Card[] cards, Dictionary<string, Box> preferred,
        Dictionary<string, Box> result, int width, int height, int gap, bool relocate)
    {
        result.Clear();
        foreach (Card card in cards)
        {
            Box p = preferred[card.Id];
            if (Fits(p, 0)) { result.Add(card.Id, p); continue; }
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
                if (Fits(candidate, gap)) { chosen = candidate; best = cost; }
            }
            if (best == long.MaxValue) return false;
            result.Add(card.Id, chosen);
        }
        return true;

        bool Fits(Box box, int padding)
        {
            foreach (Box b in result.Values)
                if (box.Intersects(b, padding)) return false;
            return true;
        }
    }

    private static double Offset(double slack, double near, double far) =>
        Math.Abs(near - far) < 1 ? slack / 2 : near < far ? 0 : slack;
    private static bool FarX(WidgetSurfaceLayoutReference s) => FarX(s.PositionAnchor);
    private static bool FarX(string? anchor) =>
        anchor is WidgetPositionAnchors.RightTop or WidgetPositionAnchors.RightBottom;
    private static bool FarY(WidgetSurfaceLayoutReference s) => FarY(s.PositionAnchor);
    private static bool FarY(string? anchor) =>
        anchor is WidgetPositionAnchors.LeftBottom or WidgetPositionAnchors.RightBottom;
    private static double Left(WidgetSurfaceLayoutReference s) =>
        FarX(s) ? s.FrameWidth - s.PositionMarginX - s.Width : s.PositionMarginX;
    private static double Top(WidgetSurfaceLayoutReference s) =>
        FarY(s) ? s.FrameHeight - s.PositionMarginY - s.Height : s.PositionMarginY;
}
