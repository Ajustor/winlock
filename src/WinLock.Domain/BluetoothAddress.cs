using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace WinLock.Domain;

/// <summary>
/// Where the PC finds the phone. It can be imitated: it never proves who the phone is. It must not
/// appear in the logs, so <see cref="ToString"/> does not give it.
/// </summary>
public sealed record BluetoothAddress
{
    private const ulong Max = 0xFFFF_FFFF_FFFF;
    private const int TextLength = 12;

    /// <param name="value">48 bits, not zero.</param>
    public BluetoothAddress(ulong value)
    {
        ArgumentOutOfRangeException.ThrowIfZero(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, Max);
        Value = value;
    }

    public ulong Value { get; }

    /// <summary>Reads what <see cref="ToHex"/> writes.</summary>
    public static bool TryParse(string text, [NotNullWhen(true)] out BluetoothAddress? address)
    {
        ArgumentNullException.ThrowIfNull(text);
        address = text.Length == TextLength
            && ulong.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            && value != 0
            ? new BluetoothAddress(value)
            : null;
        return address is not null;
    }

    /// <summary>12 hexadecimal digits, for the configuration file only.</summary>
    public string ToHex() => Value.ToString("X12", CultureInfo.InvariantCulture);

    public override string ToString() => nameof(BluetoothAddress);
}
