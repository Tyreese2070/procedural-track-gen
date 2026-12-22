namespace TrackGen.Core.Haptics;

/// <summary>
/// One adaptive trigger effect for a DualSense controller. A trigger's travel is split into 10 zones, and the
/// strength runs from 0 to 8.
/// </summary>
public readonly record struct TriggerEffect(TriggerMode Mode, int From = 0, int Strength = 0, int Frequency = 0)
{
    public const int Bytes = 11;

    private const int Zones = 10;

    public static TriggerEffect Off => default;

    /// <summary>Steady resistance from a zone to the end of the travel.</summary>
    public static TriggerEffect Resist(int from, int strength) => new(TriggerMode.Resist, from, strength);

    /// <summary>Pulses from a zone to the end of the travel, a number of times per second.</summary>
    public static TriggerEffect Pulse(int from, int strength, int frequency) => new(TriggerMode.Pulse, from, strength, frequency);

    internal void Write(Span<byte> target)
    {
        target.Clear();
        int strength = Math.Clamp(Strength, 0, 8), from = Math.Clamp(From, 0, Zones - 1);
        if (Mode == TriggerMode.Off || strength == 0 || (Mode == TriggerMode.Pulse && Frequency <= 0))
        {
            target[0] = 0x05;
            return;
        }

        // Each active zone has one bit, plus three bits for its strength.
        uint active = 0, force = 0;
        for (int i = from; i < Zones; i++)
        {
            active |= 1u << i;
            force |= (uint)(strength - 1) << (3 * i);
        }

        target[0] = Mode == TriggerMode.Resist ? (byte)0x21 : (byte)0x26;
        (target[1], target[2]) = ((byte)active, (byte)(active >> 8));
        (target[3], target[4], target[5], target[6]) = ((byte)force, (byte)(force >> 8), (byte)(force >> 16), (byte)(force >> 24));
        target[9] = Mode == TriggerMode.Pulse ? (byte)Math.Clamp(Frequency, 1, 255) : (byte)0;
    }
}

public enum TriggerMode
{
    Off,
    Resist,
    Pulse,
}

/// <summary>Builds the messages that set a DualSense's adaptive triggers. Everything else on it is left alone.</summary>
public static class DualSenseReport
{
    private const int UsbLength = 48;
    private const int BluetoothLength = 78;

    public static byte[] Triggers(TriggerEffect left, TriggerEffect right, bool bluetooth)
    {
        var report = new byte[bluetooth ? BluetoothLength : UsbLength];
        int body = bluetooth ? 2 : 1;
        report[0] = bluetooth ? (byte)0x31 : (byte)0x02;
        if (bluetooth)
        {
            report[1] = 0x02;
        }

        report[body] = 0x04 | 0x08; // only the two triggers are being set
        right.Write(report.AsSpan(body + 10, TriggerEffect.Bytes));
        left.Write(report.AsSpan(body + 21, TriggerEffect.Bytes));
        if (bluetooth)
        {
            uint check = Checksum(report.AsSpan(0, BluetoothLength - 4));
            BitConverter.TryWriteBytes(report.AsSpan(BluetoothLength - 4), check);
        }

        return report;
    }

    /// <summary>Standard CRC-32, starting with the byte that marks a Bluetooth output message.</summary>
    internal static uint Checksum(ReadOnlySpan<byte> data, byte first = 0xA2)
    {
        static uint Add(uint crc, byte b)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }

            return crc;
        }

        uint result = Add(0xFFFFFFFF, first);
        foreach (byte b in data)
        {
            result = Add(result, b);
        }

        return ~result;
    }
}
