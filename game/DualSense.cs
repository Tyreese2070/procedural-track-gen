using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using TrackGen.Core.Haptics;

namespace TrackGen.Game;

/// <summary>
/// Sends adaptive trigger effects to a DualSense, which Godot cannot do itself. It talks to the controller through
/// Windows, on its own thread so the game never waits. On other systems or controllers it quietly does nothing.
/// </summary>
internal sealed class DualSense : IDisposable
{
    private readonly AutoResetEvent _changed = new(false);
    private readonly Lock _gate = new();
    private readonly Thread? _thread;
    private (TriggerEffect Left, TriggerEffect Right) _wanted;
    private volatile bool _stopping;

    public DualSense()
    {
        if (OperatingSystem.IsWindows())
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "DualSense triggers" };
            _thread.Start();
        }
    }

    public void SetTriggers(TriggerEffect left, TriggerEffect right)
    {
        lock (_gate)
        {
            if (_wanted == (left, right))
            {
                return;
            }

            _wanted = (left, right);
        }

        _changed.Set();
    }

    /// <summary>Relaxes the triggers and closes the controller.</summary>
    public void Dispose()
    {
        SetTriggers(TriggerEffect.Off, TriggerEffect.Off);
        _stopping = true;
        _changed.Set();
        _thread?.Join(500);
    }

    private void Run()
    {
        SafeFileHandle? pad = null;
        int size = 0;
        bool bluetooth = false;
        (TriggerEffect Left, TriggerEffect Right) sent = default;
        while (true)
        {
            // Wake for every change, and now and then to look for a controller that was plugged in again.
            _changed.WaitOne(1500);
            (TriggerEffect Left, TriggerEffect Right) wanted;
            lock (_gate)
            {
                wanted = _wanted;
            }

            if (pad is null && wanted != default)
            {
                (pad, size, bluetooth) = Hid.Open();
                sent = default;
            }

            if (pad is not null && wanted != sent)
            {
                byte[] report = DualSenseReport.Triggers(wanted.Left, wanted.Right, bluetooth);
                Array.Resize(ref report, Math.Max(size, report.Length));
                if (Hid.Write(pad, report))
                {
                    sent = wanted;
                }
                else
                {
                    pad.Dispose();
                    pad = null;
                }
            }

            if (_stopping)
            {
                pad?.Dispose();
                return;
            }
        }
    }

    /// <summary>The few Windows calls needed to find the controller and write to it.</summary>
    private static class Hid
    {
        private const uint ReadWrite = 0xC0000000;
        private const uint ShareAll = 3;
        private const uint OpenExisting = 3;
        private const uint PresentInterfaces = 0x12;

        public static (SafeFileHandle? Pad, int ReportSize, bool Bluetooth) Open()
        {
            HidD_GetHidGuid(out var kind);
            nint list = SetupDiGetClassDevs(ref kind, 0, 0, PresentInterfaces);
            if (list == -1)
            {
                return default;
            }

            try
            {
                var item = new InterfaceData { Size = Marshal.SizeOf<InterfaceData>() };
                for (int i = 0; SetupDiEnumDeviceInterfaces(list, 0, ref kind, i, ref item); i++)
                {
                    var detail = new DetailData { Size = nint.Size == 8 ? 8 : 6, Path = "" };
                    if (!SetupDiGetDeviceInterfaceDetail(list, ref item, ref detail, Marshal.SizeOf<DetailData>(), 0, 0))
                    {
                        continue;
                    }

                    // USB paths contain vid_054c&pid_0ce6, Bluetooth paths contain vid&0002054c_pid&0ce6.
                    string path = detail.Path.ToLowerInvariant();
                    bool bluetooth = path.Contains("vid&0002054c");
                    bool sony = bluetooth || path.Contains("vid_054c"), dualSense = path.Contains("0ce6") || path.Contains("0df2");
                    if (!sony || !dualSense)
                    {
                        continue;
                    }

                    var pad = CreateFile(detail.Path, ReadWrite, ShareAll, 0, OpenExisting, 0, 0);
                    if (!pad.IsInvalid && HidD_GetPreparsedData(pad, out nint about))
                    {
                        var caps = default(Caps);
                        HidP_GetCaps(about, ref caps);
                        HidD_FreePreparsedData(about);
                        if (caps.OutputLength > 0)
                        {
                            return (pad, caps.OutputLength, bluetooth);
                        }
                    }

                    pad.Dispose();
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(list);
            }

            return default;
        }

        public static bool Write(SafeFileHandle pad, byte[] report) => WriteFile(pad, report, report.Length, out _, 0);

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid guid);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out nint data);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_FreePreparsedData(nint data);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(nint data, ref Caps caps);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetClassDevsW")]
        private static extern nint SetupDiGetClassDevs(ref Guid kind, nint enumerator, nint window, uint flags);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiEnumDeviceInterfaces(nint list, nint device, ref Guid kind, int index, ref InterfaceData data);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
        private static extern bool SetupDiGetDeviceInterfaceDetail(
            nint list, ref InterfaceData data, ref DetailData detail, int size, nint needed, nint device);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(nint list);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")]
        private static extern SafeFileHandle CreateFile(
            string path, uint access, uint share, nint security, uint creation, uint flags, nint template);

        [DllImport("kernel32.dll")]
        private static extern bool WriteFile(SafeFileHandle file, byte[] data, int length, out int written, nint overlapped);

        [StructLayout(LayoutKind.Sequential)]
        private struct InterfaceData
        {
            public int Size;
            public Guid Kind;
            public int Flags;
            public nint Reserved;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DetailData
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 512)]
            public string Path;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Caps
        {
            public short Usage;
            public short UsagePage;
            public short InputLength;
            public short OutputLength;
            public short FeatureLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)]
            public short[] Rest;
        }
    }
}
