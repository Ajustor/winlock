using System.Buffers.Binary;

namespace WinLock.Infrastructure.Guarding;

/// <summary>
/// Only message between the application and the guardian, in both directions: each one is a beat. The
/// guardian repeats the last one it received, which confirms it.
/// </summary>
/// <param name="Sequence">Grows each time the application arms or disarms the guardian.</param>
/// <param name="IsArmed">Whether the guardian must lock Windows if the application stops.</param>
internal readonly record struct GuardMessage(int Sequence, bool IsArmed)
{
    public const int Size = 6;

    private const byte Version = 1;

    public byte[] Encode()
    {
        var bytes = new byte[Size];
        bytes[0] = Version;
        bytes[1] = IsArmed ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2), Sequence);
        return bytes;
    }

    /// <summary>Throws on anything unexpected: the two executables always come from the same build.</summary>
    public static GuardMessage Decode(ReadOnlySpan<byte> bytes) =>
        bytes.Length == Size && bytes[0] == Version && bytes[1] <= 1
            ? new GuardMessage(BinaryPrimitives.ReadInt32LittleEndian(bytes[2..]), bytes[1] == 1)
            : throw new InvalidDataException("Unexpected message.");
}
