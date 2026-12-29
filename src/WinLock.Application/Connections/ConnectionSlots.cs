namespace WinLock.Application.Connections;

/// <summary>
/// Limits the simultaneous connections. A newcomer takes the place of the oldest one that has proved
/// nothing yet: silent clients cannot keep the phone out. Thread-safe.
/// </summary>
internal sealed class ConnectionSlots(int capacity)
{
    private readonly Lock _lock = new();
    private readonly List<Entry> _entries = [];

    /// <summary>Returns false if every place is protected.</summary>
    public bool TryEnter(PhoneConnection connection)
    {
        Entry? evicted = null;
        lock (_lock)
        {
            if (_entries.Count == capacity)
            {
                evicted = _entries.Find(entry => !entry.IsProtected);
                if (evicted is null)
                {
                    return false;
                }

                _entries.Remove(evicted);
            }

            _entries.Add(new Entry(connection));
        }

        // Outside the lock: runs the callbacks of whoever is waiting on that connection.
        evicted?.Connection.Abort();
        return true;
    }

    /// <summary>Keeps the place of a connection whose signature was valid.</summary>
    public void Protect(PhoneConnection connection)
    {
        lock (_lock)
        {
            if (Find(connection) is { } entry)
            {
                entry.IsProtected = true;
            }
        }
    }

    public void Leave(PhoneConnection connection)
    {
        lock (_lock)
        {
            if (Find(connection) is { } entry)
            {
                _entries.Remove(entry);
            }
        }
    }

    private Entry? Find(PhoneConnection connection) =>
        _entries.Find(entry => ReferenceEquals(entry.Connection, connection));

    private sealed class Entry(PhoneConnection connection)
    {
        public PhoneConnection Connection { get; } = connection;

        public bool IsProtected { get; set; }
    }
}
