using System.Runtime.Versioning;
using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;
using PDFReader.Services;
using AndroidColor = Android.Graphics.Color;
using AndroidPaint = Android.Graphics.Paint;

namespace PDFReader.Platforms.Android;

/// <summary>
/// Renders PDF pages with android.graphics.pdf.PdfRenderer, the renderer built into the
/// platform since API 21, so drawing pages needs no third-party PDF library. The only one in the
/// app, PdfPig (Apache-2.0, see THIRD-PARTY-NOTICES.md), reads the document's outline, which this
/// renderer does not expose (Services/PdfPigOutlineReader.cs).
///
/// Decrypting protected documents and searching text are platform features of Android 15
/// (API 35). Below that the renderer offers no way to do either, so both degrade instead of
/// pulling in an external library.
///
/// Only the native calls are here: the rules for opening (missing file, password, errors) are in
/// Services/PdfOpening.cs and the order of the page calls in Services/PagedPdfDocument.cs.
/// </summary>
public class AndroidPdfDocumentService : IPdfDocumentService
{
    // The API level checks below are written as the literal 35 -Android 15, the release that added
    // LoadParams and Page.searchText- because the platform-compatibility analyser only recognises a
    // literal argument to IsAndroidVersionAtLeast and would flag the guarded calls otherwise.

    private static readonly PdfNativeOpener<ParcelFileDescriptor> Native = new(
        FileExists: path => new Java.IO.File(path).Exists(),
        OpenDescriptor: path => ParcelFileDescriptor.Open(new Java.IO.File(path), ParcelFileMode.ReadOnly),
        PasswordSupported: OperatingSystem.IsAndroidVersionAtLeast(35),
        CreateDocument: (descriptor, password) => new AndroidPdfDocument(CreateRenderer(descriptor, password), descriptor),
        Classify: ex => ex switch
        {
            Java.Lang.SecurityException => PdfNativeError.Security,
            Java.IO.IOException => PdfNativeError.InvalidFile,
            _ => PdfNativeError.Other
        });

    public Task<IPdfDocument> OpenAsync(string filePath, string? password = null) =>
        Task.Run(() => PdfOpening.Open(Native, filePath, password));

    // PdfOpening only asks for a password when the platform supports it (PasswordSupported).
    private static PdfRenderer CreateRenderer(ParcelFileDescriptor descriptor, string? password) =>
        password is not null && OperatingSystem.IsAndroidVersionAtLeast(35)
            ? CreateRendererWithPassword(descriptor, password)
            : new PdfRenderer(descriptor);

    [SupportedOSPlatform("android35.0")]
    private static PdfRenderer CreateRendererWithPassword(ParcelFileDescriptor descriptor, string password)
    {
        using var loadParams = new LoadParams.Builder().SetPassword(password)!.Build();
        return new PdfRenderer(descriptor, loadParams);
    }

    private sealed class AndroidPdfDocument(PdfRenderer renderer, ParcelFileDescriptor descriptor)
        : PagedPdfDocument<PdfRenderer.Page, Bitmap>(renderer.PageCount)
    {
        public override bool SupportsTextSearch => OperatingSystem.IsAndroidVersionAtLeast(35);

        protected override PdfRenderer.Page? OpenNativePage(int pageIndex) => renderer.OpenPage(pageIndex);

        // Disposing the managed wrapper does not close the native page, and PdfRenderer refuses
        // to open another one until the current page is closed.
        protected override void CloseNativePage(PdfRenderer.Page page)
        {
            page.Close();
            page.Dispose();
        }

        protected override (int Width, int Height) PageSize(PdfRenderer.Page page) => (page.Width, page.Height);

        protected override Bitmap? CreateBitmap(int width, int height) => Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!);

        protected override void RenderPage(PdfRenderer.Page page, Bitmap bitmap)
        {
            bitmap.EraseColor(AndroidColor.White.ToArgb());
            page.Render(bitmap, null, null, PdfRenderMode.ForDisplay);
        }

        protected override void DrawHighlights(Bitmap bitmap, IReadOnlyList<(float Left, float Top, float Right, float Bottom)> rectangles)
        {
            using var canvas = new Canvas(bitmap);
            using var paint = new AndroidPaint { AntiAlias = true };
            paint.SetARGB(90, 255, 193, 7); // amber, translucent enough to read the text underneath
            foreach (var (left, top, right, bottom) in rectangles)
                canvas.DrawRect(left, top, right, bottom, paint);
        }

        protected override async Task<byte[]> EncodePngAsync(Bitmap bitmap)
        {
            using var stream = new MemoryStream();
            await bitmap.CompressAsync(Bitmap.CompressFormat.Png!, 100, stream).ConfigureAwait(false);
            return stream.ToArray();
        }

        protected override void ReleaseBitmap(Bitmap bitmap)
        {
            bitmap.Recycle();
            bitmap.Dispose();
        }

        // Repeated here so that the platform analyser can see that SearchText is only reached on API 35.
        protected override IEnumerable<IEnumerable<(float Left, float Top, float Right, float Bottom)>> FindText(PdfRenderer.Page page, string query) =>
            OperatingSystem.IsAndroidVersionAtLeast(35) ? SearchText(page, query) : [];

        [SupportedOSPlatform("android35.0")]
        private static List<List<(float, float, float, float)>> SearchText(PdfRenderer.Page page, string query) =>
            (page.SearchText(query) ?? []).Select(match => (match.Bounds ?? []).Select(r => (r.Left, r.Top, r.Right, r.Bottom)).ToList()).ToList();

        protected override void ReleaseNative()
        {
            renderer.Close();
            renderer.Dispose();
            descriptor.Close();
            descriptor.Dispose();
        }
    }
}
