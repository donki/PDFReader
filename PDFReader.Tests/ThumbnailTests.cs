using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Storage;
using PDFReader.Models;
using PDFReader.Pages;
using PDFReader.Services;

namespace PDFReader.Tests;

public sealed class LruCacheTests
{
    [Fact]
    public void WhenFull_DropsTheOneUsedLongestAgo()
    {
        var cache = new LruCache<int, string>(2);

        Assert.Empty(cache.Put(1, "a"));
        Assert.Empty(cache.Put(2, "b"));
        Assert.True(cache.TryGet(1, out var one));   // 1 pasa a ser la mas reciente
        Assert.Equal("a", one);

        Assert.Equal(new[] { 2 }, cache.Put(3, "c"));
        Assert.False(cache.Contains(2));
        Assert.True(cache.Contains(1));
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public void Touch_KeepsAnEntry_AndPuttingItAgainReplacesIt()
    {
        var cache = new LruCache<int, string>(2);
        cache.Put(1, "a");
        cache.Put(2, "b");

        cache.Touch(1);
        cache.Touch(9);   // lo que no esta no cuenta
        Assert.Equal(new[] { 2 }, cache.Put(3, "c"));

        Assert.Empty(cache.Put(3, "c2"));
        Assert.True(cache.TryGet(3, out var three));
        Assert.Equal("c2", three);
        Assert.False(cache.TryGet(2, out _));

        cache.Clear();
        Assert.Equal(0, cache.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => new LruCache<int, int>(0));
    }
}

public sealed class RenderPriorityTests
{
    [Fact]
    public async Task Idle_UntilAPageIsBeingDrawn_AndAgainWhenItEnds()
    {
        var priority = new RenderPriority();
        Assert.False(priority.IsBusy);
        await priority.WaitIdleAsync();

        var first = priority.Begin();
        var second = priority.Begin();
        var wait = priority.WaitIdleAsync();
        Assert.True(priority.IsBusy);

        first.Dispose();
        first.Dispose();   // dos veces no cuenta dos
        await Task.Delay(20);
        Assert.False(wait.IsCompleted);

        second.Dispose();
        await wait.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(priority.IsBusy);
    }

    [Fact]
    public async Task Waiting_CanBeCancelled()
    {
        var priority = new RenderPriority();
        using var busy = priority.Begin();
        using var cancellation = new CancellationTokenSource();

        var wait = priority.WaitIdleAsync(cancellation.Token);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
    }
}

public sealed class ThumbnailLoaderTests
{
    private readonly ConcurrentQueue<int> _rendered = new();
    private readonly ConcurrentQueue<(int Page, bool HasPicture)> _changes = new();

    private ThumbnailLoader New(int pages, int capacity = ThumbnailLoader.DefaultCapacity,
        Func<int, Task<byte[]>>? render = null, Func<CancellationToken, Task>? turn = null) =>
        new(pages,
            render ?? (page => { _rendered.Enqueue(page); return Task.FromResult(new[] { (byte)page }); }),
            turn ?? (_ => Task.CompletedTask),
            (page, png) => _changes.Enqueue((page, png is not null)),
            capacity);

    [Theory]
    [InlineData(10, 15, 4, 200, 60, 6, 19)]      // con margen a cada lado
    [InlineData(0, 3, 4, 200, 60, 0, 7)]         // al principio no hay paginas negativas
    [InlineData(195, 199, 4, 200, 60, 191, 199)] // ni pasado el final
    [InlineData(15, 10, 4, 200, 60, 6, 19)]      // al reves
    [InlineData(-5, 500, 0, 20, 60, 0, 19)]      // fuera del documento
    [InlineData(0, 100, 4, 200, 10, 0, 9)]       // nunca mas de lo que cabe: primero lo que se ve
    [InlineData(0, 0, 4, 0, 60, 0, -1)]          // documento vacio
    public void Window_AddsTheMargin_WithinTheDocumentAndTheCache(int first, int last, int margin, int pages, int capacity, int from, int to) =>
        Assert.Equal((from, to), ThumbnailLoader.Window(first, last, margin, pages, capacity));

    [Fact]
    public async Task DrawsThePagesInViewFirst_ThenThoseAround()
    {
        using var loader = New(200);

        loader.Show(10, 12);
        await Eventually.TrueAsync(() => _rendered.Count == 3 + 2 * ThumbnailLoader.Margin);
        await loader.Worker;

        Assert.Equal(new[] { 10, 11, 12, 6, 7, 8, 9, 13, 14, 15, 16 }, _rendered);
        Assert.True(loader.TryGet(11, out var png));
        Assert.Equal(new byte[] { 11 }, png);
        Assert.All(_changes, change => Assert.True(change.HasPicture));
    }

    [Fact]
    public async Task ScrollingAway_SkipsWhatWasNotDrawnYet_AndKeepsWhatWas()
    {
        var gate = new TaskCompletionSource();
        using var loader = New(200, render: async page => { _rendered.Enqueue(page); await gate.Task; return [(byte)page]; });

        loader.Show(0, 2);
        await Eventually.TrueAsync(() => _rendered.Count == 1);   // la 0, a medio dibujar
        loader.Show(100, 101);
        gate.SetResult();
        await Eventually.TrueAsync(() => _rendered.Count == 1 + 2 + 2 * ThumbnailLoader.Margin);
        await loader.Worker;

        Assert.Equal(new[] { 0, 100, 101, 96, 97, 98, 99, 102, 103, 104, 105 }, _rendered);
        Assert.True(loader.TryGet(0, out _));   // la que ya estaba dibujada se guarda igual

        loader.Show(100, 101);                   // todo listo: no vuelve a dibujar nada
        await loader.Worker;
        Assert.Equal(11, _rendered.Count);
    }

    [Fact]
    public async Task TheCache_IsBounded_AndWhatItDropsIsReported()
    {
        using var loader = New(50, capacity: 3);

        loader.Show(0, 2);
        await Eventually.TrueAsync(() => _rendered.Count == 3);
        await loader.Worker;
        loader.Show(10, 12);
        await Eventually.TrueAsync(() => _rendered.Count == 6);
        await loader.Worker;

        Assert.Equal(3, loader.Capacity);
        Assert.Equal(new[] { 0, 1, 2 }, _changes.Where(c => !c.HasPicture).Select(c => c.Page).Order());
        Assert.False(loader.TryGet(0, out _));
        Assert.True(loader.TryGet(12, out _));
    }

    [Fact]
    public async Task EachThumbnail_WaitsForItsTurn()
    {
        var priority = new RenderPriority();
        var page = priority.Begin();
        using var loader = New(10, turn: token => priority.WaitIdleAsync(token));

        loader.Show(0, 0);
        await Task.Delay(50);
        Assert.Empty(_rendered);   // la pagina que se lee va primero

        page.Dispose();
        await Eventually.TrueAsync(() => _rendered.Count == 1 + ThumbnailLoader.Margin);
    }

    [Fact]
    public async Task APageThatFails_IsNotTriedAgain_AndTheOthersGoOn()
    {
        using var loader = New(3, render: page =>
        {
            _rendered.Enqueue(page);
            return page == 1 ? Task.FromException<byte[]>(new InvalidOperationException("pagina rota")) : Task.FromResult(new[] { (byte)page });
        });

        loader.Show(0, 2);
        await Eventually.TrueAsync(() => _rendered.Count == 3);
        await loader.Worker;
        loader.Show(0, 2);
        await loader.Worker;

        Assert.Equal(new[] { 0, 1, 2 }, _rendered);
        Assert.False(loader.TryGet(1, out _));
        Assert.True(loader.TryGet(2, out _));
    }

    [Fact]
    public async Task Disposing_StopsTheWork_AndThrowsAwayWhatWasBeingDrawn()
    {
        var gate = new TaskCompletionSource();
        var loader = New(20, render: async page => { _rendered.Enqueue(page); await gate.Task; return [(byte)page]; });

        loader.Show(5, 5);
        await Eventually.TrueAsync(() => _rendered.Count == 1);
        loader.Dispose();
        loader.Dispose();
        gate.SetResult();
        await loader.Worker;

        Assert.True(loader.IsDisposed);
        Assert.Single(_rendered);
        Assert.Empty(_changes);
        Assert.False(loader.TryGet(5, out _));

        loader.Show(0, 3);   // cerrado: ya no hace nada
        await Task.Delay(30);
        Assert.Single(_rendered);
    }

    [Fact]
    public async Task ADocumentClosedUnderIt_StopsTheWork()
    {
        using var loader = New(20, render: page =>
        {
            _rendered.Enqueue(page);
            return Task.FromException<byte[]>(new ObjectDisposedException("documento"));
        });

        loader.Show(0, 5);
        await Eventually.TrueAsync(() => _rendered.Count == 1);
        await loader.Worker;

        Assert.Single(_rendered);
    }

    [Fact]
    public async Task CancelledWhileWaitingItsTurn_DrawsNothing()
    {
        var priority = new RenderPriority();
        using var busy = priority.Begin();
        var loader = New(10, turn: token => priority.WaitIdleAsync(token));

        loader.Show(0, 1);
        await Task.Delay(30);
        loader.Dispose();
        await loader.Worker.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Empty(_rendered);
    }

    [Fact]
    public void AnEmptyDocument_HasNothingToDraw()
    {
        using var loader = New(0);

        loader.Show(0, 10);

        Assert.True(loader.Worker.IsCompleted);
        Assert.Empty(_rendered);
    }
}

/// <summary>La columna de miniaturas en el lector, como la usaria alguien.</summary>
public sealed class ReaderThumbnailTests : IDisposable
{
    private const string PreferenceKey = "reader_thumbnails_open";
    private readonly AppHarness _h = new(language: "es");

    public void Dispose()
    {
        Thread.Sleep(400);
        _h.Dispose();
    }

    private async Task<(ReaderPage Reader, NavigationPage Nav)> OpenAsync(int pages = 30, int lastPage = 0, double areaWidth = 0)
    {
        _h.Pdf.Document = new FakePdfDocument(pages);
        var entry = await _h.ImportAsync("libro.pdf", pages);
        entry.LastPageIndex = lastPage;
        var reader = ActivatorUtilities.CreateInstance<ReaderPage>(_h.Services, entry);
        var nav = new NavigationPage(new ContentPage());
        await nav.PushAsync(reader);
        if (areaWidth > 0)
            Ui.Size(Ui.Field<VisualElement>(reader, "ReaderArea"), areaWidth, 816);
        Ui.Size(Ui.Field<VisualElement>(reader, "Viewport"), 416, 816);
        Ui.Call(reader, "OnAppearing");
        await Eventually.TrueAsync(() => MainRenders().Any() && Idle(reader));
        return (reader, nav);
    }

    private static bool Idle(ReaderPage reader) => Ui.Field<SemaphoreSlim>(reader, "_renderGate").CurrentCount == 1;

    private IEnumerable<(int Page, int Width)> Renders() =>
        _h.Pdf.Document.Rendered.ToList().Select(r => (r.Page, r.Width));

    private IEnumerable<int> MainRenders() => Renders().Where(r => r.Width != ThumbnailLoader.RenderWidthPixels).Select(r => r.Page);

    private IEnumerable<int> ThumbnailRenders() => Renders().Where(r => r.Width == ThumbnailLoader.RenderWidthPixels).Select(r => r.Page);

    private static Button Toggle(ReaderPage reader) => Ui.Field<Button>(reader, "ThumbnailsButton");

    private static VisualElement Panel(ReaderPage reader) => Ui.Field<VisualElement>(reader, "ThumbnailsPanel");

    private static List<ThumbnailItem> Items(ReaderPage reader) =>
        ((IEnumerable<ThumbnailItem>)Ui.Field<CollectionView>(reader, "ThumbnailsView").ItemsSource).ToList();

    private static ThumbnailLoader? Loader(ReaderPage reader) => Ui.Field<ThumbnailLoader?>(reader, "_thumbnails");

    [Fact]
    public async Task TheButton_ShowsAndHidesTheColumn_AndTheChoiceIsRemembered()
    {
        var (reader, _) = await OpenAsync();
        Assert.False(Panel(reader).IsVisible);
        Assert.Equal("Mostrar las miniaturas", SemanticProperties.GetDescription(Toggle(reader)));

        Toggle(reader).SendClicked();

        Assert.True(Panel(reader).IsVisible);
        Assert.True(Preferences.Default.Get(PreferenceKey, false));
        Assert.Equal("Ocultar las miniaturas", SemanticProperties.GetDescription(Toggle(reader)));
        var items = Items(reader);
        Assert.Equal(30, items.Count);
        Assert.Equal(new[] { "1", "2", "3" }, items.Take(3).Select(i => i.PageText));
        Assert.Equal("Ir a la página 2", items[1].Description);
        await Eventually.TrueAsync(() => items[0].Image is not null);

        Toggle(reader).SendClicked();

        Assert.False(Panel(reader).IsVisible);
        Assert.False(Preferences.Default.Get(PreferenceKey, true));
        Assert.Null(Loader(reader));
        Assert.All(Items(reader), item => Assert.Null(item.Image));
    }

    [Fact]
    public async Task OpenedLastTime_ItOpensAgain_AfterThePageIsOnScreen()
    {
        Preferences.Default.Set(PreferenceKey, true);
        var (reader, _) = await OpenAsync(lastPage: 10);

        Assert.True(Panel(reader).IsVisible);
        Assert.Equal(10, Renders().First().Page);   // la pagina que se lee, antes que ninguna miniatura
        Assert.NotEqual(ThumbnailLoader.RenderWidthPixels, Renders().First().Width);

        // Las de alrededor de la pagina actual, pequeñas.
        await Eventually.TrueAsync(() => ThumbnailRenders().Count() >= 7);
        Assert.Contains(10, ThumbnailRenders());
        Assert.True(Items(reader)[10].IsCurrent);
        Assert.Equal(1, Items(reader).Count(i => i.IsCurrent));
    }

    [Fact]
    public async Task TheHighlight_FollowsThePage_AndTappingAThumbnailGoesThere()
    {
        Preferences.Default.Set(PreferenceKey, true);
        var (reader, _) = await OpenAsync();

        Ui.Field<Button>(reader, "NextButton").SendClicked();
        await Eventually.TrueAsync(() => MainRenders().Count() == 2 && Idle(reader));
        Assert.True(Items(reader)[1].IsCurrent);
        Assert.False(Items(reader)[0].IsCurrent);

        Ui.Call(reader, "OnThumbnailTapped", new Grid { BindingContext = Items(reader)[20] }, new TappedEventArgs(null));
        await Eventually.TrueAsync(() => MainRenders().Count() == 3 && Idle(reader));

        Assert.Equal(20, MainRenders().Last());
        Assert.True(Items(reader)[20].IsCurrent);
        Assert.Equal("21 / 30", Ui.Field<Label>(reader, "PageLabel").Text);

        // La que ya se esta leyendo no se vuelve a dibujar.
        Ui.Call(reader, "OnThumbnailTapped", new Grid { BindingContext = Items(reader)[20] }, new TappedEventArgs(null));
        await Task.Delay(50);
        Assert.Equal(3, MainRenders().Count());
    }

    [Fact]
    public async Task Scrolling_DrawsThePagesComingIntoView()
    {
        Preferences.Default.Set(PreferenceKey, true);
        var (reader, _) = await OpenAsync(pages: 200);
        await Eventually.TrueAsync(() => Loader(reader)!.Worker.IsCompleted && ThumbnailRenders().Any());
        Assert.DoesNotContain(150, ThumbnailRenders());

        Ui.Call(reader, "OnThumbnailsScrolled", Ui.Field<CollectionView>(reader, "ThumbnailsView"),
            new ItemsViewScrolledEventArgs { FirstVisibleItemIndex = 150, LastVisibleItemIndex = 155 });

        await Eventually.TrueAsync(() => Items(reader)[150].Image is not null && Items(reader)[155].Image is not null);
        Assert.DoesNotContain(100, ThumbnailRenders());   // lo que no se ve no se dibuja
    }

    [Fact]
    public async Task ImmersiveReading_HidesTheColumnAndItsButton_UntilItIsLeft()
    {
        Preferences.Default.Set(PreferenceKey, true);
        var (reader, _) = await OpenAsync();

        Ui.Field<Button>(reader, "ImmersiveButton").SendClicked();
        Assert.False(Panel(reader).IsVisible);
        Assert.False(Toggle(reader).IsVisible);
        Assert.True(Preferences.Default.Get(PreferenceKey, false));   // sigue queriendola

        Ui.Field<Button>(reader, "ExitImmersiveButton").SendClicked();
        Assert.True(Panel(reader).IsVisible);
        Assert.True(Toggle(reader).IsVisible);
    }

    [Fact]
    public async Task OnAWideScreen_TheColumnSitsBesideThePage_AndBackLeavesTheReader()
    {
        Preferences.Default.Set(PreferenceKey, true);
        var (reader, _) = await OpenAsync(areaWidth: 900);
        var viewport = Ui.Field<VisualElement>(reader, "Viewport");

        Assert.Equal((1, 1), (Grid.GetColumn(viewport), Grid.GetColumnSpan(viewport)));

        Assert.False((bool)Ui.Call(reader, "OnBackButtonPressed")!);   // atras no la cierra: no tapa nada
        Assert.True(Panel(reader).IsVisible);
    }

    [Fact]
    public async Task OnANarrowScreen_TheColumnFloatsOverThePage_AndBackClosesIt()
    {
        Preferences.Default.Set(PreferenceKey, true);
        var (reader, _) = await OpenAsync(areaWidth: 392);
        var viewport = Ui.Field<VisualElement>(reader, "Viewport");

        Assert.Equal((0, 2), (Grid.GetColumn(viewport), Grid.GetColumnSpan(viewport)));

        Assert.True((bool)Ui.Call(reader, "OnBackButtonPressed")!);
        Assert.False(Panel(reader).IsVisible);
        Assert.False(Preferences.Default.Get(PreferenceKey, true));
    }

    [Fact]
    public async Task WithoutALayoutYet_TheScreenWidthDecides()
    {
        _h.Display.MainDisplayInfo = new DisplayInfo(2560, 1600, 2, DisplayOrientation.Landscape, DisplayRotation.Rotation90);
        Preferences.Default.Set(PreferenceKey, true);
        var (reader, _) = await OpenAsync();

        Assert.Equal(1, Grid.GetColumnSpan(Ui.Field<VisualElement>(reader, "Viewport")));

        _h.Display.MainDisplayInfo = new DisplayInfo(0, 0, 0, DisplayOrientation.Portrait, DisplayRotation.Rotation0);
        Ui.Call(reader, "ArrangeThumbnails");
        Assert.Equal(2, Grid.GetColumnSpan(Ui.Field<VisualElement>(reader, "Viewport")));
    }

    [Fact]
    public async Task LeavingTheReader_StopsTheThumbnails()
    {
        Preferences.Default.Set(PreferenceKey, true);
        var (reader, _) = await OpenAsync(pages: 200);
        var loader = Loader(reader)!;

        Ui.Call(reader, "OnDisappearing");

        Assert.True(loader.IsDisposed);
        Assert.Null(Loader(reader));
        Assert.False(Panel(reader).IsVisible);

        // Un dibujo que llega tarde, de una columna ya cerrada, no se pinta.
        Ui.Call(reader, "OnThumbnailChanged", loader, 0, new byte[] { 1 });
        Assert.Null(Items(reader)[0].Image);
    }

    [Fact]
    public async Task APictureDroppedByTheCache_LeavesItsRow()
    {
        Preferences.Default.Set(PreferenceKey, true);
        var (reader, _) = await OpenAsync();
        var loader = Loader(reader)!;
        await Eventually.TrueAsync(() => Items(reader)[0].Image is not null);

        Ui.Call(reader, "OnThumbnailChanged", loader, 0, null);
        Ui.Call(reader, "OnThumbnailChanged", loader, 99, new byte[] { 1 });   // fuera del documento: nada

        Assert.Null(Items(reader)[0].Image);
    }
}
