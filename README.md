# Photo to PDF

Combine photos, scans, and existing PDFs into one PDF on a Windows PC. You choose the page order and where to save the file. All processing happens on your computer.

**[Download PhotoToPDF.exe for 64-bit Windows](https://github.com/ansu9932/photo-to-pdf/releases/latest/download/PhotoToPDF.exe)**

## Use the app

1. Open `PhotoToPDF.exe` and choose **Add files**, or drag files into the window.
2. Select a file and use **Move up** or **Move down** to set the page order. **Remove** takes it out of the list.
3. Choose **Create PDF**, pick a filename, and save. Use **Open PDF** to view the result.

Photos fit onto portrait or landscape A4 pages with an 8 mm margin. The app uses camera rotation metadata and keeps the entire photo in view. Existing PDFs keep their page sizes and searchable text.

| Input | Page handling |
| --- | --- |
| JPG, JPEG, JFIF, PNG, WebP, HEIC, HEIF, AVIF, BMP, GIF, JPEG XL, JPEG 2000 | One page per image. Animated images use the first still frame. |
| TIFF | Each scan becomes a separate page. |
| Camera RAW | One page per photo. Supported extensions include DNG, CR2, CR3, NEF, ARW, ORF, RAF, RW2, and PEF. Decoding depends on the camera model. |
| PDF | All pages are added in their original order. Use an unlocked copy if the PDF requires a password. |

## Build from source

Install the .NET 10 SDK version specified in `global.json`. From the repository root, run the following command to build the self-contained Windows x64 executable. [Download the .NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

```sh
dotnet publish src/PhotoToPdf/PhotoToPdf.csproj -c Release -o publish
```

Copy `publish/PhotoToPDF.exe` to the Windows PC. The executable includes the runtime and image codecs.

Run the conversion checks with the following command. The fixtures include a rotated JPEG, a transparent PNG, a two-page TIFF, and a two-page PDF.

```sh
dotnet run --project tests/Merge.Checks/Merge.Checks.csproj -c Release
```

## License

The application source uses the MIT License. Bundled libraries and fonts retain their own licenses. The notices identify the image codec versions and link to their upstream sources. You can also read them in the app under **About → Licenses**. [Project license](LICENSE) · [Third-party notices](src/PhotoToPdf/Assets/Notices.txt) · [Barlow font license](src/PhotoToPdf/Assets/OFL.txt)
