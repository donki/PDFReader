using Microsoft.Extensions.DependencyInjection;
using PDFReader.Pages;
using PDFReader.Services;

namespace PDFReader;

public partial class App : Application
{
    private readonly IServiceProvider _services;
    private LibraryPage? _libraryPage;

    public App(IServiceProvider services, ILocalizationService localization)
    {
        InitializeComponent();

        _services = services;

        // Resolve the language before the first page builds its texts.
        localization.Initialize();
    }

    // Pages are resolved here, not injected into the constructor: a page built before
    // InitializeComponent() runs would not find the styles in Application.Resources.
    protected override Window CreateWindow(IActivationState? activationState)
    {
        // Android puede rehacer la actividad con el proceso vivo y pedir otra ventana: cada una con
        // su propia biblioteca, y la anterior deja de escuchar (si no, se quedaria los PDF que
        // llegan de otras apps).
        _libraryPage?.Detach();
        _libraryPage = _services.GetRequiredService<LibraryPage>();
        var window = new Window(new NavigationPage(_libraryPage));
#if DEBUG
        SocShared.AuthorNotes.Attach(window);   // notas de autor: SOLO Debug, desactivado en Release/produccion
#endif
        return window;
    }
}
