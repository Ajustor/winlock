namespace WinLock.Application.Ports;

public sealed class PairingStoreException : Exception
{
    public PairingStoreException()
    {
    }

    public PairingStoreException(string message)
        : base(message)
    {
    }

    public PairingStoreException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
