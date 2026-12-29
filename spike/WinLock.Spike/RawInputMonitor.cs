using System.Runtime.InteropServices;

namespace WinLock.Spike;

/// <summary>
/// Compte ce que Raw Input voit, pour repérer les contacts qui échappent aux hooks.
/// Du contenu des trames HID, seul le nombre de doigts est lu.
/// </summary>
internal sealed unsafe class RawInputMonitor
{
    private const ushort DigitizerPage = 0x0D;
    private const ushort ContactCountUsage = 0x54;
    private const int HidpStatusSuccess = 0x00110000;

    private static readonly (ushort Page, ushort Usage, string Name)[] Collections =
    [
        (0x01, 0x02, "souris"),
        (0x01, 0x06, "clavier"),
        (DigitizerPage, 0x01, "numériseur externe"),
        (DigitizerPage, 0x02, "stylet"),
        (DigitizerPage, 0x04, "écran tactile"),
        (DigitizerPage, 0x05, "pavé tactile"),
    ];

    private readonly SpikeLog _log;
    private readonly Dictionary<nint, HidDevice> _devices = [];
    private readonly long[] _frames = new long[Collections.Length];
    private readonly uint[] _maxContacts = new uint[Collections.Length];
    private byte[] _buffer = new byte[1024];
    private long _mouseWithDevice;
    private long _mouseWithoutDevice;
    private long _keyboardWithDevice;
    private long _keyboardWithoutDevice;

    public RawInputMonitor(nint window, SpikeLog log)
    {
        _log = log;
        foreach (var (page, usage, name) in Collections)
        {
            var device = new NativeMethods.RawInputDevice
            {
                UsagePage = page,
                Usage = usage,
                Flags = NativeMethods.RIDEV_INPUTSINK,
                Target = window,
            };
            var ok = NativeMethods.RegisterRawInputDevices(in device, 1, (uint)sizeof(NativeMethods.RawInputDevice));
            log.Write(ok
                ? $"Raw Input {name} (0x{page:X2}/0x{usage:X2}) : inscrit"
                : $"Raw Input {name} (0x{page:X2}/0x{usage:X2}) : ÉCHEC, erreur {Marshal.GetLastPInvokeError()}");
        }
    }

    public string Summarize()
    {
        var digitizers = Enumerable.Range(2, Collections.Length - 2)
            .Select(i => $"{Collections[i].Name} {Volatile.Read(ref _frames[i])} trames (max {Volatile.Read(ref _maxContacts[i])} contacts)");
        return $"Raw Input : clavier {Volatile.Read(ref _keyboardWithDevice)} avec périphérique / {Volatile.Read(ref _keyboardWithoutDevice)} sans, "
            + $"souris {Volatile.Read(ref _mouseWithDevice)} avec / {Volatile.Read(ref _mouseWithoutDevice)} sans, "
            + string.Join(", ", digitizers);
    }

    public void OnInput(nint handle)
    {
        var headerSize = (uint)sizeof(NativeMethods.RawInputHeader);
        uint size = 0;
        if (NativeMethods.GetRawInputData(handle, NativeMethods.RID_INPUT, null, ref size, headerSize) != 0 || size < headerSize)
        {
            return;
        }

        if (size > _buffer.Length)
        {
            _buffer = new byte[size];
        }

        fixed (byte* data = _buffer)
        {
            if (NativeMethods.GetRawInputData(handle, NativeMethods.RID_INPUT, data, ref size, headerSize) != size)
            {
                return;
            }

            var header = (NativeMethods.RawInputHeader*)data;
            switch (header->Type)
            {
                case NativeMethods.RIM_TYPEMOUSE:
                    Volatile.Write(ref header->Device == 0 ? ref _mouseWithoutDevice : ref _mouseWithDevice, (header->Device == 0 ? _mouseWithoutDevice : _mouseWithDevice) + 1);
                    break;
                case NativeMethods.RIM_TYPEKEYBOARD:
                    Volatile.Write(ref header->Device == 0 ? ref _keyboardWithoutDevice : ref _keyboardWithDevice, (header->Device == 0 ? _keyboardWithoutDevice : _keyboardWithDevice) + 1);
                    break;
                case NativeMethods.RIM_TYPEHID:
                    OnHidReport(header->Device, data + headerSize, size - headerSize);
                    break;
                default:
                    break;
            }
        }
    }

    // RAWHID : taille d'une trame, nombre de trames, puis les trames.
    private void OnHidReport(nint handle, byte* hid, uint length)
    {
        if (!_devices.TryGetValue(handle, out var device))
        {
            _devices[handle] = device = Identify(handle);
        }

        if (device.Index < 0 || length < 8)
        {
            return;
        }

        var reportSize = *(uint*)hid;
        var reportCount = *(uint*)(hid + 4);
        if (reportSize == 0 || reportCount > (length - 8) / reportSize)
        {
            return;
        }

        if (_frames[device.Index] == 0)
        {
            _log.Write($"Raw Input : premier contact sur {Collections[device.Index].Name}");
        }

        Volatile.Write(ref _frames[device.Index], _frames[device.Index] + reportCount);
        fixed (byte* preparsed = device.PreparsedData)
        {
            for (uint i = 0; preparsed is not null && i < reportCount; i++)
            {
                var status = NativeMethods.HidP_GetUsageValue(
                    0, DigitizerPage, 0, ContactCountUsage, out var contacts, preparsed, hid + 8 + (i * reportSize), reportSize);
                if (status == HidpStatusSuccess && contacts > _maxContacts[device.Index])
                {
                    Volatile.Write(ref _maxContacts[device.Index], contacts);
                    _log.Write($"Raw Input : {contacts} contact(s) simultané(s) sur {Collections[device.Index].Name}");
                }
            }
        }
    }

    private static HidDevice Identify(nint handle)
    {
        var info = new NativeMethods.RawInputDeviceInfo { Size = (uint)sizeof(NativeMethods.RawInputDeviceInfo) };
        var size = info.Size;
        if (handle == 0
            || NativeMethods.GetRawInputDeviceInfo(handle, NativeMethods.RIDI_DEVICEINFO, &info, ref size) is 0 or uint.MaxValue
            || info.Type != NativeMethods.RIM_TYPEHID)
        {
            return new HidDevice(-1, []);
        }

        var (page, usage) = (info.UsagePage, info.Usage);
        var index = Array.FindIndex(Collections, c => c.Page == page && c.Usage == usage);
        uint preparsedSize = 0;
        if (NativeMethods.GetRawInputDeviceInfo(handle, NativeMethods.RIDI_PREPARSEDDATA, null, ref preparsedSize) != 0 || preparsedSize == 0)
        {
            return new HidDevice(index, []);
        }

        var preparsed = new byte[preparsedSize];
        fixed (byte* data = preparsed)
        {
            return NativeMethods.GetRawInputDeviceInfo(handle, NativeMethods.RIDI_PREPARSEDDATA, data, ref preparsedSize) is 0 or uint.MaxValue
                ? new HidDevice(index, [])
                : new HidDevice(index, preparsed);
        }
    }

    private sealed record HidDevice(int Index, byte[] PreparsedData);
}
