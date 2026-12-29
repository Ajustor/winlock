using System.Globalization;
using Microsoft.Win32;

namespace WinLock.Spike;

/// <summary>Relevé en lecture seule : ni fenêtre, ni hook, ni injection.</summary>
internal static unsafe class MachineProbe
{
    private const string PolicySystem = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";

    private static readonly (string Key, string Value, string Meaning)[] Policies =
    [
        (PolicySystem, "InactivityTimeoutSecs", "verrouillage automatique après inactivité (s)"),
        (@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\PolicyManager\current\device\DeviceLock", "MaxInactivityTimeDeviceLock", "idem, imposé par MDM (min)"),
        (@"HKEY_CURRENT_USER\Software\Policies\Microsoft\Windows\Control Panel\Desktop", "ScreenSaveTimeOut", "écran de veille imposé (s)"),
        (@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Policies\System", "DisableLockWorkstation", "1 : LockWorkStation et Win+L désactivés"),
        (PolicySystem, "PromptOnSecureDesktop", "0 : l'UAC ne bascule pas vers le bureau sécurisé"),
        (PolicySystem, "ConsentPromptBehaviorAdmin", "comportement de l'invite UAC"),
        (PolicySystem, "TypeOfAdminApprovalMode", "2 : protection de l'administrateur active"),
        (@"HKEY_CURRENT_USER\Control Panel\Desktop", "LowLevelHooksTimeout", "délai maximal d'un hook bas niveau (ms)"),
    ];

    public static void Run(SpikeLog log)
    {
        log.Print($"Windows {Environment.OSVersion.Version}, process élevé : {WindowInfo.Elevation((uint)Environment.ProcessId)}");

        foreach (var monitor in Monitors.Enumerate())
        {
            log.Print($"Moniteur {monitor.Device} : {monitor.Bounds.Width}x{monitor.Bounds.Height} en ({monitor.Bounds.X}, {monitor.Bounds.Y}), "
                + $"{monitor.Dpi} DPI ({monitor.Dpi * 100 / 96} %){(monitor.IsPrimary ? ", principal" : "")}");
        }

        PrintDigitizers(log);

        var power = SystemInformation.PowerStatus;
        var level = power.BatteryLifePercent is >= 0 and <= 1 ? power.BatteryLifePercent.ToString("P0", CultureInfo.InvariantCulture) : "inconnu";
        log.Print($"Alimentation : {(power.PowerLineStatus == PowerLineStatus.Online ? "secteur" : power.PowerLineStatus.ToString())}, batterie {level}");

        foreach (var (key, value, meaning) in Policies)
        {
            log.Print($"{value} = {Read(key, value)} ({meaning})");
        }
    }

    private static void PrintDigitizers(SpikeLog log)
    {
        var flags = NativeMethods.GetSystemMetrics(NativeMethods.SM_DIGITIZER);
        log.Print($"SM_DIGITIZER = 0x{flags:X2} (tactile intégré : {Has(flags, 0x01)}, externe : {Has(flags, 0x02)}, "
            + $"stylet intégré : {Has(flags, 0x04)}, externe : {Has(flags, 0x08)}, prêt : {Has(flags, 0x80)}), "
            + $"contacts simultanés : {NativeMethods.GetSystemMetrics(NativeMethods.SM_MAXIMUMTOUCHES)}");

        uint count = 0;
        var entrySize = (uint)sizeof(NativeMethods.RawInputDeviceEntry);
        _ = NativeMethods.GetRawInputDeviceList(null, ref count, entrySize);
        var devices = new NativeMethods.RawInputDeviceEntry[count];
        fixed (NativeMethods.RawInputDeviceEntry* first = devices)
        {
            var read = count == 0 ? 0 : NativeMethods.GetRawInputDeviceList(first, ref count, entrySize);
            if (read == uint.MaxValue)
            {
                log.Print("Liste des périphériques d'entrée illisible.");
                return;
            }
        }

        var usages = new List<ushort>();
        foreach (var device in devices)
        {
            var info = new NativeMethods.RawInputDeviceInfo { Size = (uint)sizeof(NativeMethods.RawInputDeviceInfo) };
            var size = info.Size;
            if (device.Type == NativeMethods.RIM_TYPEHID
                && NativeMethods.GetRawInputDeviceInfo(device.Device, NativeMethods.RIDI_DEVICEINFO, &info, ref size) is not (0 or uint.MaxValue)
                && info.UsagePage == 0x0D)
            {
                usages.Add(info.Usage);
            }
        }

        log.Print($"Collections HID : écran tactile {usages.Count(u => u == 0x04)}, pavé tactile de précision {usages.Count(u => u == 0x05)}, "
            + $"stylet {usages.Count(u => u is 0x01 or 0x02)} ; "
            + $"claviers {devices.Count(d => d.Type == NativeMethods.RIM_TYPEKEYBOARD)}, souris {devices.Count(d => d.Type == NativeMethods.RIM_TYPEMOUSE)}");
    }

    private static string Has(int flags, int flag) => (flags & flag) != 0 ? "oui" : "non";

    private static string Read(string key, string value)
    {
        try
        {
            return Registry.GetValue(key, value, null)?.ToString() ?? "non défini";
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return "illisible";
        }
    }
}
