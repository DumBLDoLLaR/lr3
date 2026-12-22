using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;

record DepthMap(int Width, int Height, double[] Samples);
record struct Face(int A, int B, int C);
record Mesh(List<Vector3> Vertices, List<Face> Faces, Vector3[] Normals);

static class Geometry
{
    public static DepthMap ReadMap(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        var matches = new HashSet<(int Height, int Width, int Offset, bool Little)>();
        foreach (bool little in new[] { true, false })
        foreach (int size in new[] { 2, 4, 8 })
        {
            int offset = 2 * size;
            if (bytes.Length < offset || (bytes.Length - offset) % 8 != 0) continue;
            var h = bytes.AsSpan(0, size);
            var w = bytes.AsSpan(size, size);
            int length = (bytes.Length - offset) / 8;
            CheckHeader(ReadUnsigned(h, little), ReadUnsigned(w, little));
            if (size == 8) CheckHeader(ReadDouble(h, little), ReadDouble(w, little));

            void CheckHeader(double height, double width)
            {
                if (height >= 2 && height <= length && width >= 2 && width <= length &&
                    Math.Truncate(height) == height && Math.Truncate(width) == width &&
                    (long)height * (long)width == length)
                    matches.Add(((int)height, (int)width, offset, little));
            }
        }

        if (matches.Count != 1)
            throw new InvalidDataException("Invalid or ambiguous DAT header.");
        var (height, width, header, order) = matches.Single();
        var values = new double[height * width];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = ReadDouble(bytes.AsSpan(header + 8*i), order);
            if (!double.IsFinite(values[i]) || Math.Abs(values[i]) > 1e12)
                throw new InvalidDataException("Unsupported depth value.");
        }
        return new DepthMap(width, height, values);
    }

    static ulong ReadUnsigned(ReadOnlySpan<byte> word, bool little) => (word.Length, little) switch
    {
        (2, true) => BinaryPrimitives.ReadUInt16LittleEndian(word),
        (2, false) => BinaryPrimitives.ReadUInt16BigEndian(word),
        (4, true) => BinaryPrimitives.ReadUInt32LittleEndian(word),
        (4, false) => BinaryPrimitives.ReadUInt32BigEndian(word),
        (8, true) => BinaryPrimitives.ReadUInt64LittleEndian(word),
        _ => BinaryPrimitives.ReadUInt64BigEndian(word)
    };

    static double ReadDouble(ReadOnlySpan<byte> word, bool little) =>
        little ? BinaryPrimitives.ReadDoubleLittleEndian(word) :
                 BinaryPrimitives.ReadDoubleBigEndian(word);

    public static Mesh Triangulate(DepthMap map)
    {
        var indices = new int[map.Samples.Length];
        Array.Fill(indices, -1);
        var vertices = new List<Vector3>();
        var faces = new List<Face>();

        for (int i = 0; i < indices.Length; i++)
        {
            if (map.Samples[i] == 0) continue;
            indices[i] = vertices.Count;
            vertices.Add(new Vector3(i % map.Width, -(i / map.Width), (float)map.Samples[i]));
        }

        Span<int> corners = stackalloc int[4];
        Span<int> polygon = stackalloc int[4];
        for (int y = 0; y + 1 < map.Height; y++)
        for (int x = 0; x + 1 < map.Width; x++)
        {
            int i = y * map.Width + x;
            corners[0] = indices[i];
            corners[1] = indices[i + map.Width];
            corners[2] = indices[i + map.Width + 1];
            corners[3] = indices[i + 1];

            int count = 0;
            foreach (int corner in corners)
                if (corner >= 0) polygon[count++] = corner;
            if (count == 4 &&
                MathF.Abs(vertices[polygon[1]].Z - vertices[polygon[3]].Z) <
                MathF.Abs(vertices[polygon[0]].Z - vertices[polygon[2]].Z))
            {
                faces.Add(new Face(polygon[0], polygon[1], polygon[3]));
                faces.Add(new Face(polygon[1], polygon[2], polygon[3]));
            }
            else
            {
                for (int j = 1; j + 1 < count; j++)
                    faces.Add(new Face(polygon[0], polygon[j], polygon[j + 1]));
            }
        }

        if (faces.Count == 0) throw new InvalidDataException("The map contains no triangles.");
        var normals = new Vector3[vertices.Count];
        foreach (Face face in faces)
        {
            var a = vertices[face.A];
            var n = Vector3.Cross(vertices[face.B] - a, vertices[face.C] - a);
            normals[face.A] += n;
            normals[face.B] += n;
            normals[face.C] += n;
        }
        for (int i = 0; i < normals.Length; i++) normals[i] = Unit(normals[i]);
        return new Mesh(vertices, faces, normals);
    }

    public static Vector3 Unit(Vector3 vector) =>
        vector == Vector3.Zero ? vector : Vector3.Normalize(vector);

    public static void SaveMesh(string path, string format, Mesh mesh)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = new StreamWriter(path, false, Encoding.ASCII);
        switch (format)
        {
            case "obj":
                writer.WriteLine("o DepthSurface");
                foreach (var v in mesh.Vertices) writer.WriteLine("v " + Components(v));
                foreach (var n in mesh.Normals) writer.WriteLine("vn " + Components(n));
                foreach (var (a,b,c) in mesh.Faces)
                    writer.WriteLine($"f {a+1}//{a+1} {b+1}//{b+1} {c+1}//{c+1}");
                break;
            case "ply":
                writer.WriteLine("ply\nformat ascii 1.0");
                writer.WriteLine($"element vertex {mesh.Vertices.Count}");
                writer.WriteLine("property float x\nproperty float y\nproperty float z");
                writer.WriteLine($"element face {mesh.Faces.Count}");
                writer.WriteLine("property list uchar int vertex_indices\nend_header");
                foreach (var v in mesh.Vertices) writer.WriteLine(Components(v));
                foreach (var (a,b,c) in mesh.Faces) writer.WriteLine($"3 {a} {b} {c}");
                break;
            case "stl":
                writer.WriteLine("solid depth_surface");
                foreach (var (a,b,c) in mesh.Faces)
                {
                    var p = mesh.Vertices[a];
                    var q = mesh.Vertices[b];
                    var r = mesh.Vertices[c];
                    var n = Unit(Vector3.Cross(q - p, r - p));
                    writer.WriteLine("  facet normal " + Components(n));
                    writer.WriteLine("    outer loop");
                    writer.WriteLine("      vertex " + Components(p));
                    writer.WriteLine("      vertex " + Components(q));
                    writer.WriteLine("      vertex " + Components(r));
                    writer.WriteLine("    endloop\n  endfacet");
                }
                writer.WriteLine("endsolid depth_surface");
                break;
        }
    }

    static string Components(Vector3 v) =>
        string.Create(CultureInfo.InvariantCulture, $"{v.X:R} {v.Y:R} {v.Z:R}");
}
