using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PDFReader.Models;

/// <summary>
/// A page in the thumbnail column. The picture arrives later, when the page has been drawn small,
/// and goes away again when it leaves the cache, so the row tells the list when either happens.
/// </summary>
public sealed class ThumbnailItem(int pageIndex, string pageText, string description) : INotifyPropertyChanged
{
    private ImageSource? _image;
    private bool _isCurrent;

    public event PropertyChangedEventHandler? PropertyChanged;

    public int PageIndex { get; } = pageIndex;

    /// <summary>Number under the picture, counted from 1.</summary>
    public string PageText { get; } = pageText;

    /// <summary>What the screen reader says for it: "Go to page 12".</summary>
    public string Description { get; } = description;

    public ImageSource? Image
    {
        get => _image;
        set => Set(ref _image, value);
    }

    /// <summary>The page on screen: its thumbnail is highlighted.</summary>
    public bool IsCurrent
    {
        get => _isCurrent;
        set => Set(ref _isCurrent, value);
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
