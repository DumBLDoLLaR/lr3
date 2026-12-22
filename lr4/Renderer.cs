using System.Numerics;

enum Reflection { Lambert, BlinnPhong, OrenNayar }
record Material(Reflection Model, Vector3 Base, float Ambient, float Diffuse,
    float Specular, float Shininess, float Roughness);
record Light(Vector3 Direction, Vector3 Color, float Intensity);
record Camera(Vector3 Direction, Vector3 Up, int Width, int Height);
record Frame(int Width, int Height, byte[] Rgb);

static class Renderer
{
    public static Frame Render(Mesh mesh, Camera camera, Light light, Material material)
    {
        var points = Project(mesh, camera);
        int width = camera.Width, height = camera.Height;
        var rgb = new byte[width * height * 3];
        var depth = new float[width * height];
        Array.Fill(depth, float.NegativeInfinity);
        for (int i = 0; i < rgb.Length; i += 3)
        {
            rgb[i] = 241;
            rgb[i + 1] = 244;
            rgb[i + 2] = 248;
        }

        foreach (var (ia,ib,ic) in mesh.Faces)
        {
            var a = points[ia];
            var b = points[ib];
            var c = points[ic];
            float area = Edge(a, b, c.X, c.Y);
            if (MathF.Abs(area) < 1e-6f) continue;
            int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X,c.X))));
            int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y,c.Y))));
            int x1 = Math.Min(width-1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X,c.X))));
            int y1 = Math.Min(height-1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y,c.Y))));

            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float wa = Edge(b, c, x+.5f, y+.5f) / area;
                float wb = Edge(c, a, x+.5f, y+.5f) / area;
                float wc = 1 - wa - wb;
                if (MathF.Min(wa, MathF.Min(wb, wc)) < -1e-6f) continue;
                float z = a.Z * wa + b.Z * wb + c.Z * wc;
                int i = y * width + x;
                if (z <= depth[i]) continue;
                depth[i] = z;
                Vector3 n = Geometry.Unit(mesh.Normals[ia] * wa +
                    mesh.Normals[ib] * wb + mesh.Normals[ic] * wc);
                Vector3 color = Shade(n, camera.Direction, light, material);
                rgb[3*i] = Srgb(color.X);
                rgb[3*i + 1] = Srgb(color.Y);
                rgb[3*i + 2] = Srgb(color.Z);
            }
        }
        return new Frame(width, height, rgb);
    }

    static Vector3[] Project(Mesh mesh, Camera camera)
    {
        Vector3 u = Vector3.Normalize(Vector3.Cross(camera.Up, camera.Direction));
        Vector3 v = Vector3.Cross(camera.Direction, u);
        var projected = new Vector3[mesh.Vertices.Count];
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);

        for (int i = 0; i < projected.Length; i++)
        {
            Vector3 p = mesh.Vertices[i];
            projected[i] = new(Vector3.Dot(p,u), Vector3.Dot(p,v), Vector3.Dot(p,camera.Direction));
            min = Vector3.Min(min, projected[i]);
            max = Vector3.Max(max, projected[i]);
        }
        Vector3 size = max - min;
        Vector3 center = min + size / 2;
        float scale = 0.88f * MathF.Min(camera.Width / size.X, camera.Height / size.Y);
        for (int i = 0; i < projected.Length; i++)
        {
            Vector3 p = projected[i];
            projected[i] = new(camera.Width/2f + (p.X-center.X)*scale,
                camera.Height/2f - (p.Y-center.Y)*scale, p.Z);
        }
        return projected;
    }

    static float Edge(Vector3 a, Vector3 b, float x, float y) =>
        (b.X-a.X) * (y-a.Y) - (b.Y-a.Y) * (x-a.X);

    static Vector3 Shade(Vector3 n, Vector3 v, Light light, Material material)
    {
        Vector3 l = light.Direction;
        float nl = Math.Clamp(Vector3.Dot(n, l), 0, 1);
        float nv = Math.Clamp(Vector3.Dot(n, v), 0, 1);
        float diffuse = nl, specular = 0;

        if (nl > 0 && nv > 0 && material.Model == Reflection.BlinnPhong)
        {
            Vector3 h = Geometry.Unit(l + v);
            float cos = Math.Clamp(Vector3.Dot(n, h), 0, 1);
            specular = material.Specular * MathF.Pow(cos, material.Shininess);
        }
        if (nl > 0 && nv > 0 && material.Model == Reflection.OrenNayar)
            diffuse = OrenNayar(n, l, v, nl, nv, material.Roughness);

        return material.Base * material.Ambient + light.Intensity * light.Color *
            (material.Base * (material.Diffuse * diffuse) + new Vector3(specular));
    }

    static float OrenNayar(Vector3 n, Vector3 l, Vector3 v, float nl, float nv, float sigma)
    {
        float s = sigma * sigma;
        float a = 1 - 0.5f * s / (s + 0.33f);
        float b = 0.45f * s / (s + 0.09f);
        float farCos = MathF.Min(nl, nv), nearCos = MathF.Max(nl, nv);
        float sinAlpha = MathF.Sqrt(MathF.Max(0, 1 - farCos*farCos));
        float tanBeta = MathF.Sqrt(MathF.Max(0, 1 - nearCos*nearCos)) / nearCos;
        Vector3 tl = Geometry.Unit(l - n * nl);
        Vector3 tv = Geometry.Unit(v - n * nv);
        float azimuth = Math.Clamp(Vector3.Dot(tl, tv), 0, 1);
        return nl * (a + b * azimuth * sinAlpha * tanBeta);
    }

    static byte Srgb(float value)
    {
        float x = Math.Clamp(value, 0, 1);
        float y = x <= .0031308f ? 12.92f*x : 1.055f*MathF.Pow(x, 1f/2.4f)-.055f;
        return (byte)MathF.Round(y * 255);
    }

    public static void SaveBmp(string path, Frame frame)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = new BinaryWriter(File.Create(path));
        int stride = (frame.Width * 3 + 3) & ~3;
        int dataSize = stride * frame.Height;
        file.Write((ushort)0x4D42);        // BM, BITMAPFILEHEADER
        file.Write(54 + dataSize);
        file.Write(0);
        file.Write(54);
        file.Write(40);                   // BITMAPINFOHEADER
        file.Write(frame.Width);
        file.Write(frame.Height);
        file.Write((ushort)1);
        file.Write((ushort)24);
        file.Write(0);                    // BI_RGB
        file.Write(dataSize);
        file.Write(2835);
        file.Write(2835);
        file.Write(0);
        file.Write(0);
        var row = new byte[stride];
        for (int y = frame.Height - 1; y >= 0; y--)
        {
            for (int x = 0; x < frame.Width; x++)
            {
                int i = 3 * (y * frame.Width + x);
                row[3*x] = frame.Rgb[i+2];
                row[3*x+1] = frame.Rgb[i+1];
                row[3*x+2] = frame.Rgb[i];
            }
            file.Write(row);
        }
    }
}
