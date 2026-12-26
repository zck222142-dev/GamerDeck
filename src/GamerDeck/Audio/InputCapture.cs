using System.Runtime.InteropServices;
using System.Threading;

namespace GamerDeck.Audio;

/// <summary>
/// Listens to one device on its own thread and reports how loud it is.
/// Nothing is saved. Disposing it releases the device, so "muted" really means not listening.
/// </summary>
public sealed class InputCapture : IDisposable
{
    private const uint Loopback = 0x00020000, AutoConvert = 0x80000000, DefaultResample = 0x08000000;
    private const uint SilentBuffer = 0x2;

    private readonly AudioDevice _device;
    private readonly ManualResetEventSlim _stop = new();
    private readonly Thread _thread;
    private volatile float _level;
    private volatile bool _working;

    public InputCapture(AudioDevice device)
    {
        _device = device;
        _thread = new Thread(Run) { IsBackground = true, Name = "Capture " + device.Name };
        _thread.Start();
    }

    /// <summary>Loudness from 0 to 1.</summary>
    public float Level => _level;
    public bool Working => _working;

    private readonly object _gate = new();
    private List<short>? _recording; // in memory only, while the talk key is held

    public void StartRecording() { lock (_gate) _recording = new(16000 * 10); }
    public int RecordedSamples { get { lock (_gate) return _recording?.Count ?? 0; } }

    public short[] StopRecording()
    {
        lock (_gate)
        {
            var samples = _recording?.ToArray() ?? Array.Empty<short>();
            _recording = null;
            return samples;
        }
    }

    private void Run()
    {
        while (!_stop.IsSet)
        {
            try { Listen(); }
            catch (Exception) { /* unplugged or held by another app: try again below */ }
            _working = false;
            _level = 0;
            _stop.Wait(2000);
        }
    }

    private void Listen()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
        enumerator.GetDevice(_device.Id, out var device);
        var iid = typeof(IAudioClient).GUID;
        device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out object activated);
        var client = (IAudioClient)activated;
        try
        {
            var format = WaveFormat.Speech;
            uint flags = AutoConvert | DefaultResample | (_device.IsDesktop ? Loopback : 0);
            client.Initialize(0 /* shared */, flags, 2_000_000 /* 200 ms */, 0, ref format, IntPtr.Zero);
            var captureId = typeof(IAudioCaptureClient).GUID;
            client.GetService(ref captureId, out object service);
            var capture = (IAudioCaptureClient)service;
            client.Start();
            _working = true;

            var samples = new short[8000];
            while (!_stop.Wait(30))
            {
                float peak = 0;
                capture.GetNextPacketSize(out uint next);
                while (next > 0)
                {
                    capture.GetBuffer(out IntPtr data, out uint frames, out uint bufferFlags, out _, out _);
                    if ((bufferFlags & SilentBuffer) == 0)
                    {
                        if (frames > samples.Length) samples = new short[frames];
                        Marshal.Copy(data, samples, 0, (int)frames);
                        peak = Math.Max(peak, Peak(samples.AsSpan(0, (int)frames)));
                        lock (_gate) _recording?.AddRange(samples.AsSpan(0, (int)frames));
                    }
                    capture.ReleaseBuffer(frames);
                    capture.GetNextPacketSize(out next);
                }
                _level = Math.Max(peak, _level * 0.8f); // fall off smoothly
            }
            client.Stop();
        }
        finally { Marshal.ReleaseComObject(client); }
    }

    private static float Peak(ReadOnlySpan<short> samples)
    {
        int max = 0;
        foreach (short sample in samples) max = Math.Max(max, Math.Abs((int)sample));
        return max / 32768f;
    }

    public void Dispose()
    {
        _stop.Set();
        _thread.Join(1000);
    }
}
