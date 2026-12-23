using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GamerDeck.Vision;

public static class Picture
{
    public static BitmapImage Load(byte[] jpeg)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(jpeg);
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static byte[] Shrink(byte[] jpeg, int maxWidth)
    {
        BitmapSource image = Load(jpeg);
        if (image.PixelWidth > maxWidth)
        {
            double scale = (double)maxWidth / image.PixelWidth;
            image = new TransformedBitmap(image, new ScaleTransform(scale, scale));
        }
        var encoder = new JpegBitmapEncoder { QualityLevel = 75 };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }
}
