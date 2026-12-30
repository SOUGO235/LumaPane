// Rebuild the vector app mark into an ICO using the same WPF geometry as the window header.
using System;
using System.Collections.Generic;
using System.IO;
using System.Resources;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class MakeIcon
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 1)
        {
            // Framework WPF loads local font families through the application
            // resource table. Keys are case-normalized by the pack URI loader.
            using (var resources = new ResourceWriter(args[1]))
            {
                foreach (var name in new[] { "GoogleSans-Regular.ttf", "GoogleSans-SemiBold.ttf" })
                {
                    string file = "assets/fonts/" + name;
                    resources.AddResource(file.ToLowerInvariant(), File.OpenRead(file), true);
                }
            }
        }
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var layers = new List<byte[]>();
        foreach (int size in sizes)
        {
            var visual = new DrawingVisual();
            using (var canvas = visual.RenderOpen())
            {
                canvas.PushTransform(new ScaleTransform(size / 40.0, size / 40.0));
                canvas.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(245, 247, 255)), null,
                    new Rect(0, 0, 40, 40), 10, 10);
                canvas.PushTransform(new TranslateTransform(4.5, 4));
                Shape(canvas, "#8CA5FF", "M1,13 Q1,10 4,9 L17,3 Q21,1 21,5 L21,19 Q21,22 18,23 L5,29 Q1,31 1,27 Z");
                Shape(canvas, "#3159DA", "M10,13 Q10,10 13,9 L26,3 Q30,1 30,5 L30,19 Q30,22 27,23 L14,29 Q10,31 10,27 Z");
                Shape(canvas, "#172E80", "M10,23 Q16,15 21,15 L21,19 Q21,22 18,23 L10,27 Z");
                canvas.Pop();
                canvas.Pop();
            }
            var image = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            image.Render(visual);
            using (var stream = new MemoryStream())
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(image));
                enc.Save(stream);
                layers.Add(stream.ToArray());
            }
        }
        using (var file = new BinaryWriter(File.Create(args[0])))
        {
            file.Write((ushort)0); file.Write((ushort)1); file.Write((ushort)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            for (int i = 0; i < sizes.Length; i++)
            {
                file.Write((byte)(sizes[i] & 255)); file.Write((byte)(sizes[i] & 255));
                file.Write((ushort)0); file.Write((ushort)1); file.Write((ushort)32);
                file.Write(layers[i].Length); file.Write(offset);
                offset += layers[i].Length;
            }
            foreach (var layer in layers) file.Write(layer);
        }
    }

    static void Shape(DrawingContext context, string color, string path)
    {
        context.DrawGeometry(new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)), null, Geometry.Parse(path));
    }
}
