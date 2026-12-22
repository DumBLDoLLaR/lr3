using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
static class Preview
{
    const string Lib = "/System/Library/Frameworks/OpenGL.framework/OpenGL";
    const int W = 960, H = 660;
    const uint Framebuffer = 0x8D40, Renderbuffer = 0x8D41;
    [DllImport(Lib)] static extern int CGLChoosePixelFormat(
        int[] attrs, out IntPtr format, out int count);
    [DllImport(Lib)] static extern int CGLCreateContext(
        IntPtr format, IntPtr share, out IntPtr context);
    [DllImport(Lib)] static extern int CGLSetCurrentContext(IntPtr context);
    [DllImport(Lib)] static extern int CGLDestroyPixelFormat(IntPtr format);
    [DllImport(Lib)] static extern int CGLDestroyContext(IntPtr context);
    [DllImport(Lib)] static extern void glGenFramebuffersEXT(int n, out uint id);
    [DllImport(Lib)] static extern void glBindFramebufferEXT(uint target, uint id);
    [DllImport(Lib)] static extern void glGenRenderbuffersEXT(int n, out uint id);
    [DllImport(Lib)] static extern void glBindRenderbufferEXT(uint target, uint id);
    [DllImport(Lib)] static extern void glRenderbufferStorageEXT(
        uint target, uint format, int width, int height);
    [DllImport(Lib)] static extern void glFramebufferRenderbufferEXT(
        uint target, uint slot, uint renderbuffer, uint id);
    [DllImport(Lib)] static extern uint glCheckFramebufferStatusEXT(uint target);
    [DllImport(Lib)] static extern void glViewport(int x, int y, int w, int h);
    [DllImport(Lib)] static extern void glClearColor(float r, float g, float b, float a);
    [DllImport(Lib)] static extern void glClear(uint mask);
    [DllImport(Lib)] static extern void glEnable(uint capability);
    [DllImport(Lib)] static extern void glMatrixMode(uint matrix);
    [DllImport(Lib)] static extern void glLoadIdentity();
    [DllImport(Lib)] static extern void glOrtho(
        double left, double right, double bottom, double top, double near, double far);
    [DllImport(Lib)] static extern void glLightfv(uint light, uint name, float[] value);
    [DllImport(Lib)] static extern void glRotatef(float angle, float x, float y, float z);
    [DllImport(Lib)] static extern void glTranslatef(float x, float y, float z);
    [DllImport(Lib)] static extern void glColor3f(float r, float g, float b);
    [DllImport(Lib)] static extern void glBegin(uint primitive);
    [DllImport(Lib)] static extern void glEnd();
    [DllImport(Lib)] static extern void glNormal3f(float x, float y, float z);
    [DllImport(Lib)] static extern void glVertex3f(float x, float y, float z);
    [DllImport(Lib)] static extern void glPixelStorei(uint name, int value);
    [DllImport(Lib)] static extern void glReadPixels(
        int x, int y, int width, int height, uint format, uint type, [Out] byte[] pixels);
    [DllImport(Lib)] static extern uint glGetError();
    [DllImport(Lib)] static extern IntPtr glGetString(uint name);
    public static void Save(string path, Mesh mesh)
    {
        int check = CGLChoosePixelFormat(new[] { 5, 12, 24, 0 },
                                         out IntPtr format, out int count);
        if (check != 0 || count == 0)
            throw new InvalidOperationException($"CGLChoosePixelFormat: {check}");
        int err = CGLCreateContext(format, IntPtr.Zero, out IntPtr context);
        CGLDestroyPixelFormat(format);
        if (err != 0)
            throw new InvalidOperationException($"CGLCreateContext: {err}");
        try
        {
            if (CGLSetCurrentContext(context) != 0)
                throw new InvalidOperationException("CGLSetCurrentContext failed.");
            SetupFramebuffer();
            Draw(mesh);
            var pixels = new byte[W*H*3];
            glPixelStorei(0x0D05, 1);
            glReadPixels(0, 0, W, H, 0x1907, 0x1401, pixels);
            if (glGetError() != 0) throw new InvalidOperationException("OpenGL error");
            using var image = File.Create(path);
            image.Write(Encoding.ASCII.GetBytes($"P6\n{W} {H}\n255\n"));
            for (int y = H-1; y >= 0; y--)
                image.Write(pixels, y*W*3, W*3);
            Console.WriteLine("OpenGL " + Marshal.PtrToStringAnsi(glGetString(0x1F02)));
        }
        finally
        {
            CGLSetCurrentContext(IntPtr.Zero);
            CGLDestroyContext(context);
        }
    }
    static void SetupFramebuffer()
    {
        glGenFramebuffersEXT(1, out uint fbo);
        glBindFramebufferEXT(Framebuffer, fbo);
        AddBuffer(0x8CE0, 0x8058); // Color attachment, RGBA8
        AddBuffer(0x8D00, 0x81A6); // Depth attachment, 24 bits
        if (glCheckFramebufferStatusEXT(Framebuffer) != 0x8CD5)
            throw new InvalidOperationException("Incomplete framebuffer.");
    }
    static void AddBuffer(uint slot, uint format)
    {
        glGenRenderbuffersEXT(1, out uint buffer);
        glBindRenderbufferEXT(Renderbuffer, buffer);
        glRenderbufferStorageEXT(Renderbuffer, format, W, H);
        glFramebufferRenderbufferEXT(Framebuffer, slot, Renderbuffer, buffer);
    }
    static void Draw(Mesh mesh)
    {
        Vector3 min = mesh.Vertices[0], max = min;
        foreach (var v in mesh.Vertices)
        {
            min = Vector3.Min(min, v);
            max = Vector3.Max(max, v);
        }
        var size = max - min;
        var center = (min + max) / 2;
        double span = Math.Max(Math.Max(size.X, size.Y), size.Z) * 0.54;
        double extent = span * W / H;
        glViewport(0, 0, W, H);
        glClearColor(.95f, .96f, .97f, 1);
        glClear(0x4000 | 0x0100);
        glEnable(0x0B71); // Depth test
        glMatrixMode(0x1701);
        glLoadIdentity();
        glOrtho(-extent, extent, -span, span, -4*span, 4*span);
        glMatrixMode(0x1700);
        glLoadIdentity();
        glLightfv(0x4000, 0x1203, new float[] { -1, 1, 2, 0 });
        glEnable(0x0B50);
        glEnable(0x4000);
        glEnable(0x0B57);
        glColor3f(.38f, .58f, .75f);
        glRotatef(-54, 1, 0, 0);
        glRotatef(-19, 0, 0, 1);
        glTranslatef(-center.X, -center.Y, -center.Z);
        glBegin(4); // GL_TRIANGLES
        foreach (var f in mesh.Faces)
        {
            Vector3 a = mesh.Vertices[f.A], b = mesh.Vertices[f.B];
            Vector3 c = mesh.Vertices[f.C];
            Vector3 n = Vector3.Normalize(Vector3.Cross(b-a, c-a));
            glNormal3f(n.X, n.Y, n.Z);
            glVertex3f(a.X, a.Y, a.Z);
            glVertex3f(b.X, b.Y, b.Z);
            glVertex3f(c.X, c.Y, c.Z);
        }
        glEnd();
    }
}
