using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace TrackGen.Game;

/// <summary>
/// Plays a signal on the two haptic motors of a DualSense. Over USB the controller is a sound device with four
/// channels, and the last two are the left and right motors. The first two (its speaker) are kept silent.
/// </summary>
/// <param name="render">Fills a buffer of left/right pairs at 48 kHz. Called on this class's own thread.</param>
internal sealed class HapticSpeaker(Action<Span<float>> render) : IDisposable
{
    private const int Rate = 48000;
    private const int Channels = 4;

    // How much signal waits in the queue. Less reacts faster, but gaps appear if the computer is busy.
    private const int Queue = Rate * 14 / 1000;

    private Thread? _thread;
    private volatile bool _stopping;
    private volatile bool _playing;

    /// <summary>True while the motors are being driven. False over Bluetooth or with another controller.</summary>
    public bool Playing => _playing;

    public void Start()
    {
        if (OperatingSystem.IsWindows() && _thread is null)
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "DualSense haptics", Priority = ThreadPriority.Highest };
            _thread.Start();
        }
    }

    public void Dispose()
    {
        _stopping = true;
        _thread?.Join(500);
    }

    [SupportedOSPlatform("windows")]
    private void Run()
    {
        while (!_stopping)
        {
            try
            {
                Play();
            }
            catch (Exception e) when (e is COMException or InvalidCastException or UnauthorizedAccessException)
            {
                // Unplugged, or in use by another program: look again shortly.
            }

            _playing = false;
            for (int i = 0; i < 20 && !_stopping; i++)
            {
                Thread.Sleep(100);
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private void Play()
    {
        var device = FindController();
        if (device is null)
        {
            return;
        }

        var clientId = typeof(IAudioClient).GUID;
        Check(device.Activate(ref clientId, 1, 0, out object made));
        var client = (IAudioClient)made;
        var format = new WaveFormat
        {
            Tag = 0xFFFE,
            Channels = Channels,
            Rate = Rate,
            BytesPerSecond = Rate * Channels * 4,
            BlockSize = Channels * 4,
            Bits = 32,
            ExtraSize = 22,
            ValidBits = 32,
            Mask = 0x33, // front pair and back pair
            Kind = new Guid("00000003-0000-0010-8000-00aa00389b71"), // decimal numbers
        };

        Check(client.GetMixFormat(out nint mix));
        int deviceChannels = Marshal.ReadInt16(mix, 2);
        Marshal.FreeCoTaskMem(mix);
        if (deviceChannels < Channels)
        {
            return;
        }

        const int convertIfNeeded = unchecked((int)0x88000000);
        Check(client.Initialize(0, convertIfNeeded, 400_000, 0, ref format, 0));
        Check(client.GetBufferSize(out int size));
        var renderId = typeof(IAudioRenderClient).GUID;
        Check(client.GetService(ref renderId, out object service));
        var output = (IAudioRenderClient)service;
        var pair = new float[size * 2];
        var all = new float[size * Channels];
        Check(client.Start());
        _playing = true;
        try
        {
            while (!_stopping)
            {
                Check(client.GetCurrentPadding(out int waiting));
                int frames = Math.Min(Math.Min(size, Queue + (Rate / 100)) - waiting, size);
                if (waiting < Queue && frames > 0)
                {
                    render(pair.AsSpan(0, frames * 2));
                    for (int i = 0; i < frames; i++)
                    {
                        all[(i * Channels) + 2] = pair[i * 2];
                        all[(i * Channels) + 3] = pair[(i * 2) + 1];
                    }

                    Check(output.GetBuffer(frames, out nint target));
                    Marshal.Copy(all, 0, target, frames * Channels);
                    Check(output.ReleaseBuffer(frames, 0));
                }

                Thread.Sleep(2);
            }
        }
        finally
        {
            client.Stop();
            Marshal.ReleaseComObject(output);
            Marshal.ReleaseComObject(client);
        }
    }

    [SupportedOSPlatform("windows")]
    private static IDevice? FindController()
    {
        var kind = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!;
        var devices = (IDeviceEnumerator)Activator.CreateInstance(kind)!;
        Check(devices.EnumAudioEndpoints(0, 1, out var list));
        Check(list.GetCount(out int count));
        for (int i = 0; i < count; i++)
        {
            Check(list.Item(i, out var device));
            Check(device.OpenPropertyStore(0, out var properties));
            var name = new PropertyKey { Group = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
            if (properties.GetValue(ref name, out var value) == 0)
            {
                string text = value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) ?? "" : "";
                PropVariantClear(ref value);
                if (text.Contains("DualSense", StringComparison.OrdinalIgnoreCase))
                {
                    return device;
                }
            }
        }

        return null;
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct WaveFormat
    {
        public ushort Tag;
        public ushort Channels;
        public int Rate;
        public int BytesPerSecond;
        public ushort BlockSize;
        public ushort Bits;
        public ushort ExtraSize;
        public ushort ValidBits;
        public int Mask;
        public Guid Kind;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid Group;
        public int Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type;
        public ushort A;
        public ushort B;
        public ushort C;
        public nint Pointer;
        public nint More;
    }

    // Windows audio interfaces. The order of the methods matters, including the ones not used here.
    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int flow, int states, out IDeviceList devices);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceList
    {
        [PreserveSig]
        int GetCount(out int count);

        [PreserveSig]
        int Item(int index, out IDevice device);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig]
        int Activate(ref Guid id, int context, nint options, [MarshalAs(UnmanagedType.IUnknown)] out object made);

        [PreserveSig]
        int OpenPropertyStore(int access, out IPropertyStore properties);
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out int count);

        [PreserveSig]
        int GetAt(int index, out PropertyKey key);

        [PreserveSig]
        int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport]
    [Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig]
        int Initialize(int mode, int flags, long buffer, long period, ref WaveFormat format, nint session);

        [PreserveSig]
        int GetBufferSize(out int frames);

        [PreserveSig]
        int GetStreamLatency(out long latency);

        [PreserveSig]
        int GetCurrentPadding(out int frames);

        [PreserveSig]
        int IsFormatSupported(int mode, ref WaveFormat format, out nint closest);

        [PreserveSig]
        int GetMixFormat(out nint format);

        [PreserveSig]
        int GetDevicePeriod(out long usual, out long least);

        [PreserveSig]
        int Start();

        [PreserveSig]
        int Stop();

        [PreserveSig]
        int Reset();

        [PreserveSig]
        int SetEventHandle(nint handle);

        [PreserveSig]
        int GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport]
    [Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioRenderClient
    {
        [PreserveSig]
        int GetBuffer(int frames, out nint data);

        [PreserveSig]
        int ReleaseBuffer(int frames, int flags);
    }
}
