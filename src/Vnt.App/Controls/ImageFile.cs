using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Vnt.App.Controls;

/// <summary>
/// Shows a picture file in an Image: <c>controls:ImageFile.Source="{x:Bind Thumbnail}"</c>. The file is read into memory
/// first, so it's never locked for an image editor, and never cached, so an edited picture shows as it is now. The
/// value is the file's path, optionally followed by <c>|</c> and anything that changes when the file does, such as its
/// time, so a new value loads the file again.
/// </summary>
public static partial class ImageFile
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.RegisterAttached(
        "Source", typeof(string), typeof(ImageFile), new PropertyMetadata(null, OnSourceChanged));

    /// <summary>The width to decode the picture at, for thumbnails; 0 for its own size.</summary>
    public static readonly DependencyProperty DecodeWidthProperty = DependencyProperty.RegisterAttached(
        "DecodeWidth", typeof(int), typeof(ImageFile), new PropertyMetadata(0));

    public static string? GetSource(DependencyObject element) => element.GetValue(SourceProperty) as string;

    public static void SetSource(DependencyObject element, string? value) => element.SetValue(SourceProperty, value);

    public static int GetDecodeWidth(DependencyObject element) => (int)element.GetValue(DecodeWidthProperty);

    public static void SetDecodeWidth(DependencyObject element, int value) => element.SetValue(DecodeWidthProperty, value);

    private static async void OnSourceChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not Image image)
        {
            return;
        }

        image.Source = null;
        if (e.NewValue is not string value || value.Length == 0)
        {
            return;
        }

        string path = value.Split('|')[0];
        try
        {
            byte[] bytes = await Task.Run(() => File.ReadAllBytes(path));
            if (GetSource(image) != value)
            {
                return; // The Image now shows another file, as a list's recycled item does.
            }

            var bitmap = new BitmapImage();
            int width = GetDecodeWidth(image);
            if (width > 0)
            {
                bitmap.DecodePixelWidth = width;
            }

            using (var stream = new MemoryStream(bytes))
            {
                await bitmap.SetSourceAsync(stream.AsRandomAccessStream());
            }

            if (GetSource(image) == value)
            {
                image.Source = bitmap;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException)
        {
            // Missing, locked, or not a picture Windows can read: nothing is shown.
        }
    }
}
