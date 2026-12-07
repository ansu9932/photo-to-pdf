using ImageMagick;

namespace PhotoToPdf.Engine;

public sealed record InputFormat(string Name, MagickFormat? Decoder, bool PreserveLineArt = false);

public sealed record InputFile(string FullPath, InputFormat Format, long Size)
{
    public string Name => Path.GetFileName(FullPath);

    private static readonly Dictionary<string, InputFormat> Formats = BuildFormats();
    public static string FileFilter { get; } =
        "Photos and PDF files|" + string.Join(";", Formats.Keys.Select(ext => "*" + ext)) + "|All files|*.*";

    private static Dictionary<string, InputFormat> BuildFormats()
    {
        var formats = new Dictionary<string, InputFormat>(StringComparer.OrdinalIgnoreCase);
        void Register(InputFormat format, params string[] extensions)
        {
            foreach (var extension in extensions)
                formats.Add("." + extension, format);
        }
        Register(new("JPEG", MagickFormat.Jpeg), "jpg", "jpeg", "jfif", "jpe");
        Register(new("PNG", MagickFormat.Png, true), "png", "apng");
        Register(new("WebP", MagickFormat.WebP), "webp");
        Register(new("HEIC", MagickFormat.Heic), "heic", "heif", "hif");
        Register(new("AVIF", MagickFormat.Avif), "avif");
        Register(new("TIFF", MagickFormat.Tiff, true), "tif", "tiff");
        Register(new("BMP", MagickFormat.Bmp, true), "bmp");
        Register(new("GIF", MagickFormat.Gif, true), "gif");
        Register(new("JPEG XL", MagickFormat.Jxl), "jxl");
        Register(new("JPEG 2000", MagickFormat.Jp2), "jp2", "jpx");
        Register(new("Camera RAW", MagickFormat.Dng),
            "dng", "cr2", "cr3", "nef", "arw", "orf", "raf", "rw2", "pef");
        Register(new("PDF", null), "pdf");
        return formats;
    }

    public static InputFile FromPath(string path)
    {
        var file = new FileInfo(path);
        if (!Formats.TryGetValue(file.Extension, out var format))
            throw new NotSupportedException("Choose a supported photo or PDF file.");
        if (!file.Exists)
            throw new FileNotFoundException("The file could not be found.", file.FullName);
        return new(file.FullName, format, file.Length);
    }
}
