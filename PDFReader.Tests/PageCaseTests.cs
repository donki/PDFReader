using Microsoft.Extensions.DependencyInjection;
using PDFReader.Models;
using PDFReader.Pages;
using PDFReader.Services;

namespace PDFReader.Tests;

// Casos de error y ramas raras de las pantallas que no cubrian PageTests.cs: la biblioteca que no
// carga, el borrado que falla, el numero de paginas que no se guarda, la contraseña en el lector,
// dobles toques y trabajo que llega cuando ya no hace falta.

public sealed class LibraryPageCaseTests : IDisposable
{
    private readonly AppHarness _h = new();

    public void Dispose() => _h.Dispose();

    private (LibraryPage Page, NavigationPage Nav) Open()
    {
        var window = (Window)((IApplication)_h.App).CreateWindow(null);
        var nav = (NavigationPage)window.Page!;
        return ((LibraryPage)nav.RootPage, nav);
    }

    private static System.Collections.ObjectModel.ObservableCollection<DocumentListItem> Documents(LibraryPage page) =>
        Ui.Field<System.Collections.ObjectModel.ObservableCollection<DocumentListItem>>(page, "_documents");

    [Fact]
    public async Task ListThatDoesNotLoad_IsExplained()
    {
        _h.Flaky.ListThrows = new IOException("indice roto");
        var (page, _) = Open();

        // Al crear la ventana MAUI ya llama a OnAppearing de la biblioteca.
        await Eventually.TrueAsync(() => _h.Alerts.Count == 1);
        await Task.Delay(100);
        Assert.Single(_h.Alerts);
        Assert.Equal(_h.Localization["error"], _h.Alerts[0].Title);
        Assert.Equal(_h.Localization.Format("error_library", "indice roto"), _h.Alerts[0].Message);
        Assert.Empty(Documents(page));
    }

    [Fact]
    public async Task ListThatFailsWhenRefreshing_KeepsWhatWasShown()
    {
        await _h.ImportAsync("uno.pdf");
        var (page, _) = Open();
        Ui.Call(page, "OnAppearing");
        await Eventually.TrueAsync(() => Documents(page).Count == 1);

        _h.Flaky.ListThrows = new IOException("indice roto");
        _h.Localization.SetLanguage("es");   // cambiar el idioma vuelve a cargar la lista

        await Eventually.TrueAsync(() => _h.Alerts.Count == 1);
        Assert.Contains("indice roto", _h.Alerts[0].Message);
        Assert.Single(Documents(page));
    }

    [Fact]
    public async Task FailedRemoval_IsExplained_AndTheDocumentStays()
    {
        await _h.ImportAsync("quitar.pdf");
        var (page, _) = Open();
        Ui.Call(page, "OnAppearing");
        await Eventually.TrueAsync(() => Documents(page).Count == 1);
        _h.Flaky.RemoveThrows = new UnauthorizedAccessException("solo lectura");
        _h.AlertAnswers.Enqueue(true);

        Ui.Call(page, "OnRemoveClicked", new Button { BindingContext = Documents(page)[0] }, EventArgs.Empty);

        await Eventually.TrueAsync(() => _h.Alerts.Count == 2);
        Assert.Equal(_h.Localization.Format("error_remove", "solo lectura"), _h.Alerts[1].Message);
        Assert.Single(Documents(page));
        Assert.Single(await _h.Library.GetDocumentsAsync());
    }

    [Fact]
    public async Task PageCountThatIsNotSaved_DropsTheImport()
    {
        _h.Flaky.SetPageCountThrows = new IOException("disco lleno");
        _h.Picker.Result = new FileResult(_h.Temp.File("a.pdf", "%PDF"));
        var (page, nav) = Open();

        Ui.Call(page, "OnOpenPdfClicked", null, EventArgs.Empty);

        await Eventually.TrueAsync(() => _h.Alerts.Count == 1);
        Assert.Contains("disco lleno", _h.Alerts[0].Message);
        Assert.Empty(await _h.Library.GetDocumentsAsync());
        Assert.IsType<LibraryPage>(nav.CurrentPage);
        Assert.Equal(1, _h.Pdf.Document.Released);   // el documento abierto para contarlas se cerro
    }

    [Fact]
    public async Task SecondImportWhileOneIsRunning_IsIgnored()
    {
        var (page, _) = Open();
        var gate = Ui.Field<SemaphoreSlim>(page, "_importGate");
        await gate.WaitAsync();   // una importacion en marcha

        await Ui.CallAsync(page, "ImportAndOpenAsync", new MemoryStream("%PDF"u8.ToArray()), "doble.pdf");

        Assert.Empty(await _h.Library.GetDocumentsAsync());
        Assert.Empty(_h.Pdf.Opened);
        gate.Release();
    }

    [Fact]
    public async Task IncomingCopyThatCannotBeDeleted_StillOpens()
    {
        var incoming = _h.Temp.File("incoming/bloqueado.pdf", "%PDF");
        var (page, nav) = Open();
        // Abierto sin compartir el borrado: la copia de la cache no se puede quitar.
        using var locked = new FileStream(incoming, FileMode.Open, FileAccess.Read, FileShare.Read);
        _h.Queue.Enqueue(new PendingDocument(incoming, "bloqueado.pdf"));

        Ui.Call(page, "OnAppearing");

        await Eventually.TrueAsync(() => nav.CurrentPage is ReaderPage);
        Assert.True(File.Exists(incoming));
        Assert.Empty(_h.Alerts);
    }

    [Theory]
    [InlineData(PdfOpenFailure.PasswordProtected, "error_protected")]
    [InlineData(PdfOpenFailure.WrongPassword, "error_protected")]
    [InlineData(PdfOpenFailure.Unreadable, "error_not_pdf")]
    public void FailureTexts(PdfOpenFailure failure, string key)
    {
        // Protegido o contraseña mal no llegan al aviso (antes se pregunta), pero tienen su texto.
        var (page, _) = Open();

        Assert.Equal(_h.Localization[key], Ui.Call(page, "DescribeFailure", failure));
    }
}

public sealed class ReaderPageCaseTests : IDisposable
{
    private readonly AppHarness _h = new();

    public void Dispose()
    {
        Thread.Sleep(400);
        _h.Dispose();
    }

    private async Task<(ReaderPage Reader, NavigationPage Nav, PdfDocumentEntry Entry)> PushAsync(int storedPages = 3, int pages = 3)
    {
        _h.Pdf.Document = new FakePdfDocument(pages);
        var entry = await _h.ImportAsync("libro.pdf", storedPages);
        var reader = ActivatorUtilities.CreateInstance<ReaderPage>(_h.Services, entry);
        var nav = new NavigationPage(new ContentPage());
        await nav.PushAsync(reader);
        Ui.Size(Ui.Field<VisualElement>(reader, "Viewport"), 416, 816);
        return (reader, nav, entry);
    }

    private async Task<(ReaderPage Reader, NavigationPage Nav)> OpenAsync(int pages = 3)
    {
        var (reader, nav, _) = await PushAsync(pages, pages);
        Ui.Call(reader, "OnAppearing");
        await Eventually.TrueAsync(() => (_h.Pdf.Document.Rendered.Count > 0 && Idle(reader)) || nav.CurrentPage != reader);
        return (reader, nav);
    }

    private static bool Idle(ReaderPage reader) => Ui.Field<SemaphoreSlim>(reader, "_renderGate").CurrentCount == 1;

    private static Task<PasswordPromptPage> PromptAsync(NavigationPage nav, PasswordPromptPage? previous = null) =>
        Eventually.TrueAsync(() => nav.Navigation.ModalStack.LastOrDefault() is PasswordPromptPage p && p != previous)
            .ContinueWith(_ => (PasswordPromptPage)nav.Navigation.ModalStack.Last(), TaskScheduler.Default);

    [Fact]
    public async Task PageCountDifferentFromTheLibrary_IsSaved()
    {
        var (reader, nav, entry) = await PushAsync(storedPages: 1, pages: 4);

        Ui.Call(reader, "OnAppearing");
        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count > 0);

        Assert.Equal((entry.Id, 4), _h.Flaky.PageCounts[^1]);
        Assert.Equal(4, (await _h.Library.GetDocumentsAsync())[0].PageCount);
        Assert.Same(reader, nav.CurrentPage);
    }

    [Fact]
    public async Task PageCountThatIsNotSaved_IsExplained_AndClosesTheReader()
    {
        var (reader, nav, _) = await PushAsync(storedPages: 1, pages: 4);
        _h.Flaky.SetPageCountThrows = new IOException("disco lleno");

        Ui.Call(reader, "OnAppearing");

        await Eventually.TrueAsync(() => nav.CurrentPage != reader);
        Assert.Equal(_h.Localization["error_open_title"], _h.Alerts[0].Title);
        Assert.Contains("disco lleno", _h.Alerts[0].Message);
        Assert.Empty(_h.Pdf.Document.Rendered);
    }

    [Fact]
    public async Task WrongPasswordInTheReader_AsksAgain_ThenOpens()
    {
        _h.Pdf.Password = "clave";
        var (reader, nav, _) = await PushAsync();

        Ui.Call(reader, "OnAppearing");

        var prompt = await PromptAsync(nav);
        Assert.False(Ui.Field<Label>(prompt, "ErrorLabel").IsVisible);
        // Mientras se pregunta, el lector no se cierra aunque deje de verse.
        Ui.Call(reader, "OnDisappearing");
        Assert.Equal(0, _h.Pdf.Document.Released);

        Ui.Field<Entry>(prompt, "PasswordEntry").Text = "mala";
        Ui.Field<Button>(prompt, "AcceptButton").SendClicked();
        prompt = await PromptAsync(nav, prompt);
        Assert.True(Ui.Field<Label>(prompt, "ErrorLabel").IsVisible);
        Ui.Field<Entry>(prompt, "PasswordEntry").Text = "clave";
        Ui.Field<Button>(prompt, "AcceptButton").SendClicked();

        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count > 0);
        Assert.Equal(new string?[] { null, "mala", "clave" }, _h.Pdf.Opened.Select(o => o.Password));
        Assert.Same(reader, nav.CurrentPage);
    }

    [Fact]
    public async Task CancelledPasswordInTheReader_ClosesIt_WithoutComplaining()
    {
        _h.Pdf.Password = "clave";
        var (reader, nav, _) = await PushAsync();

        Ui.Call(reader, "OnAppearing");
        var prompt = await PromptAsync(nav);
        Ui.Field<Button>(prompt, "CancelButton").SendClicked();

        await Eventually.TrueAsync(() => nav.CurrentPage != reader);
        Assert.Empty(_h.Alerts);
        Assert.Empty(_h.Pdf.Document.Rendered);
        Assert.False(Ui.Field<VisualElement>(reader, "BusyPanel").IsVisible);
    }

    [Fact]
    public async Task BeforeTheDocumentOpens_TheControlsDoNothing()
    {
        var (reader, _, _) = await PushAsync();

        Ui.Call(reader, "OnGoToPageTapped", null, new TappedEventArgs(null));
        Ui.Field<Entry>(reader, "SearchEntry").Text = "x";
        Ui.Call(reader, "OnSearchSubmitted", null, EventArgs.Empty);
        await Ui.CallAsync(reader, "ShowPageAsync", 0, false, false);
        Ui.Size(Ui.Field<VisualElement>(reader, "Viewport"), 500, 800);   // sin documento: no redibuja
        await Task.Delay(200);

        Assert.Empty(_h.Prompts);
        Assert.Empty(_h.Pdf.Document.Rendered);
        Assert.Empty(_h.Alerts);
    }

    [Fact]
    public async Task ShareDoubleTap_OpensOneSheet()
    {
        var (reader, _) = await OpenAsync();
        Ui.Set(reader, "_sharing", true);   // la primera hoja aun preparandose

        ((IMenuItemController)reader.ToolbarItems[0]).Activate();
        await Task.Delay(50);

        Assert.Empty(_h.Share.Files);
    }

    [Fact]
    public async Task TapWhileAPageIsBeingDrawn_IsIgnored()
    {
        var (reader, _) = await OpenAsync();
        var gate = Ui.Field<SemaphoreSlim>(reader, "_renderGate");
        await gate.WaitAsync();

        await Ui.CallAsync(reader, "ShowPageAsync", 1, false, false);

        Assert.Single(_h.Pdf.Document.Rendered);
        gate.Release();
    }

    [Fact]
    public async Task DisplayWithoutDensity_DrawsAtOnePixelPerDip()
    {
        var (reader, _) = await OpenAsync();
        _h.Display.MainDisplayInfo = new Microsoft.Maui.Devices.DisplayInfo(0, 0, 0,
            Microsoft.Maui.Devices.DisplayOrientation.Portrait, Microsoft.Maui.Devices.DisplayRotation.Rotation0);

        await Ui.CallAsync(reader, "ShowPageAsync", 1, false, false);

        Assert.Equal(400, _h.Pdf.Document.Rendered[^1].Width);   // 400 dips de ancho util x 1
    }

    [Fact]
    public async Task SlowPage_ShowsTheSpinner_AndHidesItAfter()
    {
        var (reader, _) = await OpenAsync();
        _h.Pdf.Document.RenderDelay = TimeSpan.FromMilliseconds(400);
        var busy = Ui.Field<VisualElement>(reader, "BusyPanel");

        Ui.Field<Button>(reader, "NextButton").SendClicked();

        await Eventually.TrueAsync(() => busy.IsVisible);
        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count == 2 && Idle(reader));
        Assert.False(busy.IsVisible);
    }

    [Fact]
    public async Task SpinnerThatArrivesAfterThePage_IsNotShown()
    {
        // En el dispositivo el encargo de poner la rueda puede llegar al hilo principal cuando el
        // dibujo ya acabo y la quito: no debe quedarse puesta.
        var (reader, _) = await OpenAsync();
        var posted = new List<Action>();
        AppPlatform.BeginInvokeOnMainThread = posted.Add;
        _h.Pdf.Document.RenderDelay = TimeSpan.FromMilliseconds(300);

        await Ui.CallAsync(reader, "ShowPageAsync", 1, false, false);
        Assert.NotEmpty(posted);
        foreach (var action in posted)
            action();

        Assert.False(Ui.Field<VisualElement>(reader, "BusyPanel").IsVisible);
    }

    [Fact]
    public async Task SameZoom_ChangesNothing_AndZoomThatComesBack_DoesNotRedraw()
    {
        var (reader, _) = await OpenAsync();
        var container = Ui.Field<Grid>(reader, "PageContainer");

        Ui.Call(reader, "SetZoom", 1.0);   // ya esta en 1
        Ui.Field<Button>(reader, "ZoomInButton").SendClicked();
        Ui.Field<Button>(reader, "ZoomOutButton").SendClicked();   // vuelve antes de asentarse
        await Task.Delay(400);

        Assert.Equal(1.0, container.Scale);
        Assert.Single(_h.Pdf.Document.Rendered);
    }

    [Fact]
    public async Task ResizeToNothing_IsIgnored_AndQuickResizes_DrawOnce()
    {
        var (reader, _) = await OpenAsync();
        var viewport = Ui.Field<VisualElement>(reader, "Viewport");

        Ui.Size(viewport, 0, 0);   // minimizada: nada que dibujar
        Ui.Size(viewport, 700, 800);
        Ui.Size(viewport, 816, 816);   // otra antes de los 150 ms: la primera se descarta

        await Eventually.TrueAsync(() => _h.Pdf.Document.Rendered.Count == 2 && Idle(reader));
        await Task.Delay(300);
        Assert.Equal(2, _h.Pdf.Document.Rendered.Count);
    }

    [Fact]
    public async Task SearchSupersededByClosing_SaysNothing()
    {
        var (reader, _) = await OpenAsync(pages: 5);
        var started = new TaskCompletionSource();
        _h.Pdf.Document.Matches = (page, _) =>
        {
            started.TrySetResult();
            Thread.Sleep(100);
            return [new PdfTextMatch(page, 0.1, 0.1, 0.2, 0.2)];
        };
        Ui.Field<Button>(reader, "SearchButton").SendClicked();
        Ui.Field<Entry>(reader, "SearchEntry").Text = "lento";

        Ui.Call(reader, "OnSearchSubmitted", null, EventArgs.Empty);
        await started.Task;
        Ui.Field<Button>(reader, "CloseSearchButton").SendClicked();   // cancela la busqueda en curso
        await Task.Delay(700);

        Assert.Empty(_h.Alerts);
        Assert.False(Ui.Field<VisualElement>(reader, "SearchBar").IsVisible);
        Assert.Empty(Ui.Field<IReadOnlyList<PdfTextMatch>>(reader, "_matches"));
    }

    [Fact]
    public async Task ProtectedFailureText_IsTheProtectedOne()
    {
        var (reader, _) = await OpenAsync();

        Assert.Equal(_h.Localization["error_protected"], Ui.Call(reader, "DescribeFailure", PdfOpenFailure.WrongPassword));
    }
}

public sealed class LibraryServiceCaseTests : IDisposable
{
    private readonly AppHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task ReadOnlyCopy_IsLogged_AndTheEntryStillGoes()
    {
        var entry = await _h.ImportAsync("solo-lectura.pdf");
        var path = _h.Library.GetFilePath(entry);
        File.SetAttributes(path, FileAttributes.ReadOnly);   // Windows: borrar da UnauthorizedAccessException
        try
        {
            await _h.Library.RemoveAsync(entry);

            Assert.Empty(await _h.Library.GetDocumentsAsync());
            Assert.True(File.Exists(path));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }
}
