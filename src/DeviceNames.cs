using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace RGBUnify
{
    // Simple names for the device list ("RAM stick 1", "B650 Gaming Plus WiFi"), and the full names behind them.
    public static class DeviceNames
    {
        // Board makers whose name OpenRGB puts in front of the model; the model alone is enough on screen.
        static readonly string[] BoardMakers = { "MSI", "ASUS", "ASUSTeK", "Gigabyte", "GIGABYTE", "ASRock", "Biostar", "EVGA", "NZXT" };

        public static string Friendly(RgbDevice d, List<RgbDevice> all)
        {
            // OpenRGB calls every RGB RAM stick after its lighting chip ("ENE DRAM"): number them instead.
            if (d.TypeName == "RAM")
            {
                int n = 0, mine = 0;
                foreach (RgbDevice x in all)
                    if (x.TypeName == "RAM") { n++; if (x == d) mine = n; }
                return "RAM stick " + Math.Max(1, mine);
            }
            string name = (d.Name ?? "").Trim();
            // "Glorious Model O / O-": one driver covers several models; the first is plenty.
            int slash = name.IndexOf(" / ");
            if (slash > 0) name = name.Substring(0, slash).Trim();
            if (d.TypeName == "Motherboard")
            {
                // "MSI B650 GAMING PLUS WIFI (MS-7E26)" -> "B650 Gaming Plus WiFi"
                name = Regex.Replace(name, @"\s*\([^)]*\)\s*$", "");
                name = StripMaker(name, d.Vendor);
                name = TidyCaps(name);
            }
            return name.Length > 0 ? name : (d.Name ?? "");
        }

        static string StripMaker(string name, string vendor)
        {
            List<string> makers = new List<string>(BoardMakers);
            if (!string.IsNullOrEmpty(vendor)) makers.Insert(0, vendor.Trim());
            foreach (string m in makers)
                if (m.Length > 0 && name.Length > m.Length + 1 && name.StartsWith(m + " ", StringComparison.OrdinalIgnoreCase))
                    return name.Substring(m.Length + 1).Trim();
            return name;
        }

        // Board names come in capitals. Words get normal capitals ("GAMING" -> "Gaming"); model numbers (B650, X870E-A)
        // and short series names (ROG, TUF, MAG, AX) stay as they are.
        static string TidyCaps(string name)
        {
            string[] words = name.Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                string w = words[i];
                if (w.Length == 0 || !Regex.IsMatch(w, "^[A-Z]+$")) continue;
                if (w == "WIFI") words[i] = "WiFi";
                else if (w == "PRO" || w == "MAX") words[i] = w.Substring(0, 1) + w.Substring(1).ToLowerInvariant();
                else if (w.Length >= 4) words[i] = w.Substring(0, 1) + w.Substring(1).ToLowerInvariant();
            }
            return string.Join(" ", words);
        }

        // Text for the "?" next to a name: the full name, who made it, and what it is.
        public static string Details(RgbDevice d)
        {
            List<string> lines = new List<string>();
            string type = Lang.T("type:" + d.TypeName);
            if (type.StartsWith("type:")) type = d.TypeName;
            if (d.TypeName == "RAM")
            {
                lines.Add(RamDetails(d));
            }
            else if (d.TypeName == "Motherboard" && SystemInfo.Ready && SystemInfo.BoardProduct.Length > 0)
            {
                lines.Add("Full name: " + SystemInfo.BoardProduct);
                if (SystemInfo.BoardMaker.Length > 0) lines.Add("Made by: " + SystemInfo.BoardMaker);
                if (!SameText(d.Name, SystemInfo.BoardProduct)) lines.Add("Lighting controller: " + d.Name);
            }
            else
            {
                lines.Add("Full name: " + d.Name);
                if (!string.IsNullOrEmpty(d.Vendor)) lines.Add("Made by: " + d.Vendor);
            }
            lines.Add("Type: " + type + "  •  " + d.LedCount + " LEDs");
            return string.Join("\n", lines.ToArray());
        }

        // The RAM installed in this PC, as Windows reports it. d = one RGB stick (null for the general RAM row).
        public static string RamDetails(RgbDevice d)
        {
            List<string> lines = new List<string>();
            List<SystemInfo.RamModule> mods = SystemInfo.Ready ? SystemInfo.RamModules : new List<SystemInfo.RamModule>();
            bool allSame = mods.Count > 0;
            foreach (SystemInfo.RamModule m in mods) if (m.FullName != mods[0].FullName || m.Spec != mods[0].Spec) allSame = false;
            if (allSame)
            {
                lines.Add("Full name: " + mods[0].FullName);
                if (mods[0].Spec.Length > 0) lines.Add(mods[0].Spec + (mods.Count > 1 ? "  •  " + mods.Count + " sticks of this model installed" : ""));
            }
            else if (mods.Count > 0)
            {
                lines.Add("Installed RAM:");
                foreach (SystemInfo.RamModule m in mods)
                    lines.Add("•  " + m.FullName + (m.Spec.Length > 0 ? ", " + m.Spec : "") + (m.Slot.Length > 0 ? " (" + m.Slot + ")" : ""));
            }
            else
            {
                lines.Add("The RAM sticks in your PC.");
            }
            if (d != null) lines.Add("Lighting controller: " + d.Name);
            return string.Join("\n", lines.ToArray());
        }

        static bool SameText(string a, string b)
        {
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
