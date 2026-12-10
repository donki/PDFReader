using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using PDFReader.Services;
using AndroidX.Core.View;
using AndroidUri = Android.Net.Uri;
using AndroidView = Android.Views.View;

namespace PDFReader;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    Exported = true,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
// Lets the app show up under "Open with" for PDF files in file managers, mail clients and browsers.
[IntentFilter(
    [Intent.ActionView],
    Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataSchemes = ["content", "file"],
    DataMimeType = "application/pdf")]
// Plenty of file managers hand a PDF over as a generic binary instead of application/pdf, which
// the filter above would miss. Match those by extension, and only by extension, so the app does
// not offer itself for every unknown file on the device.
// DataHost is required: Android ignores pathPattern unless the filter also declares a scheme AND
// a host, and without it this filter would match every octet-stream file on the device.
[IntentFilter(
    [Intent.ActionView],
    Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataSchemes = ["content", "file"],
    DataHost = "*",
    DataMimeTypes = ["application/octet-stream", "application/x-pdf", "binary/octet-stream"],
    DataPathPatterns = [".*\\\\.pdf", ".*\\\\.PDF"])]
public class MainActivity : MauiAppCompatActivity
{
    // Recuerda si el PDF lo mando otra app y copia lo que llega (Services/IncomingIntent.cs).
    private readonly IncomingIntent _incoming = new();

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        AppPlatform.MoveTaskToBack = () => MoveTaskToBack(true);
        AppPlatform.ReturnToCaller = ReturnToCaller;
        AppPlatform.StartEmailChooser = StartEmailChooser;
        AppPlatform.SetPageImageAsync = PageImage.SetAsync;
        AppPlatform.SetFullScreen = SetFullScreen;
        ApplySystemBarInsets();
        HandleIncomingPdf(Intent);
    }

    // Android 15 dibuja de borde a borde: separa el contenido del reloj y de la barra inferior.
    private void ApplySystemBarInsets()
    {
        var content = FindViewById(global::Android.Resource.Id.Content);
        if (content is null) return;
        content.SetBackgroundColor(global::Android.Graphics.Color.ParseColor("#2A1CB8")); // indigo de marca
        ViewCompat.SetOnApplyWindowInsetsListener(content, new SystemBarInsetsListener());
        var controller = Window is not null ? WindowCompat.GetInsetsController(Window, Window.DecorView) : null;
        if (controller is not null)
        {
            controller.AppearanceLightStatusBars = false;
            controller.AppearanceLightNavigationBars = false;
        }
    }

    // Lectura inmersiva: sin reloj ni barra de navegacion; deslizando desde el borde asoman un momento.
    private void SetFullScreen(bool on)
    {
        if (Window is null || WindowCompat.GetInsetsController(Window, Window.DecorView) is not { } controller)
            return;

        controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
        if (on)
            controller.Hide(WindowInsetsCompat.Type.SystemBars());
        else
            controller.Show(WindowInsetsCompat.Type.SystemBars());
    }

    private class SystemBarInsetsListener : Java.Lang.Object, IOnApplyWindowInsetsListener
    {
        public WindowInsetsCompat OnApplyWindowInsets(AndroidView? view, WindowInsetsCompat? insets)
        {
            var consumed = WindowInsetsCompat.Consumed!;
            if (view is null || insets is null) return consumed;
            var bars = insets.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout());
            if (bars is not null) view.SetPadding(bars.Left, bars.Top, bars.Right, bars.Bottom);
            return consumed;
        }
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);

        if (intent is not null)
            Intent = intent;

        HandleIncomingPdf(intent);
    }

    private bool ReturnToCaller() => _incoming.ReturnToCaller(Finish);

    /// <summary>
    /// Copies a PDF handed over by another app into our cache and queues it for the library,
    /// which may not be on screen yet when the intent arrives.
    /// </summary>
    private void HandleIncomingPdf(Intent? intent)
    {
        var uri = intent?.Data;
        var resolver = ContentResolver;
        _ = _incoming.Handle(
            isView: intent?.Action == Intent.ActionView,
            uri: uri?.ToString(),
            launchedFromHistory: intent is not null && (intent.Flags & ActivityFlags.LaunchedFromHistory) != 0,
            services: IPlatformApplication.Current?.Services,
            providerName: () => uri is null ? null : QueryDisplayName(uri),
            lastPathSegment: uri?.LastPathSegment,
            cacheRoot: CacheDir?.AbsolutePath ?? FileSystem.CacheDirectory,
            open: () => uri is null ? null : resolver?.OpenInputStream(uri));
    }

    private string? QueryDisplayName(AndroidUri uri)
    {
        try
        {
            if (uri.Scheme != "content" || ContentResolver is null)
                return null;
            using var cursor = ContentResolver.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
            return cursor is not null && cursor.MoveToFirst() ? cursor.GetString(0) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Opens the system chooser with every installed email app, which is more reliable than
    /// letting the platform pick one for us.
    /// </summary>
    private bool StartEmailChooser(string to, string subject, string body, string chooserTitle)
    {
        var intent = new Intent(Intent.ActionSendto);
        intent.SetData(AndroidUri.Parse($"mailto:{to}"));
        intent.PutExtra(Intent.ExtraSubject, subject);
        intent.PutExtra(Intent.ExtraText, body);

        var chooser = Intent.CreateChooser(intent, chooserTitle);
        if (chooser is null)
            return false;

        StartActivity(chooser);
        return true;
    }
}
