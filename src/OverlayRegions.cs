using System;
using System.Drawing;

namespace LumaPane
{
    // A snapshot keeps location-event redraws independent of subsequent
    // profile edits. Geometry is always measured in full client pixels.
    internal struct OverlayRegions
    {
        internal const int Capacity = 8; // six areas plus either side of a narrow composer
        internal struct Tile
        {
            internal Rectangle Destination, Source;
            internal byte Alpha;
        }

        private readonly int main, side, top, input, footer, tools;
        private readonly int leftWidth, rightWidth, topHeight, inputHeight, footerHeight, inputWidth;
        internal readonly bool Split;
        internal readonly int Peak;

        private static int Clamp(int value, int max) { return Math.Min(max, Math.Max(0, value)); }

        private static int Weight(int value, bool enhanced)
        {
            value = Clamp(value, 85);
            return enhanced ? LightTone.Weight(value) : value;
        }

        internal OverlayRegions(Profile p, bool enhanced)
        {
            leftWidth = Clamp(p.SidePercent, 70);
            rightWidth = Clamp(p.ToolsPercent, Math.Min(45, 90 - leftWidth));
            topHeight = Clamp(p.TopPercent, 25);
            footerHeight = Clamp(p.FooterPercent, 15);
            inputHeight = Clamp(p.BottomPercent, 45);
            inputWidth = Math.Max(20, Clamp(p.InputWidth, 100));

            main = Weight(p.Strength, enhanced);
            side = p.OverlayRegions && leftWidth > 0 ? Weight(p.OverlaySide, enhanced) : main;
            tools = p.OverlayRegions && rightWidth > 0 ? Weight(p.OverlayTools, enhanced) : main;
            top = p.OverlayRegions && topHeight > 0 ? Weight(p.OverlayTop, enhanced) : main;
            input = p.OverlayRegions && inputHeight > 0 ? Weight(p.OverlayBottom, enhanced) : main;
            footer = p.OverlayRegions && footerHeight > 0 ? Weight(p.OverlayFooter, enhanced) : main;
            Peak = Math.Max(Math.Max(main, side), Math.Max(Math.Max(tools, top), Math.Max(input, footer)));
            Split = side != main || tools != main || top != main || input != main || footer != main;
        }

        internal bool Matches(OverlayRegions other)
        {
            return main == other.main && side == other.side && tools == other.tools &&
                top == other.top && footer == other.footer && input == other.input &&
                leftWidth == other.leftWidth && rightWidth == other.rightWidth &&
                topHeight == other.topHeight && inputHeight == other.inputHeight &&
                footerHeight == other.footerHeight && inputWidth == other.inputWidth;
        }

        // Round shared edges once, including the outermost edge. Never round
        // adjacent widths independently or scale the same wallpaper per tile.
        private static int Edge(int value, int extent, int total)
        {
            return (int)(((long)value * extent + total / 2) / total);
        }

        internal bool Intersects(Rectangle client, Rectangle image)
        {
            return Layout(client, image, Rectangle.Empty, null) > 0;
        }

        internal int Layout(Rectangle client, Rectangle image, Rectangle crop, Tile[] tiles)
        {
            int left = client.Left + Edge(leftWidth, client.Width, 100);
            int right = client.Left + Edge(100 - rightWidth, client.Width, 100);
            int header = client.Top + Edge(topHeight, client.Height, 100);
            int bottom = client.Top + Edge(100 - footerHeight, client.Height, 100);
            int box = client.Top + Edge(100 - footerHeight - inputHeight, client.Height, 100);
            int width = Edge(inputWidth, right - left, 100);
            int x = left + (right - left - width) / 2;
            int count = 0;
            Add(tiles, ref count, image, client.Left, client.Top, left, client.Bottom, side);
            Add(tiles, ref count, image, right, client.Top, client.Right, client.Bottom, tools);
            Add(tiles, ref count, image, left, client.Top, right, header, top);
            Add(tiles, ref count, image, left, header, right, box, main);
            Add(tiles, ref count, image, left, box, x, bottom, main);
            Add(tiles, ref count, image, x, box, x + width, bottom, input);
            Add(tiles, ref count, image, x + width, box, right, bottom, main);
            Add(tiles, ref count, image, left, bottom, right, client.Bottom, footer);
            if (tiles == null) return count; // visibility-only check before registration

            for (int i = 0; i < count; i++)
            {
                Rectangle r = tiles[i].Destination;
                int sx = Edge(r.Left, crop.Width, image.Width);
                int sy = Edge(r.Top, crop.Height, image.Height);
                int ex = Edge(r.Right, crop.Width, image.Width);
                int ey = Edge(r.Bottom, crop.Height, image.Height);
                // A very narrow strip can map to less than one source texel.
                // Pick the texel containing its centre, including at the rim.
                if (ex == sx)
                {
                    sx = (int)(((long)r.Left + r.Right) * crop.Width / (2L * image.Width));
                    ex = sx + 1;
                }
                if (ey == sy)
                {
                    sy = (int)(((long)r.Top + r.Bottom) * crop.Height / (2L * image.Height));
                    ey = sy + 1;
                }
                tiles[i].Source = new Rectangle(crop.Left + sx, crop.Top + sy, ex - sx, ey - sy);
            }
            return count;
        }

        private static void Add(Tile[] tiles, ref int count, Rectangle image,
            int left, int top, int right, int bottom, int strength)
        {
            if (strength == 0) return;
            Rectangle area = Rectangle.Intersect(image, Rectangle.FromLTRB(left, top, right, bottom));
            if (area.Width <= 0 || area.Height <= 0) return;
            if (tiles == null) { count++; return; }
            area.Offset(-image.X, -image.Y);
            byte alpha = (byte)((strength * 255 + 50) / 100);
            // Merge adjacent equal-opacity bands whenever their union remains
            // rectangular. A shared value in all six areas uses the normal path.
            for (int i = 0; i < count; i++)
            {
                if (tiles[i].Alpha != alpha) continue;
                var previous = tiles[i].Destination;
                if ((previous.Top == area.Top && previous.Height == area.Height &&
                     (previous.Right == area.Left || previous.Left == area.Right)) ||
                    (previous.Left == area.Left && previous.Width == area.Width &&
                     (previous.Bottom == area.Top || previous.Top == area.Bottom)))
                {
                    area = Rectangle.Union(previous, area);
                    tiles[i] = tiles[--count];
                    i = -1;
                }
            }
            tiles[count++] = new Tile { Destination = area, Alpha = alpha };
        }
    }

    public sealed partial class Overlay
    {
        // Every tile mirrors the same source HWND. The first uses the ordinary
        // registration, so the overlay and dock always have one z-order anchor.
        private sealed class RegionTiles
        {
            private readonly IntPtr[] extra = new IntPtr[OverlayRegions.Capacity - 1];
            private readonly OverlayRegions.Tile[] tiles = new OverlayRegions.Tile[OverlayRegions.Capacity];
            private readonly OverlayRegions.Tile[] applied = new OverlayRegions.Tile[OverlayRegions.Capacity];
            private OverlayRegions previous;
            private Rectangle relativeClient;
            private int active;

            internal bool Apply(Overlay owner, OverlayRegions look, Rectangle client, Rectangle position,
                Rectangle crop, bool remap)
            {
                var relative = client;
                relative.Offset(-position.X, -position.Y);
                if (!remap && relative == relativeClient && previous.Matches(look)) return true;
                int count = look.Layout(client, position, crop, tiles);
                if (count == 0) return false;
                for (int i = 0; i < count; i++)
                {
                    // A slider normally changes just its own alpha. Leave
                    // every unaffected DWM registration and transform alone.
                    if (!remap && i < active && tiles[i].Alpha == applied[i].Alpha &&
                        tiles[i].Destination == applied[i].Destination && tiles[i].Source == applied[i].Source) continue;
                    if (i > 0 && extra[i - 1] == IntPtr.Zero)
                        CheckDwm("DwmRegisterThumbnail", DwmRegisterThumbnail(owner.Handle, owner.source, out extra[i - 1]));
                    var props = new ThumbnailProperties {
                        Flags = 31, Destination = new Rect(tiles[i].Destination), Source = new Rect(tiles[i].Source),
                        Opacity = tiles[i].Alpha, Visible = 1, ClientOnly = 1
                    };
                    CheckDwm("DwmUpdateThumbnailProperties",
                        DwmUpdateThumbnailProperties(i == 0 ? owner.thumbnail : extra[i - 1], ref props));
                    applied[i] = tiles[i];
                }
                if (count < active) ReleaseFrom(count - 1);
                active = count;
                relativeClient = relative;
                previous = look;
                return true;
            }

            internal void ReleaseFrom(int index)
            {
                for (int i = index; i < extra.Length && extra[i] != IntPtr.Zero; i++)
                {
                    DwmUnregisterThumbnail(extra[i]);
                    extra[i] = IntPtr.Zero;
                }
            }
        }

        private void ReleaseTiles()
        {
            if (regionTiles == null) return;
            regionTiles.ReleaseFrom(0);
            regionTiles = null;
        }
    }
}
