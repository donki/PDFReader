using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PDFReader.Services;

namespace PDFReader.Tests;

// Lo que antes vivia dentro de Platforms/Android y ahora es comun: abrir un documento
// (PdfOpening), el orden de las llamadas a PdfRenderer (PagedPdfDocument) y lo que la actividad
// hace con cada intent (IncomingIntent). Las llamadas nativas las sustituyen dobles que apuntan
// lo que se les pide, en orden.

/// <summary>Descriptor de mentira: solo cuenta si se libero.</summary>
public sealed class FakeDescriptor : IDisposable
{
    public int Disposed { get; private set; }

    public void Dispose() => Disposed++;
}

public sealed class PdfOpeningTests : IDisposable
{
    private readonly FakeDescriptor _descriptor = new();
    private readonly FakePdfDocument _document = new(2);
    private readonly List<(FakeDescriptor Descriptor, string? Password)> _created = new();

    public void Dispose() => _document.Dispose();

    private PdfNativeOpener<FakeDescriptor> Native(bool exists = true, bool descriptor = true, bool passwordSupported = true,
        Exception? createThrows = null, PdfNativeError kind = PdfNativeError.Other) => new(
        FileExists: _ => exists,
        OpenDescriptor: _ => descriptor ? _descriptor : null,
        PasswordSupported: passwordSupported,
        CreateDocument: (d, password) =>
        {
            _created.Add((d, password));
            if (createThrows is not null) throw createThrows;
            return _document;
        },
        Classify: _ => kind);

    [Fact]
    public void Opens_OverTheDescriptor_WithThePassword()
    {
        Assert.Same(_document, PdfOpening.Open(Native(), "a.pdf", null));
        Assert.Same(_document, PdfOpening.Open(Native(), "a.pdf", "clave"));

        Assert.Equal(new[] { (_descriptor, (string?)null), (_descriptor, "clave") }, _created);
        Assert.Equal(0, _descriptor.Disposed);   // el documento se queda con el
    }

    [Fact]
    public void MissingFile_IsUnreadable_WithoutOpeningAnything()
    {
        var ex = Assert.Throws<PdfOpenException>(() => PdfOpening.Open(Native(exists: false), "no.pdf", null));

        Assert.Equal(PdfOpenFailure.Unreadable, ex.Failure);
        Assert.Contains("no.pdf", ex.Message);
        Assert.Empty(_created);
    }

    [Fact]
    public void DescriptorThatDoesNotOpen_IsUnreadable()
    {
        var ex = Assert.Throws<PdfOpenException>(() => PdfOpening.Open(Native(descriptor: false), "a.pdf", null));

        Assert.Equal(PdfOpenFailure.Unreadable, ex.Failure);
        Assert.Empty(_created);
    }

    [Fact]
    public void Password_OnAnAndroidThatCannotUseIt_IsUnsupported_AndReleasesTheDescriptor()
    {
        var ex = Assert.Throws<PdfOpenException>(() => PdfOpening.Open(Native(passwordSupported: false), "a.pdf", "clave"));

        Assert.Equal(PdfOpenFailure.PasswordUnsupported, ex.Failure);
        Assert.Empty(_created);
        Assert.Equal(1, _descriptor.Disposed);

        // Sin contraseña, ese Android abre igual.
        Assert.Same(_document, PdfOpening.Open(Native(passwordSupported: false), "a.pdf", null));
    }

    [Theory]
    [InlineData(PdfNativeError.Security, null, PdfOpenFailure.PasswordProtected)]
    [InlineData(PdfNativeError.Security, "mal", PdfOpenFailure.WrongPassword)]
    [InlineData(PdfNativeError.InvalidFile, null, PdfOpenFailure.InvalidDocument)]
    [InlineData(PdfNativeError.Other, null, PdfOpenFailure.Unreadable)]
    public void RendererErrors_AreTranslated_AndReleaseTheDescriptor(PdfNativeError kind, string? password, PdfOpenFailure expected)
    {
        var cause = new InvalidOperationException("nativo");

        var ex = Assert.Throws<PdfOpenException>(() => PdfOpening.Open(Native(createThrows: cause, kind: kind), "a.pdf", password));

        Assert.Equal(expected, ex.Failure);
        Assert.Same(cause, ex.InnerException);
        Assert.Equal(1, _descriptor.Disposed);
    }

    [Fact]
    public void UnknownError_KeepsItsMessage()
    {
        var ex = PdfOpening.Translate(new IOException("disco"), null, PdfNativeError.Other);

        Assert.Equal("disco", ex.Message);
    }

    [Fact]
    public void ErrorOpeningTheDescriptor_IsTranslated_WithNothingToRelease()
    {
        var native = Native(kind: PdfNativeError.InvalidFile) with { OpenDescriptor = _ => throw new FormatException() };

        var ex = Assert.Throws<PdfOpenException>(() => PdfOpening.Open(native, "a.pdf", null));

        Assert.Equal(PdfOpenFailure.InvalidDocument, ex.Failure);
        Assert.Equal(0, _descriptor.Disposed);
    }

    [Fact]
    public void PdfOpenExceptionsOfTheRenderer_PassThrough()
    {
        var own = new PdfOpenException(PdfOpenFailure.InvalidDocument, "propio");

        var ex = Assert.Throws<PdfOpenException>(() => PdfOpening.Open(Native(createThrows: own, kind: PdfNativeError.Security), "a.pdf", null));

        Assert.Same(own, ex);
        Assert.Equal(1, _descriptor.Disposed);
    }
}

/// <summary>Pagina nativa de mentira.</summary>
public sealed class FakePage(int index, int width, int height)
{
    public int Index { get; } = index;
    public int Width { get; } = width;
    public int Height { get; } = height;
}

/// <summary>Mapa de bits de mentira.</summary>
public sealed class FakeBitmap(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public List<(float Left, float Top, float Right, float Bottom)> Highlights { get; } = new();
}

/// <summary>Documento sobre PagedPdfDocument con llamadas nativas que se apuntan en <see cref="Log"/>.</summary>
public sealed class FakePagedDocument(int pageCount, int width = 600, int height = 800)
    : PagedPdfDocument<FakePage, FakeBitmap>(pageCount)
{
    public List<string> Log { get; } = new();
    public List<FakeBitmap> Bitmaps { get; } = new();
    public HashSet<int> MissingPages { get; } = new();
    public bool NoBitmap { get; set; }
    public Exception? RenderThrows { get; set; }
    public Exception? EncodeThrows { get; set; }
    public bool Search { get; set; } = true;
    public Func<string, IEnumerable<IEnumerable<(float, float, float, float)>>> Hits { get; set; } = _ => [];

    private int _open = -1;

    public override bool SupportsTextSearch => Search;

    protected override FakePage? OpenNativePage(int pageIndex)
    {
        // PdfRenderer no deja abrir una pagina con otra abierta.
        Assert.Equal(-1, _open);
        Log.Add($"open {pageIndex}");
        if (MissingPages.Contains(pageIndex))
            return null;
        _open = pageIndex;
        return new FakePage(pageIndex, width, height);
    }

    protected override void CloseNativePage(FakePage page)
    {
        Assert.Equal(page.Index, _open);
        _open = -1;
        Log.Add($"close {page.Index}");
    }

    protected override (int Width, int Height) PageSize(FakePage page) => (page.Width, page.Height);

    protected override FakeBitmap? CreateBitmap(int width, int height)
    {
        Log.Add($"bitmap {width}x{height}");
        if (NoBitmap)
            return null;
        var bitmap = new FakeBitmap(width, height);
        Bitmaps.Add(bitmap);
        return bitmap;
    }

    protected override void RenderPage(FakePage page, FakeBitmap bitmap)
    {
        Log.Add($"render {page.Index}");
        if (RenderThrows is not null)
            throw RenderThrows;
    }

    protected override void DrawHighlights(FakeBitmap bitmap, IReadOnlyList<(float Left, float Top, float Right, float Bottom)> rectangles)
    {
        // El resaltado va con la pagina ya cerrada.
        Assert.Equal(-1, _open);
        Log.Add($"highlight {rectangles.Count}");
        bitmap.Highlights.AddRange(rectangles);
    }

    protected override Task<byte[]> EncodePngAsync(FakeBitmap bitmap)
    {
        Log.Add("encode");
        if (EncodeThrows is not null)
            throw EncodeThrows;
        return Task.FromResult(new byte[] { 0x89, (byte)bitmap.Width });
    }

    protected override void ReleaseBitmap(FakeBitmap bitmap) => Log.Add("release bitmap");

    protected override IEnumerable<IEnumerable<(float Left, float Top, float Right, float Bottom)>> FindText(FakePage page, string query)
    {
        Log.Add($"find {page.Index}");
        return Hits(query);
    }

    protected override void ReleaseNative() => Log.Add("release native");
}

/// <summary>El documento con la regla de PdfRenderer: una pagina a la vez y siempre cerrada.</summary>
public sealed class PagedPdfDocumentTests
{
    [Fact]
    public async Task AspectRatio_OpensAndClosesThePage()
    {
        var doc = new FakePagedDocument(2, 600, 900);

        Assert.Equal(1.5, await doc.GetPageAspectRatioAsync(1));
        Assert.Equal(new[] { "open 1", "close 1" }, doc.Log);
    }

    [Fact]
    public async Task Render_ClosesThePageBeforeHighlighting_AndReleasesTheBitmap()
    {
        var doc = new FakePagedDocument(2, 600, 800);
        PdfTextMatch[] matches = [new(1, 0.1, 0.25, 0.5, 0.5), new(0, 0, 0, 1, 1)];

        var png = await doc.RenderPageAsync(1, 300, matches);

        Assert.Equal(new byte[] { 0x89, 0x2C }, png);   // 300 de ancho
        Assert.Equal(new[] { "open 1", "bitmap 300x400", "render 1", "close 1", "highlight 1", "encode", "release bitmap" }, doc.Log);
        Assert.Equal((30f, 100f, 150f, 200f), Assert.Single(doc.Bitmaps[0].Highlights));
    }

    [Fact]
    public async Task Render_WithoutHighlights_DrawsNone()
    {
        var doc = new FakePagedDocument(1);

        await doc.RenderPageAsync(0, 600);

        Assert.DoesNotContain(doc.Log, l => l.StartsWith("highlight"));
    }

    [Fact]
    public async Task PageTheRendererDoesNotGive_IsAnError()
    {
        var doc = new FakePagedDocument(2);
        doc.MissingPages.Add(1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => doc.RenderPageAsync(1, 300));

        Assert.Contains("Page 1", ex.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => doc.GetPageAspectRatioAsync(1));
        Assert.Equal(new[] { "open 1", "open 1" }, doc.Log);
    }

    [Fact]
    public async Task BitmapThatCannotBeAllocated_IsAnError_AndThePageIsClosed()
    {
        var doc = new FakePagedDocument(1) { NoBitmap = true };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => doc.RenderPageAsync(0, 300));

        Assert.Contains("300x400", ex.Message);
        Assert.Equal(new[] { "open 0", "bitmap 300x400", "close 0" }, doc.Log);
        doc.NoBitmap = false;
        await doc.RenderPageAsync(0, 300);   // la pagina quedo cerrada: se puede volver a abrir
    }

    [Fact]
    public async Task FailedRender_ClosesThePage_AndReleasesTheBitmap()
    {
        var doc = new FakePagedDocument(1) { RenderThrows = new OutOfMemoryException() };

        await Assert.ThrowsAsync<OutOfMemoryException>(() => doc.RenderPageAsync(0, 300));

        Assert.Equal(new[] { "open 0", "bitmap 300x400", "render 0", "close 0", "release bitmap" }, doc.Log);
    }

    [Fact]
    public async Task FailedEncoding_StillReleasesTheBitmap_AndClosesThePageOnce()
    {
        var doc = new FakePagedDocument(1) { EncodeThrows = new IOException() };

        await Assert.ThrowsAsync<IOException>(() => doc.RenderPageAsync(0, 300));

        Assert.Equal(new[] { "open 0", "bitmap 300x400", "render 0", "close 0", "encode", "release bitmap" }, doc.Log);
    }

    [Fact]
    public async Task Search_BoxesEachHit_AndClosesEveryPage()
    {
        var doc = new FakePagedDocument(2, 200, 100)
        {
            // Un resultado partido en dos lineas, uno sin rectangulos (se descarta).
            Hits = _ => [[(20f, 10f, 100f, 20f), (0f, 30f, 40f, 40f)], []]
        };

        var matches = await doc.SearchAsync("palabra");

        Assert.Equal(2, matches.Count);
        Assert.Equal(new PdfTextMatch(0, 0, 0.1, 0.5, 0.4), matches[0]);
        Assert.Equal(1, matches[1].PageIndex);
        Assert.Equal(new[] { "open 0", "find 0", "close 0", "open 1", "find 1", "close 1" }, doc.Log);
    }

    [Fact]
    public async Task Search_ClosesThePage_WhenTheRendererFails()
    {
        var doc = new FakePagedDocument(1) { Hits = _ => throw new InvalidOperationException("nativo") };

        await Assert.ThrowsAsync<InvalidOperationException>(() => doc.SearchAsync("x"));

        Assert.Equal(new[] { "open 0", "find 0", "close 0" }, doc.Log);
    }

    [Fact]
    public async Task WithoutTextSearch_NoPageIsOpened()
    {
        var doc = new FakePagedDocument(3) { Search = false };

        Assert.Empty(await doc.SearchAsync("x"));
        Assert.Empty(doc.Log);
    }

    [Fact]
    public async Task ByDefault_APlatformFindsNothing()
    {
        var doc = new SilentPagedDocument();

        Assert.Empty(await doc.SearchAsync("x"));
        doc.Dispose();
    }

    /// <summary>Una plataforma que no sobrescribe FindText (sin busqueda de texto).</summary>
    private sealed class SilentPagedDocument() : PagedPdfDocument<FakePage, FakeBitmap>(1)
    {
        public override bool SupportsTextSearch => true;
        protected override FakePage? OpenNativePage(int pageIndex) => new(pageIndex, 10, 10);
        protected override void CloseNativePage(FakePage page) { }
        protected override (int Width, int Height) PageSize(FakePage page) => (page.Width, page.Height);
        protected override FakeBitmap? CreateBitmap(int width, int height) => new(width, height);
        protected override void RenderPage(FakePage page, FakeBitmap bitmap) { }
        protected override void DrawHighlights(FakeBitmap bitmap, IReadOnlyList<(float Left, float Top, float Right, float Bottom)> rectangles) { }
        protected override Task<byte[]> EncodePngAsync(FakeBitmap bitmap) => Task.FromResult(Array.Empty<byte>());
        protected override void ReleaseBitmap(FakeBitmap bitmap) { }
        protected override void ReleaseNative() { }
    }

    [Fact]
    public void Dispose_ReleasesTheRenderer()
    {
        var doc = new FakePagedDocument(1);

        doc.Dispose();

        Assert.Equal(new[] { "release native" }, doc.Log);
    }
}

/// <summary>Lo que la actividad de Android hace con cada intent.</summary>
public sealed class IncomingIntentTests : IDisposable
{
    private readonly TempFolder _tmp = new();
    private readonly PendingDocumentQueue _queue = new();
    private readonly ListLogger _log = new();
    private readonly ServiceProvider _services;

    public IncomingIntentTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_queue);
        services.AddSingleton<ILoggerFactory>(new ListLoggerFactory(_log));
        _services = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        _services.Dispose();
        _tmp.Dispose();
    }

    private Task? Handle(IncomingIntent incoming, bool isView = true, string? uri = "content://docs/7", bool fromHistory = false,
        IServiceProvider? services = null, string? provider = "informe.pdf", string? segment = "7", Func<Stream?>? open = null) =>
        incoming.Handle(isView, uri, fromHistory, services ?? _services, () => provider, segment, _tmp.Path,
            open ?? (() => new MemoryStream("%PDF-1.7"u8.ToArray())));

    [Fact]
    public async Task OpenWith_CopiesTheDocument_AndQueuesItWithItsName()
    {
        var incoming = new IncomingIntent();

        await Handle(incoming)!;

        Assert.True(incoming.OpenedByAnotherApp);
        Assert.True(_queue.TryDequeue(out var pending));
        Assert.Equal("informe.pdf", pending!.DisplayName);
        Assert.Equal(IncomingDocuments.CacheFolder(_tmp.Path), Path.GetDirectoryName(pending.TemporaryFilePath));
        Assert.Equal("%PDF-1.7", File.ReadAllText(pending.TemporaryFilePath));
    }

    [Fact]
    public async Task WithoutAProviderName_TheUriNamesIt()
    {
        await Handle(new IncomingIntent(), provider: null, segment: "carpeta/factura.pdf")!;

        Assert.True(_queue.TryDequeue(out var pending));
        Assert.Equal("factura.pdf", pending!.DisplayName);
    }

    [Theory]
    [InlineData(false, "content://x")]   // el icono del escritorio: MAIN, no VIEW
    [InlineData(true, null)]             // VIEW sin datos
    public void IntentsWithoutADocument_CopyNothing_AndBackGoesOn(bool isView, string? uri)
    {
        var incoming = new IncomingIntent();
        var providerAsked = false;

        var copy = incoming.Handle(isView, uri, false, _services, () => { providerAsked = true; return "x"; }, null, _tmp.Path, () => null);

        Assert.Null(copy);
        Assert.False(providerAsked);
        Assert.False(incoming.OpenedByAnotherApp);
        Assert.False(_queue.TryDequeue(out _));
    }

    [Fact]
    public async Task ReopenedFromRecents_ItIsNotAnotherAppsDocumentAnyMore()
    {
        var incoming = new IncomingIntent();

        await Handle(incoming, fromHistory: true)!;

        Assert.False(incoming.OpenedByAnotherApp);
        Assert.True(_queue.TryDequeue(out _));   // el documento se abre igual
    }

    [Fact]
    public void WithoutTheQueue_TheDocumentIsIgnored_AndLogged()
    {
        var services = new ServiceCollection().AddSingleton<ILoggerFactory>(new ListLoggerFactory(_log)).BuildServiceProvider();

        Assert.Null(Handle(new IncomingIntent(), services: services));

        Assert.Equal((IncomingIntent.LogCategory, LogLevel.Error), (_log.Entries[0].Category, _log.Entries[0].Level));
        Assert.Contains("queue", _log.Entries[0].Message);
    }

    [Fact]
    public void WithoutServicesAtAll_NothingBreaks()
    {
        var incoming = new IncomingIntent();

        Assert.Null(incoming.Handle(true, "content://x", false, null, () => "x", null, _tmp.Path, () => null));
        Assert.True(incoming.OpenedByAnotherApp);
    }

    [Fact]
    public async Task UnreadableContent_IsLogged_WithTheUri()
    {
        await Handle(new IncomingIntent(), open: () => throw new UnauthorizedAccessException("sin permiso"))!;

        Assert.False(_queue.TryDequeue(out _));
        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("content://docs/7", entry.Message);
        Assert.IsType<UnauthorizedAccessException>(entry.Exception);
    }

    [Fact]
    public async Task Back_ClosesTheActivityOnce_ToReturnToTheCallingApp()
    {
        var incoming = new IncomingIntent();
        var finished = 0;
        Assert.False(incoming.ReturnToCaller(() => finished++));   // abierta desde el icono

        await Handle(incoming)!;

        Assert.True(incoming.ReturnToCaller(() => finished++));
        Assert.False(incoming.ReturnToCaller(() => finished++));
        Assert.Equal(1, finished);
        Assert.False(incoming.OpenedByAnotherApp);
    }

    [Fact]
    public async Task ANewIntentFromTheLauncher_ForgetsTheCallingApp()
    {
        var incoming = new IncomingIntent();
        await Handle(incoming)!;

        Handle(incoming, isView: false);

        Assert.False(incoming.OpenedByAnotherApp);
    }
}

/// <summary>Registro que guarda lo escrito, para comprobar categoria, nivel y mensaje.</summary>
public sealed class ListLogger
{
    public List<(string Category, LogLevel Level, string Message, Exception? Exception)> Entries { get; } = new();
}

public sealed class ListLoggerFactory(ListLogger sink) : ILoggerFactory
{
    public ILogger CreateLogger(string categoryName) => new Logger(sink, categoryName);

    public void AddProvider(ILoggerProvider provider) { }

    public void Dispose() { }

    private sealed class Logger(ListLogger sink, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (sink)
                sink.Entries.Add((category, logLevel, formatter(state, exception), exception));
        }
    }
}
