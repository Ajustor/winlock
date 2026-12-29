using WinLock.Domain;

namespace WinLock.Application.Ports;

/// <summary>One connection of a phone that is paired in Windows.</summary>
/// <param name="Stream">Its failures are always an <see cref="IOException"/>.</param>
/// <param name="Address">
/// Where the connection comes from. It proves nothing by itself: keep it only after a valid signature.
/// </param>
public sealed record PhoneLink(Stream Stream, BluetoothAddress Address);
