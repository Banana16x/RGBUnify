using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace RGBUnify
{
    // What kind of PC this is (read once, in the background where it matters - WMI can take a second).
    public static class SystemInfo
    {
        static bool loaded;
        static volatile bool ready;
        static bool laptop;
        static string maker = "", model = "", boardMaker = "", boardProduct = "";
        static List<RamModule> ram = new List<RamModule>();

        public class RamModule
        {
            public string FullName = "", Spec = "", Slot = "";
        }

        // True once everything has been read (the UI only shows these details when they're ready, so it never waits on WMI).
        public static bool Ready { get { return ready; } }

        public static bool IsLaptop { get { Load(); return laptop; } }
        public static string Maker { get { Load(); return maker; } }
        public static string Model { get { Load(); return model; } }
        public static string BoardMaker { get { Load(); return boardMaker; } }
        public static string BoardProduct { get { Load(); return boardProduct; } }
        public static List<RamModule> RamModules { get { Load(); return ram; } }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        ushort[] types = o["ChassisTypes"] as ushort[];
                        if (types == null) continue;
                        // Portable, laptop, notebook, sub-notebook, convertible, detachable...
                        foreach (ushort t in types) if (Array.IndexOf(new ushort[] { 8, 9, 10, 11, 12, 14, 18, 21, 30, 31, 32 }, t) >= 0) laptop = true;
                    }
                using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        maker = ((o["Manufacturer"] as string) ?? "").Trim();
                        model = ((o["Model"] as string) ?? "").Trim();
                    }
                using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        boardMaker = ((o["Manufacturer"] as string) ?? "").Trim();
                        boardProduct = ((o["Product"] as string) ?? "").Trim();
                    }
            }
            catch { }
            try { ram = ReadRam(); } catch { }
            ready = true;
        }

        // The RAM sticks as Windows lists them, e.g. "A-DATA Technology AX5U6000C3016G-DCCARGY", "16 GB DDR5-6000", "DIMMA2".
        static List<RamModule> ReadRam()
        {
            List<RamModule> list = new List<RamModule>();
            using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT * FROM Win32_PhysicalMemory"))
                foreach (System.Management.ManagementObject o in s.Get())
                {
                    RamModule m = new RamModule();
                    m.FullName = (((o["Manufacturer"] as string) ?? "").Trim() + " " + ((o["PartNumber"] as string) ?? "").Trim()).Trim();
                    m.Slot = ((o["DeviceLocator"] as string) ?? "").Trim();
                    string spec = "";
                    try
                    {
                        ulong bytes = Convert.ToUInt64(o["Capacity"]);
                        if (bytes > 0) spec = (bytes / (1024UL * 1024 * 1024)) + " GB";
                    }
                    catch { }
                    string kind = "";
                    try
                    {
                        switch (Convert.ToInt32(o["SMBIOSMemoryType"]))
                        {
                            case 24: kind = "DDR3"; break;
                            case 26: kind = "DDR4"; break;
                            case 30: kind = "LPDDR4"; break;
                            case 34: kind = "DDR5"; break;
                            case 35: kind = "LPDDR5"; break;
                        }
                    }
                    catch { }
                    int speed = 0;
                    try { speed = Convert.ToInt32(o["ConfiguredClockSpeed"]); } catch { }
                    if (speed <= 0) try { speed = Convert.ToInt32(o["Speed"]); } catch { }
                    if (kind.Length > 0) spec = (spec + " " + kind + (speed > 0 ? "-" + speed : "")).Trim();
                    m.Spec = spec;
                    if (m.FullName.Length > 0) list.Add(m);
                }
            return list;
        }

        public static bool MadeBy(string brand)
        {
            return Maker.IndexOf(brand, StringComparison.OrdinalIgnoreCase) >= 0 || BoardMaker.IndexOf(brand, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        [DllImport("kernel32.dll")] static extern uint EnumSystemFirmwareTables(uint provider, byte[] buffer, uint size);

        // True when the BIOS carries a WPBT table: Windows then runs a vendor program from the firmware at every boot,
        // which is how ASUS (Armoury Crate), MSI and Gigabyte reinstall their software after you remove it.
        public static bool HasWpbt()
        {
            try
            {
                const uint ACPI = 0x41435049; // 'ACPI'
                uint size = EnumSystemFirmwareTables(ACPI, null, 0);
                if (size == 0) return false;
                byte[] buf = new byte[size];
                EnumSystemFirmwareTables(ACPI, buf, size);
                for (int i = 0; i + 4 <= buf.Length; i += 4)
                    if (buf[i] == 'W' && buf[i + 1] == 'P' && buf[i + 2] == 'B' && buf[i + 3] == 'T') return true;
            }
            catch { }
            return false;
        }
    }
}
