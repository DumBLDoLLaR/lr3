using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

record InputOptions(string FileName);
record OutputOptions(string FileName, string Format, string BmpFile);
record ReflectionOptions(string Name, float[] BaseColor, float Ambient,
    float Diffuse, float Specular, float Shininess, float RoughnessDeg);
record LightOptions(float[] Direction, float[] Color, float Intensity);
record CameraOptions(float[] Direction, float[] Up, int Width, int Height);
record Settings(InputOptions Input, OutputOptions Output,
    ReflectionOptions ReflectionModel, LightOptions Light, CameraOptions Camera);

static class Program
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length != 1)
                throw new ArgumentException("Usage: Lab4 <config.json>");

            string file = Path.GetFullPath(args[0]);
            string folder = Path.GetDirectoryName(file)!;
            var options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
                RespectRequiredConstructorParameters = true,
                RespectNullableAnnotations = true,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            };
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(file), options)
                ?? throw new InvalidDataException("Empty configuration.");

            string source = Path.GetFullPath(settings.Input.FileName, folder);
            string meshFile = Path.GetFullPath(settings.Output.FileName, folder);
            string bmpFile = Path.GetFullPath(settings.Output.BmpFile, folder);
            string format = settings.Output.Format;
            if (format is not ("obj" or "ply" or "stl"))
                throw new ArgumentException("Mesh format must be obj, ply or stl.");
            if (!HasExtension(meshFile, format) || !HasExtension(bmpFile, "bmp"))
                throw new ArgumentException("Output file extension does not match the format.");
            if (source.Equals(meshFile, StringComparison.OrdinalIgnoreCase) ||
                source.Equals(bmpFile, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Output would overwrite the source.");

            var r = settings.ReflectionModel;
            var model = r.Name switch
            {
                "lambert" => Reflection.Lambert,
                "blinn_phong" => Reflection.BlinnPhong,
                "oren_nayar" => Reflection.OrenNayar,
                _ => throw new ArgumentException("Unknown reflection model.")
            };
            var material = new Material(model, Color(r.BaseColor, "base_color"),
                Range(r.Ambient, 0, 1, "ambient"), Range(r.Diffuse, 0, 1, "diffuse"),
                Range(r.Specular, 0, 1, "specular"), Range(r.Shininess, 1, 1000, "shininess"),
                Range(r.RoughnessDeg, 0, 90, "roughness_deg") * MathF.PI / 180);
            var l = settings.Light;
            var light = new Light(Direction(l.Direction, "light.direction"), Color(l.Color, "color"),
                Range(l.Intensity, 0, 10, "intensity"));
            var c = settings.Camera;
            var camera = new Camera(Direction(c.Direction, "camera.direction"),
                Direction(c.Up, "camera.up"), c.Width, c.Height);
            Range(camera.Width, 64, 4096, "width");
            Range(camera.Height, 64, 4096, "height");
            if (Vector3.Cross(camera.Up, camera.Direction).LengthSquared() < 1e-10f)
                throw new ArgumentException("Camera direction is parallel to up.");

            var map = Geometry.ReadMap(source);
            var mesh = Geometry.Triangulate(map);
            var image = Renderer.Render(mesh, camera, light, material);
            Geometry.SaveMesh(meshFile, format, mesh);
            Renderer.SaveBmp(bmpFile, image);
            Console.WriteLine($"{map.Width} x {map.Height}, {mesh.Vertices.Count} vertices, " +
                $"{mesh.Faces.Count} triangles; {r.Name}, {image.Width} x {image.Height} BMP.");
            return 0;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or JsonException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    static bool HasExtension(string file, string ext) =>
        Path.GetExtension(file).Equals("." + ext, StringComparison.OrdinalIgnoreCase);

    static float Range(float value, float min, float max, string field)
    {
        if (!float.IsFinite(value) || value < min || value > max)
            throw new ArgumentException($"Out of range: {field}.");
        return value;
    }

    static Vector3 Color(float[] rgb, string field)
    {
        if (rgb.Length != 3)
            throw new ArgumentException($"Expected three components: {field}.");
        return new Vector3(Range(rgb[0], 0, 1, field), Range(rgb[1], 0, 1, field),
            Range(rgb[2], 0, 1, field));
    }

    static Vector3 Direction(float[] xyz, string field)
    {
        if (xyz.Length != 3 || xyz.Any(v => !float.IsFinite(v)))
            throw new ArgumentException($"Expected finite vector: {field}.");
        float scale = xyz.Max(v => MathF.Abs(v));
        if (scale == 0) throw new ArgumentException($"Zero direction: {field}.");
        return Vector3.Normalize(new Vector3(xyz[0]/scale, xyz[1]/scale, xyz[2]/scale));
    }
}
