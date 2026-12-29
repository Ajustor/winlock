using Microsoft.Win32;

namespace WinLock.Setup;

/// <summary>
/// In HKLM\SOFTWARE, that ordinary programs can only read. A temporary folder would let them replace the task to restore.
/// </summary>
internal sealed class RegistryTaskBackup : ITaskBackup
{
    private const string ParentKey = @"SOFTWARE\WinLock";
    private const string Key = ParentKey + @"\Setup";
    private const string ValueName = "PreviousTask";

    public void Save(string? xml)
    {
        using var machine = OpenMachine();
        using var key = machine.CreateSubKey(Key);
        key.SetValue(ValueName, xml ?? "", RegistryValueKind.String);
    }

    public bool TryLoad(out string? xml)
    {
        using var machine = OpenMachine();
        using var key = machine.OpenSubKey(Key);
        var value = key?.GetValue(ValueName) as string;
        xml = string.IsNullOrEmpty(value) ? null : value;
        return value is not null;
    }

    public void Clear()
    {
        using var machine = OpenMachine();
        machine.DeleteSubKeyTree(Key, throwOnMissingSubKey: false);

        bool isEmpty;
        using (var parent = machine.OpenSubKey(ParentKey))
        {
            isEmpty = parent is { SubKeyCount: 0, ValueCount: 0 };
        }

        if (isEmpty)
        {
            machine.DeleteSubKey(ParentKey, throwOnMissingSubKey: false);
        }
    }

    private static RegistryKey OpenMachine() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
}
