using Microsoft.Win32;

namespace Plantoir.Core.Models;

/// <summary>
/// This computer's id as the records shared with the mac carry it
/// (<c>restoreRecord.fields.computer</c>, sharedMediaStore's computer; the
/// mac's <c>SharedMediaStore.thisComputer</c>, its hardware UUID): Windows'
/// <c>MachineGuid</c>, the same for every account and every copy of
/// Plantoir on this computer. ONE function: #912's store reuses it.
/// </summary>
public static class ThisComputer
{
    /// <summary><c>HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid</c>, read from the 64-bit view; <c>unknown-windows</c> when it does not read.</summary>
    public static string Id { get; } = Read();

    private static string Read()
    {
        try
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var cryptography = machine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            if (cryptography?.GetValue("MachineGuid") is string id && id.Length > 0) return id;
        }
        catch (Exception) { /* said as unknown below */ }
        return "unknown-windows";
    }
}
