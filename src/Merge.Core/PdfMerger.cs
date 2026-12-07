using ImageMagick;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace PhotoToPdf.Engine;

public sealed record MergeProgress(int Completed, int Total, string Message);

public static class PdfMerger
{
    private const double PointsPerMm = 72 / 25.4;
    private const double Margin = 8 * PointsPerMm;

    public static int Save(IReadOnlyList<InputFile> files, string destination, bool overwrite,
        IProgress<MergeProgress>? progress = null, CancellationToken cancellation = default)
    {
        if (files.Count == 0)
            throw new InvalidOperationException("Add at least one photo or PDF.");
        var output = Path.GetFullPath(destination);
        if (!Path.GetExtension(output).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a file name ending in .pdf.");
        if (files.Any(file => string.Equals(file.FullPath, output, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Choose a different name for the combined PDF. That file is in your list.");

        var temporary = Path.Combine(Path.GetDirectoryName(output)!, $".photo-to-pdf-{Guid.NewGuid():N}.tmp");
        cancellation.ThrowIfCancellationRequested();
        using var document = new PdfDocument();
        document.Info.Title = Path.GetFileNameWithoutExtension(output);
        document.Info.Creator = "Photo to PDF";
        var ownsTemporary = false;
        try
        {
            int pageCount;
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                ownsTemporary = true;
                for (int i = 0; i < files.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var file = files[i];
                    progress?.Report(new(i, files.Count, $"Reading {i + 1} of {files.Count}  ·  {file.Name}"));
                    try
                    {
                        if (file.Format.Decoder is null)
                            AppendPdf(document, file.FullPath, cancellation);
                        else
                            AppendPhoto(document, file, cancellation);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                    {
                        var reason = ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase)
                            ? "This PDF requires a password. Add an unlocked copy to merge its pages."
                            : ex.Message;
                        throw new InvalidDataException($"Could not add {file.Name}.{Environment.NewLine}{reason}", ex);
                    }
                }
                cancellation.ThrowIfCancellationRequested();
                progress?.Report(new(files.Count, files.Count, "Writing the combined PDF…"));
                pageCount = document.PageCount;
                document.Save(stream, false);
                stream.Flush(true);
            }
            cancellation.ThrowIfCancellationRequested();
            File.Move(temporary, output, overwrite);
            ownsTemporary = false;
            return pageCount;
        }
        finally
        {
            if (ownsTemporary)
                File.Delete(temporary);
        }
    }

    private static void AppendPdf(PdfDocument destination, string path, CancellationToken cancellation)
    {
        using var source = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        if (source.PageCount == 0)
            throw new InvalidDataException("The PDF contains no pages.");
        foreach (var page in source.Pages)
        {
            cancellation.ThrowIfCancellationRequested();
            destination.AddPage(page);
        }
    }

    private static void AppendPhoto(PdfDocument destination, InputFile file, CancellationToken cancellation)
    {
        using var input = File.OpenRead(file.FullPath);
        var format = file.Format.Decoder!.Value;
        var pageCount = 1;
        if (format == MagickFormat.Tiff)
        {
            using var directory = new MagickImageCollection();
            directory.Ping(input, new MagickReadSettings { Format = format });
            pageCount = directory.Count;
        }
        if (pageCount == 0)
            throw new InvalidDataException("The image contains no pages.");

        // Keep just one decoded scan in memory at a time, even for a multipage TIFF.
        for (int frame = 0; frame < pageCount; frame++)
        {
            cancellation.ThrowIfCancellationRequested();
            input.Position = 0;
            var settings = new MagickReadSettings { Format = format, FrameIndex = (uint)frame, FrameCount = 1 };
            if (format is MagickFormat.Heic or MagickFormat.Avif)
                settings.SetDefine(MagickFormat.Heic, "primary-image", true);
            using var image = new MagickImage(input, settings);
            AddPhotoPage(destination, image, file.Format.PreserveLineArt);
        }
    }

    private static void AddPhotoPage(PdfDocument destination, MagickImage image, bool preserveLineArt)
    {
        image.AutoOrient();
        var landscape = image.Width > image.Height;
        double pageWidth = (landscape ? 297 : 210) * PointsPerMm;
        double pageHeight = (landscape ? 210 : 297) * PointsPerMm;
        double scale = Math.Min((pageWidth - 2 * Margin) / image.Width, (pageHeight - 2 * Margin) / image.Height);
        double drawWidth = image.Width * scale, drawHeight = image.Height * scale;

        // Sampling above 300 dpi adds bulk without improving ordinary A4 prints.
        const double pixelsPerPoint = 300.0 / 72.0;
        if (image.Width > drawWidth * pixelsPerPoint + 1)
        {
            uint width = (uint)Math.Max(1, Math.Round(drawWidth * pixelsPerPoint));
            uint height = (uint)Math.Max(1, Math.Round(drawHeight * pixelsPerPoint));
            image.Resize(width, height);
        }
        if (image.GetColorProfile() is not null)
            image.TransformColorSpace(ColorProfiles.SRGB);
        else
            image.ColorSpace = ColorSpace.sRGB;
        if (image.HasAlpha)
        {
            image.BackgroundColor = MagickColors.White;
            image.Alpha(AlphaAction.Remove);
        }
        image.Strip();
        image.Depth = 8;
        image.Quality = 92;
        using var pixels = new MemoryStream();
        image.Write(pixels, preserveLineArt ? MagickFormat.Png24 : MagickFormat.Jpeg);
        pixels.Position = 0;
        using var bitmap = XImage.FromStream(pixels);
        var page = destination.AddPage();
        page.Width = XUnit.FromPoint(pageWidth);
        page.Height = XUnit.FromPoint(pageHeight);
        using var graphics = XGraphics.FromPdfPage(page);
        graphics.DrawImage(bitmap, (pageWidth - drawWidth) / 2, (pageHeight - drawHeight) / 2, drawWidth, drawHeight);
    }
}
