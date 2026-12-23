using System.IO;
using Windows.Devices.Enumeration;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Storage.Streams;

namespace GamerDeck.Vision;

public record Camera(string Id, string Name);

/// <summary>Takes one still picture, then lets go of the device so other apps can use it.</summary>
public static class CaptureCard
{
    public static async Task<List<Camera>> ListAsync()
    {
        var found = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
        return found.Select(d => new Camera(d.Id, d.Name)).ToList();
    }

    public static async Task<byte[]> LookAsync(string id)
    {
        using var capture = new MediaCapture();
        await capture.InitializeAsync(new MediaCaptureInitializationSettings
        {
            VideoDeviceId = id,
            StreamingCaptureMode = StreamingCaptureMode.Video,
            MemoryPreference = MediaCaptureMemoryPreference.Cpu
        });
        using var stream = new InMemoryRandomAccessStream();
        await capture.CapturePhotoToStreamAsync(ImageEncodingProperties.CreateJpeg(), stream);
        stream.Seek(0);
        var bytes = new byte[stream.Size];
        await stream.AsStreamForRead().ReadExactlyAsync(bytes);
        return Picture.Shrink(bytes, 1280);
    }
}
