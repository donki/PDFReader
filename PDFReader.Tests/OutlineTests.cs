using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui.Storage;
using PDFReader.Models;
using PDFReader.Pages;
using PDFReader.Services;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Outline;
using UglyToad.PdfPig.Outline.Destinations;
using UglyToad.PdfPig.Writer;

namespace PDFReader.Tests;

/// <summary>Reglas del indice: aplanado, sangrado, titulos y lo que no lleva a ninguna parte.</summary>
public sealed class OutlineRulesTests : IDisposable
{
    private readonly ILocalizationService _es;

    public OutlineRulesTests()
    {
        Preferences.Default.Clear();
        Preferences.Default.Set("app_language", "es");
        var localization = new LocalizationService();
        localization.Initialize();
        _es = localization;
    }

    public void Dispose() => Preferences.Default.Clear();

    private static PdfOutlineNode N(string? title, int? page, params PdfOutlineNode[] children) => new(title, page, children);

    [Fact]
    public void Flatten_KeepsReadingOrder_WithLevelsPagesAndIndent()
    {
        var rows = OutlineRules.Flatten(
            [N("Uno", 0, N("1.1", 1, N("1.1.1", 2)), N("1.2", 3)), N("Dos", 9)], 10, _es);

        Assert.Equal(new[] { "Uno", "1.1", "1.1.1", "1.2", "Dos" }, rows.Select(r => r.Title));
        Assert.Equal(new[] { 0, 1, 2, 1, 0 }, rows.Select(r => r.Level));
        Assert.Equal(new int?[] { 0, 1, 2, 3, 9 }, rows.Select(r => r.PageIndex));
        Assert.Equal(new[] { "1", "2", "3", "4", "10" }, rows.Select(r => r.PageText));
        Assert.Equal(new[] { 0d, 16, 32, 16, 0 }, rows.Select(r => r.Indent.Left));
        Assert.True(rows[0].IsTopLevel);
        Assert.False(rows[1].IsTopLevel);
        Assert.All(rows, r => Assert.True(r.HasPage));
    }

    [Fact]
    public void AHeadingWithoutPage_StaysIfSomethingUnderItLeadsToAPage()
    {
        var rows = OutlineRules.Flatten([N("Parte I", null, N("Capítulo 1", 4))], 10, _es);

        Assert.Equal(new[] { "Parte I", "Capítulo 1" }, rows.Select(r => r.Title));
        Assert.Null(rows[0].PageIndex);
        Assert.False(rows[0].HasPage);
        Assert.Equal(string.Empty, rows[0].PageText);
    }

    [Fact]
    public void EntriesThatLeadNowhere_AreLeftOut_WithEverythingUnderThem()
    {
        var rows = OutlineRules.Flatten(
            [N("Web", null), N("Grupo vacío", null, N("Otro fichero", null)), N("Tras el final", 50), N("Bien", 1), N("Negativa", -3)],
            10, _es);

        Assert.Equal("Bien", Assert.Single(rows).Title);
    }

    [Fact]
    public void Flatten_OfNothing_IsEmpty()
    {
        Assert.Empty(OutlineRules.Flatten(null, 10, _es));
        Assert.Empty(OutlineRules.Flatten([], 10, _es));
        Assert.Empty(OutlineRules.Flatten([N("Uno", 0)], 0, _es));
        Assert.Single(OutlineRules.Flatten([new PdfOutlineNode("Sin hijos", 0, null!)], 3, _es));
    }

    [Fact]
    public void Titles_GoOnOneLine_AndAnEmptyOneGetsAPlaceholder()
    {
        Assert.Equal("Capítulo 1 Introducción", OutlineRules.CleanTitle("  Capítulo 1\r\n\tIntroducción \0", _es));
        Assert.Equal("(Sin título)", OutlineRules.CleanTitle("  \r\n ", _es));
        Assert.Equal("(Sin título)", OutlineRules.CleanTitle(null, _es));

        var longTitle = OutlineRules.CleanTitle(new string('a', 500), _es);
        Assert.Equal(OutlineRules.MaxTitleLength + 1, longTitle.Length);
        Assert.EndsWith("…", longTitle);
    }

    [Fact]
    public void DeepLevels_AreDrawnAtTheDeepestIndent()
    {
        Assert.Equal(0, OutlineRules.Indent(-1).Left);
        Assert.Equal(OutlineRules.MaxIndentLevel * OutlineRules.IndentPerLevel, OutlineRules.Indent(40).Left);
        Assert.Equal(string.Empty, OutlineRules.PageText(null));
        Assert.Equal("200", OutlineRules.PageText(199));
    }

    [Fact]
    public void AHostileOutline_IsCappedInDepthAndInRows()
    {
        // Una cadena de 100 niveles: lo que pasa de MaxDepth no se lee.
        var deep = N("hoja", 0);
        for (var i = 0; i < 100; i++)
            deep = N($"n{i}", 0, deep);
        var rows = OutlineRules.Flatten([deep], 1, _es);
        Assert.Equal(OutlineRules.MaxDepth + 1, rows.Count);

        var wide = Enumerable.Range(0, OutlineRules.MaxEntries + 50).Select(i => N($"e{i}", 0)).ToArray();
        Assert.Equal(OutlineRules.MaxEntries, OutlineRules.Flatten(wide, 1, _es).Count);
    }

    [Fact]
    public void English_HasItsOwnPlaceholder()
    {
        var en = new LocalizationService();
        en.Initialize();
        en.SetLanguage("en");

        Assert.Equal("(Untitled)", OutlineRules.CleanTitle("", en));
    }
}

/// <summary>
/// La lectura de verdad con PdfPig, sobre PDF que la propia PdfPig escribe en una carpeta temporal.
/// </summary>
public sealed class PdfPigOutlineReaderTests : IDisposable
{
    private readonly TempFolder _tmp = new();
    private readonly PdfPigOutlineReader _reader = new(NullLogger<PdfPigOutlineReader>.Instance);

    public void Dispose() => _tmp.Dispose();

    private static ExplicitDestination Page(int number) =>
        new(number, ExplicitDestinationType.FitPage, ExplicitDestinationCoordinates.Empty);

    private string Write(string name, int pages, Bookmarks? bookmarks)
    {
        using var builder = new PdfDocumentBuilder();
        for (var i = 0; i < pages; i++)
            builder.AddPage(PageSize.A4);
        if (bookmarks is not null)
            builder.Bookmarks = bookmarks;

        var path = _tmp.Combine(name);
        File.WriteAllBytes(path, builder.Build());
        return path;
    }

    [Fact]
    public async Task ReadsTheTree_WithPagesFromZero()
    {
        var path = Write("indice.pdf", 5, new Bookmarks(
        [
            new DocumentBookmarkNode("Capítulo 1", 0, Page(1),
            [
                new DocumentBookmarkNode("Sección 1.1", 1, Page(2), []),
                new DocumentBookmarkNode("Sección 1.2", 1, Page(3), [])
            ]),
            new DocumentBookmarkNode("Capítulo 2", 0, Page(5), [])
        ]));

        var nodes = await _reader.ReadAsync(path, null);

        Assert.Equal(new[] { "Capítulo 1", "Capítulo 2" }, nodes.Select(n => n.Title));
        Assert.Equal(new int?[] { 0, 4 }, nodes.Select(n => n.PageIndex));
        Assert.Equal(new int?[] { 1, 2 }, nodes[0].Children.Select(n => n.PageIndex));
        Assert.Equal("Sección 1.2", nodes[0].Children[1].Title);
    }

    [Fact]
    public async Task AWebAddress_HasNoPage()
    {
        var path = Write("web.pdf", 2, new Bookmarks(
        [
            new UriBookmarkNode("Web", 0, "https://example.com/", []),
            new DocumentBookmarkNode("Dos", 0, Page(2), [])
        ]));

        var nodes = await _reader.ReadAsync(path, null);

        Assert.Equal(new int?[] { null, 1 }, nodes.Select(n => n.PageIndex));
    }

    [Fact]
    public void EntriesIntoAnotherFile_HaveNoPage()
    {
        var nodes = PdfPigOutlineReader.Convert(
        [
            new ExternalBookmarkNode("Otro", 0, Page(3), [], "otro.pdf"),
            new EmbeddedBookmarkNode("Adjunto", 0, Page(2), [], "adjunto"),
            new ContainerBookmarkNode("Grupo", 0, [new DocumentBookmarkNode("Dentro", 1, Page(4), [])]),
            new DocumentBookmarkNode("Página cero", 0, Page(0), [])
        ]);

        Assert.Equal(new int?[] { null, null, null, null }, nodes.Select(n => n.PageIndex));
        Assert.Equal(3, Assert.Single(nodes[2].Children).PageIndex);
        Assert.Empty(PdfPigOutlineReader.Convert(null));
    }

    [Fact]
    public async Task AnEncryptedDocument_IsReadWithItsPassword_AndWithoutItGivesNothing()
    {
        // 20 paginas, AES-256, contraseña «clave»: dos capitulos de tres secciones y un enlace web.
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "cifrado-aes256.pdf");

        Assert.Empty(await _reader.ReadAsync(path, null));
        Assert.Empty(await _reader.ReadAsync(path, "otra"));

        var nodes = await _reader.ReadAsync(path, "clave");
        Assert.Equal(new[] { "Chapter 1", "Chapter 2", "Web" }, nodes.Select(n => n.Title));
        Assert.Equal(new int?[] { 0, 10, null }, nodes.Select(n => n.PageIndex));
        Assert.Equal(new int?[] { 11, 12, 13 }, nodes[1].Children.Select(n => n.PageIndex));
    }

    [Fact]
    public async Task ADocumentWithoutOutline_GivesNothing()
    {
        var path = Write("sin-indice.pdf", 3, null);

        Assert.Empty(await _reader.ReadAsync(path, null));
        Assert.Empty(await _reader.ReadAsync(path, "una contraseña que no hace falta"));
    }

    [Fact]
    public async Task ABrokenOrMissingFile_GivesNothing_WithoutThrowing()
    {
        var broken = _tmp.File("roto.pdf", "%PDF-1.7 esto no es un PDF");

        Assert.Empty(await _reader.ReadAsync(broken, null));
        Assert.Empty(await _reader.ReadAsync(_tmp.Combine("no-existe.pdf"), null));
    }

    [Fact]
    public async Task ACancelledRead_GivesNothing()
    {
        var path = Write("cancelado.pdf", 1, new Bookmarks([new DocumentBookmarkNode("Uno", 0, Page(1), [])]));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Empty(await _reader.ReadAsync(path, null, cancelled.Token));
    }
}

/// <summary>El indice en el lector: pestañas, ir a una entrada, contraseña y fallos callados.</summary>
public sealed class ReaderOutlineTests : IDisposable
{
    private readonly AppHarness _h = new(language: "es");

    public void Dispose()
    {
        Thread.Sleep(400);
        _h.Dispose();
    }

    private static PdfOutlineNode N(string title, int? page, params PdfOutlineNode[] children) => new(title, page, children);

    private async Task<ReaderPage> OpenAsync(int pages = 10, string? password = null)
    {
        _h.Pdf.Document = new FakePdfDocument(pages);
        var entry = await _h.ImportAsync("libro.pdf", pages);
        var reader = ActivatorUtilities.CreateInstance<ReaderPage>(_h.Services, entry);
        reader.InitialPassword = password;
        var nav = new NavigationPage(new ContentPage());
        await nav.PushAsync(reader);
        Ui.Size(Ui.Field<VisualElement>(reader, "Viewport"), 416, 816);
        Ui.Call(reader, "OnAppearing");
        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count > 0 && Idle(reader) && _h.Outline.Reads.Count > 0);
        return reader;
    }

    private static bool Idle(ReaderPage reader) => Ui.Field<SemaphoreSlim>(reader, "_renderGate").CurrentCount == 1;

    private static ToolbarItem ListButton(ReaderPage reader) => Ui.Field<ToolbarItem>(reader, "BookmarksToolbarItem");

    private static void OpenPanel(ReaderPage reader) => ((IMenuItemController)ListButton(reader)).Activate();

    private static bool Visible(ReaderPage reader, string name) => Ui.Field<VisualElement>(reader, name).IsVisible;

    private static List<OutlineListItem> Rows(ReaderPage reader) =>
        ((IEnumerable<OutlineListItem>)Ui.Field<CollectionView>(reader, "OutlineView").ItemsSource).ToList();

    [Fact]
    public async Task WithoutOutline_ThePanelIsTheBookmarkList_AsBefore()
    {
        var reader = await OpenAsync();

        OpenPanel(reader);

        Assert.Equal("Marcadores", ListButton(reader).Text);
        Assert.False(Visible(reader, "PanelTabs"));
        Assert.True(Visible(reader, "BookmarksTitleLabel"));
        Assert.True(Visible(reader, "BookmarksView"));
        Assert.False(Visible(reader, "OutlineView"));
        Assert.Empty(_h.Alerts);
    }

    [Fact]
    public async Task WithOutline_ThePanelOpensOnTheContents_IndentedAndWithPages()
    {
        _h.Outline.Nodes = [N("Parte I", null, N("Capítulo 1", 2, N("1.1", 3))), N("Web", null), N("Final", 9)];
        var reader = await OpenAsync();
        await Eventually.TrueAsync(() => Rows(reader).Count > 0);

        OpenPanel(reader);

        Assert.Equal("Índice y marcadores", ListButton(reader).Text);
        Assert.True(Visible(reader, "PanelTabs"));
        Assert.False(Visible(reader, "BookmarksTitleLabel"));
        Assert.True(Visible(reader, "OutlineView"));
        Assert.False(Visible(reader, "BookmarksView"));
        Assert.True(Visible(reader, "OutlineTabMark"));
        Assert.False(Visible(reader, "BookmarksTabMark"));
        Assert.Equal("Índice", Ui.Field<Button>(reader, "OutlineTabButton").Text);
        Assert.Equal("Marcadores", Ui.Field<Button>(reader, "BookmarksTabButton").Text);

        var rows = Rows(reader);
        Assert.Equal(new[] { "Parte I", "Capítulo 1", "1.1", "Final" }, rows.Select(r => r.Title));
        Assert.Equal(new[] { "", "3", "4", "10" }, rows.Select(r => r.PageText));
        Assert.Equal(new[] { 0d, 16, 32, 0 }, rows.Select(r => r.Indent.Left));
    }

    [Fact]
    public async Task TappingAnEntry_GoesToItsPage_AndClosesThePanel_AHeadingDoesNothing()
    {
        _h.Outline.Nodes = [N("Parte I", null, N("Capítulo 1", 6))];
        var reader = await OpenAsync();
        await Eventually.TrueAsync(() => Rows(reader).Count == 2);
        OpenPanel(reader);

        Ui.Call(reader, "OnOutlineTapped", new Grid { BindingContext = Rows(reader)[0] }, new TappedEventArgs(null));
        await Task.Delay(50);
        Assert.True(Visible(reader, "BookmarksPanel"));
        Assert.Single(_h.Pdf.Document.Rendered);

        Ui.Call(reader, "OnOutlineTapped", new Grid { BindingContext = Rows(reader)[1] }, new TappedEventArgs(null));
        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count == 2 && Idle(reader));

        Assert.False(Visible(reader, "BookmarksPanel"));
        Assert.Equal(6, _h.Pdf.Document.Rendered[^1].Page);
        Assert.Equal("7 / 10", Ui.Field<Label>(reader, "PageLabel").Text);
    }

    [Fact]
    public async Task TheTabChosen_IsKeptWhileReading()
    {
        _h.Outline.Nodes = [N("Uno", 0)];
        var reader = await OpenAsync();
        await Eventually.TrueAsync(() => Rows(reader).Count == 1);
        OpenPanel(reader);

        Ui.Field<Button>(reader, "BookmarksTabButton").SendClicked();
        Assert.True(Visible(reader, "BookmarksView"));
        Assert.False(Visible(reader, "OutlineView"));
        Ui.Field<Button>(reader, "CloseBookmarksButton").SendClicked();

        OpenPanel(reader);
        Assert.True(Visible(reader, "BookmarksView"));

        Ui.Field<Button>(reader, "OutlineTabButton").SendClicked();
        Ui.Field<Button>(reader, "CloseBookmarksButton").SendClicked();
        OpenPanel(reader);
        Assert.True(Visible(reader, "OutlineView"));
    }

    [Fact]
    public async Task AnOutlineThatArrivesWithThePanelOpen_AddsTheTabs_WithoutChangingTheList()
    {
        _h.Outline.Nodes = [N("Uno", 0)];
        _h.Outline.Gate = new TaskCompletionSource();
        var reader = await OpenAsync();
        OpenPanel(reader);
        Assert.False(Visible(reader, "PanelTabs"));

        _h.Outline.Gate.SetResult();
        await Eventually.TrueAsync(() => Visible(reader, "PanelTabs"));

        Assert.True(Visible(reader, "BookmarksView"));
        Assert.False(Visible(reader, "OutlineView"));
    }

    [Fact]
    public async Task TheOutline_IsReadWithThePasswordTheDocumentWasOpenedWith()
    {
        _h.Pdf.Password = "secreta";
        await OpenAsync(password: "secreta");

        var read = Assert.Single(_h.Outline.Reads);
        Assert.Equal("secreta", read.Password);
        Assert.EndsWith(".pdf", read.Path);
    }

    [Fact]
    public async Task AnOutlineThatCannotBeRead_IsSilent()
    {
        _h.Outline.Throws = new InvalidOperationException("cifrado no soportado");
        var reader = await OpenAsync();
        await Task.Delay(50);

        OpenPanel(reader);

        Assert.Empty(_h.Alerts);
        Assert.False(Visible(reader, "PanelTabs"));
        Assert.Equal("Marcadores", ListButton(reader).Text);
    }

    [Fact]
    public async Task LeavingTheReader_BeforeTheOutlineArrives_DropsIt()
    {
        _h.Outline.Nodes = [N("Uno", 0)];
        _h.Outline.Gate = new TaskCompletionSource();
        var reader = await OpenAsync();

        Ui.Call(reader, "OnDisappearing");
        _h.Outline.Gate.SetResult();
        await Task.Delay(50);

        Assert.Empty(Rows(reader));
    }
}
