using Microsoft.Extensions.Logging;
using PDFReader.Pages;
using PDFReader.Services;

namespace PDFReader;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // Gestor global de excepciones (constitucion General 6.12): lo primero, antes de crear nada.
        // Registra en AppDataDirectory/crash.log y avisa sin cerrar la app, en el idioma elegido en
        // la app (que no toca CurrentUICulture, por eso se le pasa).
        SocShared.CrashGuard.Install("PDF Reader", language: () =>
            IPlatformApplication.Current?.Services.GetService<ILocalizationService>()?.CurrentLanguage);

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        // Servicios (constitucion, seccion 4: inyeccion de dependencias para todos los servicios)
        builder.Services.AddSingleton<ILocalizationService, LocalizationService>();
        builder.Services.AddSingleton<ILibraryService, LibraryService>();
        builder.Services.AddSingleton<PendingDocumentQueue>();
        // Sin esta linea la aplicacion abortaba al arrancar: LibraryPage lo pide por constructor
        // y el contenedor no sabia construirlo (CannotResolveService). Mismo fallo que tuvo
        // File Manager el 2026-08-01.
        builder.Services.AddSingleton<UpdateService>();
        // Indice de los documentos (PdfPig): PdfRenderer no lo da.
        builder.Services.AddSingleton<IPdfOutlineReader, PdfPigOutlineReader>();

#if ANDROID
        builder.Services.AddSingleton<IPdfDocumentService, Platforms.Android.AndroidPdfDocumentService>();
#endif

        // Paginas
        // Transitoria, no singleton: si Android rehace la actividad con el proceso vivo, la ventana
        // nueva necesita una biblioteca nueva. La vieja seguia colgada de la barra de la ventana
        // anterior y al reaparecer pedia iconos a servicios ya liberados (ObjectDisposedException,
        // pantalla en negro; visto en la tableta el 2026-12-17). App.CreateWindow suelta la anterior.
        builder.Services.AddTransient<LibraryPage>();
        builder.Services.AddTransient<AboutPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
