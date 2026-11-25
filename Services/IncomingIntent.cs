using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace PDFReader.Services;

/// <summary>
/// Lo que la actividad de Android hace con cada intent que la arranca o le llega, sin lo nativo:
/// recordar si el PDF lo mando otra app (para que atras vuelva a ella) y, si es un «Abrir con»,
/// copiar el PDF a la cache y encolarlo para la biblioteca. MainActivity solo saca del intent la
/// accion, la URI, las banderas, el nombre que da el proveedor y el flujo del contenido.
/// </summary>
public sealed class IncomingIntent
{
    /// <summary>Categoria de los registros: la de la actividad, como cuando los escribia ella.</summary>
    public const string LogCategory = "PDFReader.MainActivity";

    /// <summary>
    /// True mientras se ve un PDF que mando otra app: atras tiene que volver a ella. Si la actividad
    /// vive en la tarea de esa app, mandar la tarea al fondo dejaria ver el escritorio.
    /// </summary>
    public bool OpenedByAnotherApp { get; private set; }

    /// <summary>
    /// Atiende un intent. <paramref name="isView"/>: es ACTION_VIEW; <paramref name="uri"/>: sus datos;
    /// <paramref name="launchedFromHistory"/>: Android lo repite al volver desde recientes, y entonces
    /// ya no lo mando otra app. Devuelve la copia en marcha, o null si no hay nada que copiar.
    /// </summary>
    public Task? Handle(bool isView, string? uri, bool launchedFromHistory, IServiceProvider? services,
        Func<string?> providerName, string? lastPathSegment, string cacheRoot, Func<Stream?> open)
    {
        OpenedByAnotherApp = isView && uri is not null && !launchedFromHistory;
        if (!isView || uri is null)
            return null;

        var queue = services?.GetService<PendingDocumentQueue>();
        var logger = services?.GetService<ILoggerFactory>()?.CreateLogger(LogCategory);
        if (queue is null)
        {
            logger?.LogError("The document queue is not available; the incoming PDF was ignored.");
            return null;
        }

        var displayName = IncomingDocuments.DisplayName(providerName(), lastPathSegment);
        var cacheFolder = IncomingDocuments.CacheFolder(cacheRoot);

        return Task.Run(() => IncomingDocuments.CopyAndQueue(open, displayName, cacheFolder, queue,
            ex => logger?.LogError(ex, "Could not read the incoming PDF from {Uri}.", uri)));
    }

    /// <summary>
    /// Atras con un PDF de otra app: cierra la actividad (<paramref name="finish"/>) para volver a
    /// ella y devuelve true; si no, false y atras sigue su curso.
    /// </summary>
    public bool ReturnToCaller(Action finish)
    {
        if (!OpenedByAnotherApp)
            return false;

        OpenedByAnotherApp = false;
        finish();
        return true;
    }
}
