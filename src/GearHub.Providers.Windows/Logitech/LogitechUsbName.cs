using Microsoft.Win32;

namespace GearHub.Providers.Windows.Logitech;

/// <summary>
/// Product name of a Logitech USB dongle, taken from the Windows device enumeration.
/// Some dongles (for example the G435 Lightspeed receiver) return no usable HID product string —
/// HidSharp reads a single control character — while Windows keeps the real name on the sibling
/// USB audio interface. Without it the Lightspeed row has no name to match against the Bluetooth
/// row of the same headset, so the widget shows the same headset twice.
/// </summary>
internal static class LogitechUsbName
{
    private const string MediaClassGuid = "{4D36E96C-E325-11CE-BFC1-08002BE10318}";

    /// <summary>Looks up the name of the audio interface that belongs to the same USB device.</summary>
    internal static string? TryFindProductName(string? hidDevicePath)
    {
        if (!TryParseVidPid(hidDevicePath, out var vid, out var pid))
        {
            return null;
        }

        try
        {
            using var usb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
            if (usb is null)
            {
                return null;
            }

            var prefix = $"VID_{vid}&PID_{pid}";

            foreach (var interfaceName in usb.GetSubKeyNames())
            {
                if (!interfaceName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                using var interfaceKey = usb.OpenSubKey(interfaceName);
                if (interfaceKey is null)
                {
                    continue;
                }

                foreach (var instanceName in interfaceKey.GetSubKeyNames())
                {
                    using var instance = interfaceKey.OpenSubKey(instanceName);
                    if (instance is null
                        || !string.Equals(instance.GetValue("ClassGUID") as string, MediaClassGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var friendlyName = instance.GetValue("FriendlyName") as string;
                    if (IsUsableName(friendlyName))
                    {
                        return friendlyName!.Trim();
                    }
                }
            }
        }
        catch
        {
            // The registry is best-effort: a missing key or access error just means no name.
        }

        return null;
    }

    /// <summary>Extracts the vendor and product ids from a HID device path such as <c>hid#vid_046d&amp;pid_0adf&amp;mi_00</c>.</summary>
    internal static bool TryParseVidPid(string? devicePath, out string vid, out string pid)
    {
        vid = string.Empty;
        pid = string.Empty;

        if (string.IsNullOrEmpty(devicePath))
        {
            return false;
        }

        var vidIndex = devicePath.IndexOf("vid_", StringComparison.OrdinalIgnoreCase);
        if (vidIndex < 0 || vidIndex + 8 > devicePath.Length)
        {
            return false;
        }

        var pidIndex = devicePath.IndexOf("pid_", vidIndex, StringComparison.OrdinalIgnoreCase);
        if (pidIndex < 0 || pidIndex + 8 > devicePath.Length)
        {
            return false;
        }

        var candidateVid = devicePath.Substring(vidIndex + 4, 4);
        var candidatePid = devicePath.Substring(pidIndex + 4, 4);

        if (!candidateVid.All(Uri.IsHexDigit) || !candidatePid.All(Uri.IsHexDigit))
        {
            return false;
        }

        vid = candidateVid.ToUpperInvariant();
        pid = candidatePid.ToUpperInvariant();
        return true;
    }

    /// <summary>A real product name: printable, at least a couple of characters, not an INF resource reference.</summary>
    internal static bool IsUsableName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var trimmed = name.Trim();
        return trimmed.Length >= 3
            && !trimmed.StartsWith('@')
            && !trimmed.Any(char.IsControl)
            && trimmed.Any(char.IsLetter);
    }
}
