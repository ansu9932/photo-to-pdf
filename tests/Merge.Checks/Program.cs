using PdfSharp.Pdf.IO;
using PhotoToPdf.Engine;

var output = Directory.CreateTempSubdirectory("PhotoToPDF-checks-");
try
{
    RunChecks(output.FullName);
}
finally
{
    output.Delete(recursive: true);
}

static void RunChecks(string output)
{
    string fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
    InputFile Input(string name) => InputFile.FromPath(Path.Combine(fixtures, name));
    string Result(string name) => Path.Combine(output, name);
    int Write(string name, params string[] files) =>
        PdfMerger.Save(files.Select(Input).ToArray(), Result(name), overwrite: true);

    string[] photos = ["01 red.jpg", "02 green.png", "03 rotated.jpg", "04 clear.png"];
    Check(Write("four.pdf", photos) == 4, "four photos produce four pages");
    using (var pdf = PdfReader.Open(Result("four.pdf"), PdfDocumentOpenMode.Import))
    {
        var landscape = new List<bool>();
        foreach (var page in pdf.Pages)
            landscape.Add(page.Width.Point > page.Height.Point);
        Check(landscape.SequenceEqual([true, false, false, true]), "page order and EXIF orientation");
    }

    Check(Write("mixed.pdf", "02 green.png", "two pages.pdf", "01 red.jpg", "scan.tiff", "04 clear.png") == 7,
        "mixed photos, PDF and multipage TIFF");
    using (var pdf = PdfReader.Open(Result("mixed.pdf"), PdfDocumentOpenMode.Import))
    {
        Check(pdf.Pages[1].Width.Point == 360 && pdf.Pages[1].Height.Point == 240 &&
              pdf.Pages[2].Width.Point == 260 && pdf.Pages[2].Height.Point == 390,
              "imported PDF pages retain their sizes and order");
    }

    Check(Write("formats.pdf", "still.gif", "detail.webp", "bitmap.bmp", "modern.avif",
        "phone.heic", "jp2.jp2", "jxl.jxl", "large.jpg") == 8, "image formats and large photos");
    Check(Write("pdf-only.pdf", "two pages.pdf", "two pages.pdf") == 4, "PDF-only merge");
    Check(Write("single.pdf", "01 red.jpg") == 1, "single photo");
    var batch = Enumerable.Range(0, 100).Select(i => photos[i % photos.Length]).ToArray();
    Check(Write("batch.pdf", batch) == 100, "100 input entries including repeated images");

    string preserved = Result("prior.pdf");
    byte[] original = File.ReadAllBytes(Result("four.pdf"));
    File.WriteAllBytes(preserved, original);
    void ExpectFailure<T>(string name, Action action, string? reason = null) where T : Exception
    {
        try { action(); }
        catch (T ex) when (reason == null || ex.Message.Contains(reason, StringComparison.OrdinalIgnoreCase))
        {
            Check(File.ReadAllBytes(preserved).SequenceEqual(original), $"{name} preserves the previous PDF");
            return;
        }
        throw new InvalidOperationException($"Expected {name} to stop the export.");
    }

    ExpectFailure<InvalidDataException>("Damaged image", () => Write("prior.pdf", "01 red.jpg", "damaged.jpg"), "damaged.jpg");
    ExpectFailure<InvalidDataException>("Locked PDF", () => Write("prior.pdf", "locked.pdf"), "password");
    ExpectFailure<InvalidOperationException>("Empty list", () => Write("prior.pdf"), "at least one");
    ExpectFailure<IOException>("Output also selected as input",
        () => PdfMerger.Save([InputFile.FromPath(preserved)], preserved, true), "different name");
    ExpectFailure<IOException>("Overwrite declined", () => PdfMerger.Save([Input("01 red.jpg")], preserved, false));

    using var stop = new CancellationTokenSource();
    ExpectFailure<OperationCanceledException>("Cancellation", () =>
        PdfMerger.Save(photos.Select(Input).ToArray(), preserved, true, new CancelAfterFirstFile(stop), stop.Token));
    Check(!Directory.EnumerateFiles(output, "*.tmp").Any(), "failed and canceled exports clean up temporary files");
}

static void Check(bool passed, string name)
{
    if (!passed) throw new InvalidOperationException(name);
    Console.WriteLine($"Passed: {name}");
}

sealed class CancelAfterFirstFile(CancellationTokenSource cancellation) : IProgress<MergeProgress>
{
    public void Report(MergeProgress update)
    {
        if (update.Completed == 1) cancellation.Cancel();
    }
}
