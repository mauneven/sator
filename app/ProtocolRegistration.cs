using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace Sator;

/// Registers per-user (HKCU, zero UAC elevation required) magnet: protocol and .torrent file association
/// for unpacked Sator builds, including Windows 11 Default Apps Capabilities & SHChangeNotify.
public static class ProtocolRegistration
{
    private const int SHCNE_ASSOCCHANGED = 0x08000000;
    private const uint SHCNF_IDLIST = 0x0000;

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    public static bool IsMagnetRegistered()
    {
        try
        {
            using var hkcu = Registry.CurrentUser.OpenSubKey(@"Software\Classes\magnet\shell\open\command", writable: false);
            if (!string.IsNullOrWhiteSpace(hkcu?.GetValue("") as string))
                return true;
            using var hklm = Registry.LocalMachine.OpenSubKey(@"Software\Classes\magnet\shell\open\command", writable: false);
            if (!string.IsNullOrWhiteSpace(hklm?.GetValue("") as string))
                return true;
            return false;
        }
        catch { return false; }
    }

    /// Registers magnet: and .torrent automatically if nothing is registered yet (or if pointing to an old Sator path).
    /// No-ops cleanly with zero registry writes when already pointing to the current Sator.exe.
    public static void EnsureRegisteredIfMissing()
    {
        if (StartupManager.IsPackaged())
            return;

        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
                return;

            string expectedCmd = $"\"{exePath}\" \"%1\"";
            using var existing = Registry.CurrentUser.OpenSubKey(@"Software\Classes\magnet\shell\open\command", writable: false);
            var cmd = existing?.GetValue("") as string;
            if (string.Equals(cmd, expectedCmd, StringComparison.OrdinalIgnoreCase))
                return;

            if (!IsMagnetRegistered() || (cmd is not null && cmd.Contains("Sator.exe", StringComparison.OrdinalIgnoreCase)))
                RegisterForCurrentUser(exePath);
        }
        catch { }
    }

    public static bool RegisterForCurrentUser(string? customExePath = null)
    {
        if (StartupManager.IsPackaged())
            return true;

        var exePath = string.IsNullOrWhiteSpace(customExePath) ? Environment.ProcessPath : customExePath;
        if (string.IsNullOrWhiteSpace(exePath))
            return false;

        string openCmdValue = $"\"{exePath}\" \"%1\"";
        string iconValue = $"\"{exePath}\",0";

        try
        {
            // 1. Direct magnet: URL protocol handler (used by Chrome, Edge, Firefox, Brave, ShellExecute)
            using (var magnetKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\magnet"))
            {
                magnetKey?.SetValue("", "URL:Magnet Protocol");
                magnetKey?.SetValue("URL Protocol", "");
            }
            using (var magnetIcon = Registry.CurrentUser.CreateSubKey(@"Software\Classes\magnet\DefaultIcon"))
            {
                magnetIcon?.SetValue("", iconValue);
            }
            using (var magnetCmd = Registry.CurrentUser.CreateSubKey(@"Software\Classes\magnet\shell\open\command"))
            {
                magnetCmd?.SetValue("", openCmdValue);
            }

            // 2. Named ProgID for Sator Magnet (for Windows 11 Default Apps)
            using (var magProg = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Sator.Magnet"))
            {
                magProg?.SetValue("", "URL:Magnet Protocol");
                magProg?.SetValue("URL Protocol", "");
            }
            using (var magProgIcon = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Sator.Magnet\DefaultIcon"))
            {
                magProgIcon?.SetValue("", iconValue);
            }
            using (var magProgCmd = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Sator.Magnet\shell\open\command"))
            {
                magProgCmd?.SetValue("", openCmdValue);
            }

            // 3. .torrent file association
            using (var extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.torrent"))
            {
                extKey?.SetValue("", "Sator.Torrent");
            }
            using (var openWith = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.torrent\OpenWithProgids"))
            {
                openWith?.SetValue("Sator.Torrent", Array.Empty<byte>(), RegistryValueKind.None);
            }
            using (var progId = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Sator.Torrent"))
            {
                progId?.SetValue("", "BitTorrent File");
            }
            using (var iconKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Sator.Torrent\DefaultIcon"))
            {
                iconKey?.SetValue("", iconValue);
            }
            using (var openCmd = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Sator.Torrent\shell\open\command"))
            {
                openCmd?.SetValue("", openCmdValue);
            }

            // 4. Windows 11 Default Apps Capabilities & RegisteredApplications
            using (var cap = Registry.CurrentUser.CreateSubKey(@"Software\Sator\Capabilities"))
            {
                cap?.SetValue("ApplicationName", "Sator");
                cap?.SetValue("ApplicationDescription", "Native Windows 11 BitTorrent Client");
            }
            using (var urlAssoc = Registry.CurrentUser.CreateSubKey(@"Software\Sator\Capabilities\URLAssociations"))
            {
                urlAssoc?.SetValue("magnet", "Sator.Magnet");
            }
            using (var fileAssoc = Registry.CurrentUser.CreateSubKey(@"Software\Sator\Capabilities\FileAssociations"))
            {
                fileAssoc?.SetValue(".torrent", "Sator.Torrent");
            }
            using (var regApps = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
            {
                regApps?.SetValue("Sator", @"Software\Sator\Capabilities");
            }

            // Notify Explorer & browsers immediately so magnet: clicks work without reboot
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
