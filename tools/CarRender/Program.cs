using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

// Uso: CarRender <arquivo.obj> <saida.png> <cor da pintura #RRGGBB> <nariz: +1 ou -1> [tamanho]
// A pintura é o material "grass" do OBJ da Kenney. A câmera fica atrás do carro (vista de trás).
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 4)
        {
            Console.Error.WriteLine("uso: CarRender <obj> <png> <#RRGGBB> <nariz +1|-1> [tamanho]");
            return 2;
        }

        string obj = args[0];
        string outPng = args[1];
        Color body = (Color)ColorConverter.ConvertFromString(args[2]);
        int nose = int.Parse(args[3], CultureInfo.InvariantCulture) >= 0 ? 1 : -1;
        int size = args.Length > 4 ? int.Parse(args[4], CultureInfo.InvariantCulture) : 256;

        Dictionary<string, Color> colors = ReadMtl(Path.ChangeExtension(obj, ".mtl"));
        colors["grass"] = body;
        var meshes = ReadObj(obj, colors);

        var group = new Model3DGroup();
        foreach (var kv in meshes)
        {
            var mat = new DiffuseMaterial(new SolidColorBrush(kv.Key));
            group.Children.Add(new GeometryModel3D(kv.Value, mat) { BackMaterial = mat });
        }

        group.Children.Add(new AmbientLight(Color.FromRgb(95, 95, 100)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(235, 235, 235), new Vector3D(-0.4, -1.0, 0.6)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(90, 90, 95), new Vector3D(0.6, -0.3, -1.0)));

        // Centro do carro e câmera atrás dele, levemente por cima.
        Point3D center = new Point3D(0, 0.16, 0);
        double dist = 2.75; // afastado para o carro não encostar nas bordas
        double elev = 13 * Math.PI / 180;
        var pos = new Point3D(0, center.Y + dist * Math.Sin(elev), center.Z - nose * dist * Math.Cos(elev));
        var camera = new PerspectiveCamera(pos, center - pos, new Vector3D(0, 1, 0), 24);

        var viewport = new Viewport3D { Width = size, Height = size, Camera = camera };
        viewport.Children.Add(new ModelVisual3D { Content = group });
        viewport.Measure(new Size(size, size));
        viewport.Arrange(new Rect(0, 0, size, size));
        viewport.UpdateLayout();

        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(viewport);
        // Recorta até o contorno do carro: a base do PNG é exatamente o contato dos pneus com o chão.
        var pixels = new byte[size * size * 4];
        rtb.CopyPixels(pixels, size * 4, 0);
        int minX = size, minY = size, maxX = -1, maxY = -1;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (pixels[(y * size + x) * 4 + 3] > 8)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }

        BitmapSource output = rtb;
        if (maxX >= 0)
        {
            const int margin = 2;
            var rect = new Int32Rect(Math.Max(0, minX - margin), Math.Max(0, minY - margin),
                Math.Min(size, maxX + margin + 1) - Math.Max(0, minX - margin),
                Math.Min(size, maxY + margin + 1) - Math.Max(0, minY - margin));
            output = new CroppedBitmap(rtb, rect);
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(output));
        using (var fs = File.Create(outPng)) encoder.Save(fs);
        Console.WriteLine("ok: " + outPng + " (" + meshes.Count + " materiais)");
        return 0;
    }

    private static Dictionary<string, Color> ReadMtl(string path)
    {
        var map = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
        string current = null;
        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.Trim();
            if (line.StartsWith("newmtl ", StringComparison.Ordinal))
            {
                current = line.Substring(7).Trim();
            }
            else if (current != null && line.StartsWith("Kd ", StringComparison.Ordinal))
            {
                var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                double r = double.Parse(p[1], CultureInfo.InvariantCulture);
                double g = double.Parse(p[2], CultureInfo.InvariantCulture);
                double b = double.Parse(p[3], CultureInfo.InvariantCulture);
                map[current] = Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
            }
        }

        return map;
    }

    /// <summary>Lê o OBJ: uma malha por material, com normal de face (sombreamento chapado).</summary>
    private static Dictionary<Color, MeshGeometry3D> ReadObj(string path, Dictionary<string, Color> colors)
    {
        var verts = new List<Point3D>();
        var result = new Dictionary<Color, MeshGeometry3D>();
        Color current = Colors.Gray;
        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.Trim();
            if (line.StartsWith("v ", StringComparison.Ordinal))
            {
                var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                verts.Add(new Point3D(
                    double.Parse(p[1], CultureInfo.InvariantCulture),
                    double.Parse(p[2], CultureInfo.InvariantCulture),
                    double.Parse(p[3], CultureInfo.InvariantCulture)));
            }
            else if (line.StartsWith("usemtl ", StringComparison.Ordinal))
            {
                string name = line.Substring(7).Trim();
                current = colors.TryGetValue(name, out Color c) ? c : Colors.Gray;
                if (!result.ContainsKey(current)) result[current] = new MeshGeometry3D();
            }
            else if (line.StartsWith("f ", StringComparison.Ordinal))
            {
                if (!result.ContainsKey(current)) result[current] = new MeshGeometry3D();
                var idx = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)
                    .Select(t => int.Parse(t.Split('/')[0], CultureInfo.InvariantCulture) - 1).ToList();
                var mesh = result[current];
                for (int k = 1; k < idx.Count - 1; k++)
                {
                    Point3D a = verts[idx[0]], b = verts[idx[k]], c = verts[idx[k + 1]];
                    Vector3D n = Vector3D.CrossProduct(b - a, c - a);
                    if (n.LengthSquared > 0) n.Normalize();
                    int start = mesh.Positions.Count;
                    foreach (Point3D p in new[] { a, b, c })
                    {
                        mesh.Positions.Add(p);
                        mesh.Normals.Add(n);
                    }

                    mesh.TriangleIndices.Add(start);
                    mesh.TriangleIndices.Add(start + 1);
                    mesh.TriangleIndices.Add(start + 2);
                }
            }
        }

        return result;
    }
}
