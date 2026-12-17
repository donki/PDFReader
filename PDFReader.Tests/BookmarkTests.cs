using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui.Storage;
using PDFReader.Models;
using PDFReader.Pages;
using PDFReader.Services;

namespace PDFReader.Tests;

/// <summary>Reglas de los marcadores, sin pantalla ni disco.</summary>
public sealed class BookmarkRulesTests : IDisposable
{
    private readonly ILocalizationService _es;

    public BookmarkRulesTests()
    {
        Preferences.Default.Clear();
        Preferences.Default.Set("app_language", "es");
        var localization = new LocalizationService();
        localization.Initialize();
        _es = localization;
    }

    public void Dispose() => Preferences.Default.Clear();

    private static PdfBookmark B(int page, string name) => new() { PageIndex = page, Name = name };

    [Fact]
    public void DefaultName_IsThePageCountedFromOne()
    {
        Assert.Equal("Página 1", BookmarkRules.DefaultName(0, _es));
        Assert.Equal("Página 12", BookmarkRules.DefaultName(11, _es));
    }

    [Fact]
    public void Add_KeepsThePagesInOrder_AndDoesNotTouchTheOriginal()
    {
        List<PdfBookmark> original = [B(4, "e")];

        var result = BookmarkRules.Add(original, 1, "b", "Página 2");
        result = BookmarkRules.Add(result, 9, "j", "Página 10");

        Assert.Equal(new[] { 1, 4, 9 }, result.Select(b => b.PageIndex));
        Assert.Single(original);
    }

    [Fact]
    public void Add_OnAMarkedPage_ReplacesItsName_InsteadOfDuplicating()
    {
        var result = BookmarkRules.Add([B(2, "viejo")], 2, "nuevo", "Página 3");

        Assert.Equal("nuevo", Assert.Single(result).Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n\t")]
    public void Add_WithoutAName_UsesTheDefault(string? name) =>
        Assert.Equal("Página 3", BookmarkRules.Add(null, 2, name, "Página 3")[0].Name);

    [Fact]
    public void Add_NegativePage_IsRejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BookmarkRules.Add([], -1, "x", "x"));

    [Fact]
    public void CleanName_PutsItOnOneLine_TrimsIt_AndCapsItsLength()
    {
        Assert.Equal("Capítulo 3 notas", BookmarkRules.CleanName("  Capítulo 3\r\nnotas  ", "d"));

        var longName = BookmarkRules.CleanName(new string('a', 300), "d");
        Assert.Equal(BookmarkRules.MaxNameLength, longName.Length);

        // Si el corte cae justo tras un espacio, no se queda colgando.
        var cut = BookmarkRules.CleanName(new string('a', BookmarkRules.MaxNameLength - 1) + " bbb", "d");
        Assert.Equal(BookmarkRules.MaxNameLength - 1, cut.Length);
    }

    [Fact]
    public void Remove_TakesOnlyThatPage_AndAnUnmarkedPageChangesNothing()
    {
        List<PdfBookmark> list = [B(5, "f"), B(0, "a")];

        Assert.Equal(new[] { 0 }, BookmarkRules.Remove(list, 5).Select(b => b.PageIndex));
        Assert.Equal(new[] { 0, 5 }, BookmarkRules.Remove(list, 3).Select(b => b.PageIndex));
        Assert.Empty(BookmarkRules.Remove(null, 3));
    }

    [Fact]
    public void Rename_ChangesOnlyThatBookmark_AndEmptyBringsBackTheDefault()
    {
        List<PdfBookmark> list = [B(0, "a"), B(7, "h")];

        var renamed = BookmarkRules.Rename(list, 7, " Final ", "Página 8");
        Assert.Equal(new[] { "a", "Final" }, renamed.Select(b => b.Name));
        Assert.Equal("h", list[1].Name);

        Assert.Equal("Página 8", BookmarkRules.Rename(list, 7, "", "Página 8")[1].Name);
        Assert.Equal(new[] { "a", "h" }, BookmarkRules.Rename(list, 3, "x", "Página 4").Select(b => b.Name));
    }

    [Fact]
    public void FindAndHas_LookAtThePage()
    {
        List<PdfBookmark> list = [B(2, "c")];

        Assert.Equal("c", BookmarkRules.Find(list, 2)!.Name);
        Assert.Null(BookmarkRules.Find(list, 1));
        Assert.True(BookmarkRules.Has(list, 2));
        Assert.False(BookmarkRules.Has(null, 2));
    }

    [Fact]
    public void ListItems_AreInPageOrder_WithThePageInWords()
    {
        var items = BookmarkRules.ToListItems([B(9, "fin"), B(0, "inicio")], _es);

        Assert.Equal(new[] { "inicio", "fin" }, items.Select(i => i.Name));
        Assert.Equal(new[] { "Página 1", "Página 10" }, items.Select(i => i.PageText));
        Assert.Empty(BookmarkRules.ToListItems(null, _es));
    }
}

/// <summary>Los marcadores en el indice de la biblioteca.</summary>
public sealed class LibraryBookmarkTests : IDisposable
{
    private readonly TempFolder _tmp = new();

    public LibraryBookmarkTests() => FileSystem.AppDataDirectory = _tmp.Path;

    public void Dispose() => _tmp.Dispose();

    private static LibraryService NewService() => new(NullLogger<LibraryService>.Instance);

    private static MemoryStream Pdf() => new(Encoding.ASCII.GetBytes("%PDF-1.7"));

    [Fact]
    public async Task Bookmarks_AreStoredSorted_AndSurviveARestart()
    {
        var library = NewService();
        var entry = await library.ImportAsync(Pdf(), "a.pdf");

        await library.SetBookmarksAsync(entry, [new PdfBookmark { PageIndex = 8, Name = "Nueve" }, new PdfBookmark { PageIndex = 1, Name = "Dos" }]);

        Assert.Equal(new[] { 1, 8 }, entry.Bookmarks.Select(b => b.PageIndex));
        var stored = Assert.Single(await NewService().GetDocumentsAsync());
        Assert.Equal(new[] { "Dos", "Nueve" }, stored.Bookmarks.Select(b => b.Name));
    }

    [Fact]
    public async Task RemovingTheDocument_RemovesItsBookmarks()
    {
        var library = NewService();
        var keep = await library.ImportAsync(Pdf(), "keep.pdf");
        var drop = await library.ImportAsync(Pdf(), "drop.pdf");
        await library.SetBookmarksAsync(keep, [new PdfBookmark { PageIndex = 0, Name = "Guardado" }]);
        await library.SetBookmarksAsync(drop, [new PdfBookmark { PageIndex = 0, Name = "Borrable" }]);

        await library.RemoveAsync(drop);

        var index = File.ReadAllText(_tmp.Combine("library.json"));
        Assert.DoesNotContain("Borrable", index);
        Assert.Contains("Guardado", index);
    }

    [Fact]
    public async Task IndexFromBeforeBookmarks_LoadsWithNone()
    {
        var entry = await NewService().ImportAsync(Pdf(), "old.pdf");
        File.WriteAllText(_tmp.Combine("library.json"),
            $$"""[{"Id":"{{entry.Id}}","DisplayName":"old.pdf","PageCount":3,"SizeBytes":8,"LastOpenedUtc":"2026-01-01T00:00:00Z","LastPageIndex":0}]""");

        Assert.Empty(Assert.Single(await NewService().GetDocumentsAsync()).Bookmarks);
    }

    [Fact]
    public async Task NullBookmarksInTheIndex_LoadAsAnEmptyList()
    {
        var entry = await NewService().ImportAsync(Pdf(), "odd.pdf");
        File.WriteAllText(_tmp.Combine("library.json"),
            $$"""[{"Id":"{{entry.Id}}","DisplayName":"odd.pdf","Bookmarks":null}]""");

        Assert.NotNull(Assert.Single(await NewService().GetDocumentsAsync()).Bookmarks);
    }

    [Fact]
    public async Task UnknownDocument_IsHarmless()
    {
        var library = NewService();
        await library.ImportAsync(Pdf(), "a.pdf");

        await library.SetBookmarksAsync(new PdfDocumentEntry { Id = "ghost" }, [new PdfBookmark()]);

        Assert.Empty(Assert.Single(await library.GetDocumentsAsync()).Bookmarks);
    }
}

/// <summary>Los marcadores en el lector, como los usaria alguien: marcar, listar, ir, renombrar y quitar.</summary>
public sealed class ReaderBookmarkTests : IDisposable
{
    private readonly AppHarness _h = new(language: "es");

    public void Dispose()
    {
        Thread.Sleep(400);
        _h.Dispose();
    }

    private async Task<(ReaderPage Reader, NavigationPage Nav, PdfDocumentEntry Entry)> OpenAsync(int pages = 5, int lastPage = 0)
    {
        _h.Pdf.Document = new FakePdfDocument(pages);
        var entry = await _h.ImportAsync("libro.pdf", pages);
        entry.LastPageIndex = lastPage;
        var reader = ActivatorUtilities.CreateInstance<ReaderPage>(_h.Services, entry);
        var nav = new NavigationPage(new ContentPage());
        await nav.PushAsync(reader);
        Ui.Size(Ui.Field<VisualElement>(reader, "Viewport"), 416, 816);
        Ui.Call(reader, "OnAppearing");
        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count > 0 && Idle(reader));
        return (reader, nav, entry);
    }

    private static bool Idle(ReaderPage reader) => Ui.Field<SemaphoreSlim>(reader, "_renderGate").CurrentCount == 1;

    private static ToolbarItem Toggle(ReaderPage reader) => Ui.Field<ToolbarItem>(reader, "BookmarkToolbarItem");

    private static string ToggleIcon(ReaderPage reader) => ((FileImageSource)Toggle(reader).IconImageSource).File;

    private static void Activate(ToolbarItem item) => ((IMenuItemController)item).Activate();

    private static bool Saving(ReaderPage reader) => Ui.Field<bool>(reader, "_savingBookmarks");

    private static List<BookmarkListItem> Rows(ReaderPage reader) =>
        ((IEnumerable<BookmarkListItem>)Ui.Field<CollectionView>(reader, "BookmarksView").ItemsSource).ToList();

    private static VisualElement Panel(ReaderPage reader) => Ui.Field<VisualElement>(reader, "BookmarksPanel");

    private async Task<IReadOnlyList<PdfBookmark>> StoredAsync() => (await _h.Library.GetDocumentsAsync())[0].Bookmarks;

    [Fact]
    public async Task Toolbar_HasBookmarkListAndShare_InThatOrder()
    {
        var (reader, _, _) = await OpenAsync();

        Assert.Equal(new[] { "Añadir marcador", "Marcadores", "Compartir" }, reader.ToolbarItems.Select(i => i.Text));
        Assert.Equal("ic_bookmark_dark.png", ToggleIcon(reader));
        Assert.False(Panel(reader).IsVisible);
    }

    [Fact]
    public async Task Mark_AsksForANameWithThePageAlreadyWritten_AndTheButtonShowsIt()
    {
        var (reader, _, entry) = await OpenAsync(lastPage: 2);

        _h.PromptAnswers.Enqueue("Página 3");
        Activate(Toggle(reader));
        await Eventually.TrueAsync(() => entry.Bookmarks.Count == 1 && !Saving(reader));

        Assert.Equal(("Añadir marcador", "Página 3"), _h.Prompts.Single());
        var stored = Assert.Single(await StoredAsync());
        Assert.Equal((2, "Página 3"), (stored.PageIndex, stored.Name));
        Assert.Equal("ic_bookmark_on_dark.png", ToggleIcon(reader));
        Assert.Equal("Quitar marcador", Toggle(reader).Text);
    }

    [Fact]
    public async Task Mark_WithAnEmptyName_KeepsTheDefault_AndCancellingMarksNothing()
    {
        var (reader, _, entry) = await OpenAsync();

        _h.PromptAnswers.Enqueue(null);   // Cancelar
        Activate(Toggle(reader));
        await Eventually.TrueAsync(() => _h.Prompts.Count == 1);
        await Task.Delay(50);
        Assert.Empty(entry.Bookmarks);
        Assert.Equal("ic_bookmark_dark.png", ToggleIcon(reader));

        _h.PromptAnswers.Enqueue("   ");
        Activate(Toggle(reader));
        await Eventually.TrueAsync(() => entry.Bookmarks.Count == 1 && !Saving(reader));
        Assert.Equal("Página 1", entry.Bookmarks[0].Name);
    }

    [Fact]
    public async Task MarkedPage_IsUnmarkedWithTheSameButton_WithoutAsking()
    {
        var (reader, _, entry) = await OpenAsync();
        _h.PromptAnswers.Enqueue("Portada");
        Activate(Toggle(reader));
        await Eventually.TrueAsync(() => entry.Bookmarks.Count == 1 && !Saving(reader));

        Activate(Toggle(reader));
        await Eventually.TrueAsync(() => entry.Bookmarks.Count == 0 && !Saving(reader));

        Assert.Single(_h.Prompts);
        Assert.Empty(await StoredAsync());
        Assert.Equal("ic_bookmark_dark.png", ToggleIcon(reader));
    }

    [Fact]
    public async Task TheButton_FollowsThePageOnScreen()
    {
        var (reader, _, entry) = await OpenAsync();
        await _h.Library.SetBookmarksAsync(entry, [new PdfBookmark { PageIndex = 1, Name = "Dos" }]);

        Ui.Field<Button>(reader, "NextButton").SendClicked();
        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count == 2 && Idle(reader));
        Assert.Equal("ic_bookmark_on_dark.png", ToggleIcon(reader));

        Ui.Field<Button>(reader, "NextButton").SendClicked();
        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count == 3 && Idle(reader));
        Assert.Equal("ic_bookmark_dark.png", ToggleIcon(reader));
    }

    [Fact]
    public async Task List_IsInPageOrder_AndTappingARowGoesThere()
    {
        var (reader, _, entry) = await OpenAsync();
        await _h.Library.SetBookmarksAsync(entry,
            [new PdfBookmark { PageIndex = 4, Name = "Final" }, new PdfBookmark { PageIndex = 3, Name = "Cuatro" }]);

        Activate(Ui.Field<ToolbarItem>(reader, "BookmarksToolbarItem"));

        Assert.True(Panel(reader).IsVisible);
        var rows = Rows(reader);
        Assert.Equal(new[] { "Cuatro", "Final" }, rows.Select(r => r.Name));
        Assert.Equal(new[] { "Página 4", "Página 5" }, rows.Select(r => r.PageText));
        Assert.Equal("Marcadores", Ui.Field<Label>(reader, "BookmarksTitleLabel").Text);

        Ui.Call(reader, "OnBookmarkTapped", new Grid { BindingContext = rows[1] }, new TappedEventArgs(null));
        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count == 2 && Idle(reader));

        Assert.False(Panel(reader).IsVisible);
        Assert.Equal(4, _h.Pdf.Document.Rendered[^1].Page);
        Assert.Equal("ic_bookmark_on_dark.png", ToggleIcon(reader));
    }

    [Fact]
    public async Task EmptyList_SaysHowToAddOne()
    {
        var (reader, _, _) = await OpenAsync();

        Activate(Ui.Field<ToolbarItem>(reader, "BookmarksToolbarItem"));

        Assert.Empty(Rows(reader));
        Assert.Contains("marcador", Ui.Field<Label>(reader, "BookmarksEmptyLabel").Text);
    }

    [Fact]
    public async Task BookmarkBeyondTheDocument_GoesToItsLastPage()
    {
        var (reader, _, entry) = await OpenAsync(pages: 3);
        await _h.Library.SetBookmarksAsync(entry, [new PdfBookmark { PageIndex = 40, Name = "Editado a mano" }]);
        Activate(Ui.Field<ToolbarItem>(reader, "BookmarksToolbarItem"));

        Ui.Call(reader, "OnBookmarkTapped", new Grid { BindingContext = Rows(reader)[0] }, new TappedEventArgs(null));
        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count == 2 && Idle(reader));

        Assert.Equal(2, _h.Pdf.Document.Rendered[^1].Page);
    }

    [Fact]
    public async Task Rename_AsksWithTheCurrentName_AndUpdatesTheRow()
    {
        var (reader, _, entry) = await OpenAsync();
        await _h.Library.SetBookmarksAsync(entry, [new PdfBookmark { PageIndex = 2, Name = "Página 3" }]);
        Activate(Ui.Field<ToolbarItem>(reader, "BookmarksToolbarItem"));

        _h.PromptAnswers.Enqueue("Tabla de precios");
        Ui.Call(reader, "OnRenameBookmarkClicked", new Button { BindingContext = Rows(reader)[0] }, EventArgs.Empty);
        await Eventually.TrueAsync(() => entry.Bookmarks[0].Name == "Tabla de precios" && !Saving(reader));

        Assert.Equal(("Cambiar el nombre", "Página 3"), _h.Prompts.Single());
        Assert.Equal("Tabla de precios", Rows(reader)[0].Name);
        Assert.Equal("Tabla de precios", (await StoredAsync())[0].Name);

        _h.PromptAnswers.Enqueue(null);   // Cancelar no cambia nada
        Ui.Call(reader, "OnRenameBookmarkClicked", new Button { BindingContext = Rows(reader)[0] }, EventArgs.Empty);
        await Eventually.TrueAsync(() => _h.Prompts.Count == 2);
        await Task.Delay(50);
        Assert.Equal("Tabla de precios", entry.Bookmarks[0].Name);
    }

    [Fact]
    public async Task Remove_AsksFirst_AndOnlyRemovesWhenConfirmed()
    {
        var (reader, _, entry) = await OpenAsync();
        await _h.Library.SetBookmarksAsync(entry,
            [new PdfBookmark { PageIndex = 0, Name = "Uno" }, new PdfBookmark { PageIndex = 1, Name = "Dos" }]);
        Activate(Ui.Field<ToolbarItem>(reader, "BookmarksToolbarItem"));

        _h.AlertAnswers.Enqueue(false);
        Ui.Call(reader, "OnRemoveBookmarkClicked", new Button { BindingContext = Rows(reader)[0] }, EventArgs.Empty);
        await Eventually.TrueAsync(() => _h.Alerts.Count == 1);
        await Task.Delay(50);
        Assert.Equal(2, entry.Bookmarks.Count);
        Assert.Contains("«Uno»", _h.Alerts[0].Message);

        _h.AlertAnswers.Enqueue(true);
        Ui.Call(reader, "OnRemoveBookmarkClicked", new Button { BindingContext = Rows(reader)[0] }, EventArgs.Empty);
        await Eventually.TrueAsync(() => entry.Bookmarks.Count == 1 && !Saving(reader));

        Assert.Equal(new[] { "Dos" }, Rows(reader).Select(r => r.Name));
        Assert.Equal(new[] { "Dos" }, (await StoredAsync()).Select(b => b.Name));
        Assert.Equal("ic_bookmark_dark.png", ToggleIcon(reader));   // la pagina 1 ya no esta marcada
    }

    [Fact]
    public async Task SaveFailure_IsExplained_AndNothingChangesOnScreen()
    {
        var (reader, _, entry) = await OpenAsync();
        _h.Flaky.SetBookmarksThrows = new IOException("disco lleno");

        _h.PromptAnswers.Enqueue("Uno");
        Activate(Toggle(reader));
        await Eventually.TrueAsync(() => _h.Alerts.Count == 1 && !Saving(reader));

        Assert.Equal("Error", _h.Alerts[0].Title);
        Assert.Equal(_h.Localization["error_bookmarks"], _h.Alerts[0].Message);
        Assert.DoesNotContain("disco lleno", _h.Alerts[0].Message);
        Assert.Empty(entry.Bookmarks);
        Assert.Equal("ic_bookmark_dark.png", ToggleIcon(reader));
    }

    [Fact]
    public async Task WhileSaving_TheButtonsDoNothing()
    {
        var (reader, _, entry) = await OpenAsync();
        Ui.Set(reader, "_savingBookmarks", true);
        var row = new BookmarkListItem(new PdfBookmark { PageIndex = 0, Name = "x" }, "x", "Página 1");

        Activate(Toggle(reader));
        Ui.Call(reader, "OnRenameBookmarkClicked", new Button { BindingContext = row }, EventArgs.Empty);
        Ui.Call(reader, "OnRemoveBookmarkClicked", new Button { BindingContext = row }, EventArgs.Empty);
        Ui.Call(reader, "OnRemoveBookmarkClicked", new Button(), EventArgs.Empty);   // sin fila
        await Task.Delay(50);

        Assert.Empty(_h.Prompts);
        Assert.Empty(_h.Alerts);
        Assert.Empty(entry.Bookmarks);
    }

    [Fact]
    public async Task Back_ClosesTheList_BeforeLeavingTheReader()
    {
        var (reader, nav, _) = await OpenAsync();
        Activate(Ui.Field<ToolbarItem>(reader, "BookmarksToolbarItem"));

        Assert.True(reader.SendBackButtonPressed());
        Assert.False(Panel(reader).IsVisible);
        Assert.Same(reader, nav.CurrentPage);

        Activate(Ui.Field<ToolbarItem>(reader, "BookmarksToolbarItem"));
        Ui.Call(reader, "OnBookmarksScrimTapped", null, new TappedEventArgs(null));
        Assert.False(Panel(reader).IsVisible);

        Activate(Ui.Field<ToolbarItem>(reader, "BookmarksToolbarItem"));
        Ui.Field<Button>(reader, "CloseBookmarksButton").SendClicked();
        Assert.False(Panel(reader).IsVisible);
    }

    [Fact]
    public async Task BeforeTheDocumentOpens_TheBookmarkButtonsWait()
    {
        _h.Pdf.Document = new FakePdfDocument(3);
        var entry = await _h.ImportAsync("libro.pdf", 3);
        var reader = ActivatorUtilities.CreateInstance<ReaderPage>(_h.Services, entry);
        var row = new BookmarkListItem(new PdfBookmark { PageIndex = 0, Name = "x" }, "x", "Página 1");

        Activate(Toggle(reader));
        Activate(Ui.Field<ToolbarItem>(reader, "BookmarksToolbarItem"));
        Ui.Call(reader, "OnBookmarkTapped", new Grid { BindingContext = row }, new TappedEventArgs(null));
        await Task.Delay(50);

        Assert.Empty(_h.Prompts);
        Assert.False(Panel(reader).IsVisible);
        Assert.Empty(_h.Pdf.Document.Rendered);
    }

    [Fact]
    public async Task RemovingTheDocumentFromTheLibrary_TakesItsBookmarks()
    {
        var (reader, nav, entry) = await OpenAsync();
        _h.PromptAnswers.Enqueue("Uno");
        Activate(Toggle(reader));
        await Eventually.TrueAsync(() => entry.Bookmarks.Count == 1 && !Saving(reader));
        await nav.PopAsync();

        await _h.Library.RemoveAsync(entry);

        Assert.DoesNotContain("Uno", File.ReadAllText(_h.Temp.Combine("library.json")));
    }
}
