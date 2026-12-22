using System.Buffers.Binary;
using System.Numerics;
using System.Text;
record Map(int Height, int Width, double[] Depth);
record Face(int A, int B, int C);
record Mesh(List<Vector3> Vertices, List<Face> Faces);
static class Program
{
    static void Main(string[] args)
    {
        if (args is ["--control", var output])
        {
            WriteControl(output);
            return;
        }
        if (args.Length is < 2 or > 3)
        {
            Console.Error.WriteLine("Usage: DepthObj input.dat output.obj [preview.ppm]");
            Environment.ExitCode = 2;
            return;
        }
        Map map = ReadMap(args[0]);
        Mesh mesh = Triangulate(map);
        WriteObj(args[1], mesh);
        if (args.Length == 3)
            Preview.Save(args[2], mesh);
        Console.WriteLine($"Map: {map.Width}x{map.Height}");
        Console.WriteLine($"Vertices: {mesh.Vertices.Count}; faces: {mesh.Faces.Count}");
    }
    static Map ReadMap(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        var headers = new HashSet<(int H, int W, int Offset)>();
        // Dimensions may be unsigned integers or doubles in the DAT header.
        foreach (int size in new[] { 2, 4, 8 })
        {
            if (bytes.Length < 2 * size) continue;
            for (int mode = 0; mode < (size == 8 ? 2 : 1); mode++)
            {
                double h = Dimension(bytes.AsSpan(0, size), mode);
                double w = Dimension(bytes.AsSpan(size, size), mode);
                if (!double.IsFinite(h) || !double.IsFinite(w)) continue;
                if (h < 2 || w < 2 || h > int.MaxValue || w > int.MaxValue) continue;
                if (Math.Truncate(h) != h || Math.Truncate(w) != w) continue;
                if (h * w * 8 + 2 * size == bytes.Length)
                    headers.Add(((int)h, (int)w, 2 * size));
            }
        }
        if (headers.Count != 1)
            throw new InvalidDataException("Invalid or ambiguous DAT header.");
        var (height, width, offset) = headers.Single();
        var depth = new double[height * width];
        for (int i = 0; i < depth.Length; i++)
            depth[i] = BinaryPrimitives.ReadDoubleLittleEndian(bytes.AsSpan(offset + 8*i));
        return new Map(height, width, depth);
    }
    static double Dimension(ReadOnlySpan<byte> field, int mode) => field.Length switch
    {
        2 => BinaryPrimitives.ReadUInt16LittleEndian(field),
        4 => BinaryPrimitives.ReadUInt32LittleEndian(field),
        8 when mode == 0 => BinaryPrimitives.ReadUInt64LittleEndian(field),
        _ => BinaryPrimitives.ReadDoubleLittleEndian(field)
    };
    static Mesh Triangulate(Map map)
    {
        var vertices = new List<Vector3>();
        var faces = new List<Face>();
        var index = new int[map.Depth.Length];
        Array.Fill(index, -1);
        int w = map.Width;
        for (int i = 0; i < map.Depth.Length; i++)
        {
            float z = (float)map.Depth[i];
            if (!float.IsFinite(z) || z == 0) continue;
            index[i] = vertices.Count;
            vertices.Add(new Vector3(i % w, -(i / w), z));
        }
        Span<int> corners = stackalloc int[4];
        for (int y = 0; y < map.Height - 1; y++)
        for (int x = 0; x < w - 1; x++)
        {
            int i = y*w + x;
            corners[0] = index[i];
            corners[1] = index[i+w];
            corners[2] = index[i+w+1];
            corners[3] = index[i+1];
            int count = 0;
            foreach (int id in corners)
                if (id >= 0) corners[count++] = id;
            if (count == 4 &&
                Math.Abs(vertices[corners[0]].Z - vertices[corners[2]].Z) >
                Math.Abs(vertices[corners[1]].Z - vertices[corners[3]].Z))
                (corners[0], corners[1], corners[2], corners[3]) =
                    (corners[1], corners[2], corners[3], corners[0]);
            for (int k = 1; k + 1 < count; k++)
                faces.Add(new Face(corners[0], corners[k], corners[k+1]));
        }
        if (faces.Count == 0)
            throw new InvalidDataException("The map does not contain a surface.");
        return new Mesh(vertices, faces);
    }
    static void WriteObj(string path, Mesh mesh)
    {
        using var writer = new StreamWriter(path, false, Encoding.ASCII);
        writer.WriteLine("# Depth map, variant 5");
        writer.WriteLine("o DepthSurface");
        foreach (var v in mesh.Vertices)
            writer.WriteLine(FormattableString.Invariant($"v {v.X:R} {v.Y:R} {v.Z:R}"));
        foreach (var f in mesh.Faces)
            writer.WriteLine(FormattableString.Invariant($"f {f.A+1} {f.B+1} {f.C+1}"));
    }
    static void WriteControl(string path)
    {
        const int h = 82, w = 112;
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write(h);
        writer.Write(w);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double u = (x-54)/39.0, v = (y-37)/26.0;
            double q = 1.0 - u*u - v*v;
            writer.Write(q > 1e-12 ? 28.0 * Math.Sqrt(q) : 0.0);
        }
    }
}
