using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;

namespace PhotoToPdf;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var fonts = new AppFonts();
        using var window = new MainForm(fonts.Family, args);
        Application.Run(window);
    }
}

internal static class Assets
{
    public static Stream Open(string file) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream($"PhotoToPdf.Assets.{file}")
        ?? throw new InvalidOperationException($"Application resource missing: {file}.");
}

internal sealed class AppFonts : IDisposable
{
    private readonly PrivateFontCollection fonts = new();
    private readonly List<(IntPtr Buffer, IntPtr GdiFont)> handles = [];
    public FontFamily Family { get; }

    public AppFonts()
    {
        foreach (var name in new[] { "Barlow-Regular.ttf", "Barlow-Bold.ttf" })
        {
            using var source = Assets.Open(name);
            using var buffer = new MemoryStream();
            source.CopyTo(buffer);
            var bytes = buffer.ToArray();
            var memory = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, memory, bytes.Length);
            uint count = 0;
            var handle = AddFontMemResourceEx(memory, (uint)bytes.Length, IntPtr.Zero, ref count);
            handles.Add((memory, handle));
            fonts.AddMemoryFont(memory, bytes.Length);
        }
        Family = fonts.Families[0];
    }

    public void Dispose()
    {
        Family.Dispose();
        fonts.Dispose();
        foreach (var (buffer, gdiFont) in handles)
        {
            if (gdiFont != IntPtr.Zero) RemoveFontMemResourceEx(gdiFont);
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr AddFontMemResourceEx(IntPtr data, uint size, IntPtr reserved, ref uint count);
    [DllImport("gdi32.dll")]
    private static extern bool RemoveFontMemResourceEx(IntPtr handle);
}
