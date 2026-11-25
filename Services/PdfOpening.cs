namespace PDFReader.Services;

/// <summary>How the platform classifies an exception thrown while opening a document.</summary>
public enum PdfNativeError
{
    /// <summary>The renderer refused the document because it is encrypted (no password or a wrong one).</summary>
    Security,

    /// <summary>The renderer could not parse the file.</summary>
    InvalidFile,

    /// <summary>Anything else.</summary>
    Other
}

/// <summary>
/// The native calls needed to open a document: whether the file exists, opening a descriptor on it,
/// building the document over that descriptor (with or without password) and telling which kind of
/// platform exception was thrown. On Android they are java.io.File, ParcelFileDescriptor, PdfRenderer
/// and the Java exception types; everything else lives in <see cref="PdfOpening"/>.
/// </summary>
public sealed record PdfNativeOpener<TDescriptor>(
    Func<string, bool> FileExists,
    Func<string, TDescriptor?> OpenDescriptor,
    bool PasswordSupported,
    Func<TDescriptor, string?, IPdfDocument> CreateDocument,
    Func<Exception, PdfNativeError> Classify)
    where TDescriptor : class, IDisposable;

/// <summary>
/// Opening a document apart from the native calls: a missing file, a descriptor that does not open,
/// a password the platform cannot use and the translation of the renderer's exceptions into
/// <see cref="PdfOpenFailure"/>. The descriptor is released whenever the document is not built.
/// Kept apart from the platform code so it can be tested without a device (constitucion, General 8.6).
/// </summary>
public static class PdfOpening
{
    public static IPdfDocument Open<TDescriptor>(PdfNativeOpener<TDescriptor> native, string filePath, string? password)
        where TDescriptor : class, IDisposable
    {
        if (!native.FileExists(filePath))
            throw new PdfOpenException(PdfOpenFailure.Unreadable, $"File not found: {filePath}");

        TDescriptor? descriptor = null;
        try
        {
            descriptor = native.OpenDescriptor(filePath)
                ?? throw new PdfOpenException(PdfOpenFailure.Unreadable, $"Could not open a descriptor for {filePath}");

            if (password is not null && !native.PasswordSupported)
            {
                throw new PdfOpenException(
                    PdfOpenFailure.PasswordUnsupported,
                    "Opening a protected document needs Android 15 or later.");
            }

            return native.CreateDocument(descriptor, password);
        }
        catch (PdfOpenException)
        {
            descriptor?.Dispose();
            throw;
        }
        catch (Exception ex)
        {
            descriptor?.Dispose();
            throw Translate(ex, password, native.Classify(ex));
        }
    }

    /// <summary>
    /// PdfRenderer reports both "needs a password" and "that password is wrong" as a security
    /// exception, and a file it cannot parse as an I/O exception.
    /// </summary>
    public static PdfOpenException Translate(Exception exception, string? password, PdfNativeError kind) => kind switch
    {
        PdfNativeError.Security => PdfOpenException.Protected(password, exception),
        PdfNativeError.InvalidFile => new PdfOpenException(PdfOpenFailure.InvalidDocument, "The document is not a valid PDF.", exception),
        _ => new PdfOpenException(PdfOpenFailure.Unreadable, exception.Message, exception)
    };
}
