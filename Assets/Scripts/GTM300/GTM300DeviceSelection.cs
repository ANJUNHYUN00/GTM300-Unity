using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Panacea.GTM300
{
    public static class GTM300DeviceSelection
    {
        private static bool IsGlassesName(string name)
        {
            string key = (name ?? "").Replace("-", "").Replace(" ", "");
            return key.IndexOf("GTM300", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   key.IndexOf("PANACEA", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // This GTM300 reports a generic Windows monitor name. Match the complete
        // PnP model component, never just the DISPLAY number or the resolution.
        public static bool MatchesGlassesMonitor(string deviceId, int width, int height)
        {
            return width == 1920 && height == 1080 && deviceId != null &&
                   deviceId.StartsWith(@"MONITOR\MS_0001\", StringComparison.OrdinalIgnoreCase);
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            public int size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string description;
            public int flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string key;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool EnumDisplayDevicesW(string adapter, int index, ref DisplayDevice device, int flags);

        private static string ActiveMonitorId(string adapter)
        {
            if (string.IsNullOrEmpty(adapter) || !adapter.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase))
                return null;
            var device = new DisplayDevice { size = Marshal.SizeOf<DisplayDevice>() };
            string id = null;
            for (int i = 0; EnumDisplayDevicesW(adapter, i, ref device, 0); i++)
            {
                if ((device.flags & 1) == 0) continue; // DISPLAY_DEVICE_ACTIVE
                if (id != null) return null; // Ambiguous mirrored outputs.
                id = device.id;
            }
            return id;
        }
#endif

        // Unity display indices and the Windows monitor list need not be in the
        // same order. Only attach a name if the resolution is unique in both.
        internal static string[] DisplayNames()
        {
            var displays = Display.displays;
            var names = new string[displays.Length];
            var layout = new List<DisplayInfo>();
            Screen.GetDisplayLayout(layout);
            for (int i = 0; i < displays.Length; i++)
            {
                int w = displays[i].systemWidth, h = displays[i].systemHeight;
                var matches = layout.FindAll(d => d.width == w && d.height == h);
                if (matches.Count == 1 && Array.FindAll(displays, d => d.systemWidth == w && d.systemHeight == h).Length == 1)
                {
                    names[i] = matches[0].name;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                    if (i > 0 && MatchesGlassesMonitor(ActiveMonitorId(names[i]), w, h))
                        names[i] = "GTM300 " + names[i];
#endif
                }
            }
            return names;
        }

        public static int ChooseDisplay(string[] names, string[] args)
        {
            int flag = Array.IndexOf(args, "-gtmDisplay");
            if (flag >= 0)
                return flag+1 < args.Length && int.TryParse(args[flag+1], out int index) &&
                       index >= 0 && index < names.Length ? index : 0;
            int selected = 0;
            for (int i = 1; i < names.Length; i++)
            {
                if (!IsGlassesName(names[i])) continue;
                if (selected != 0) return 0;
                selected = i;
            }
            return selected;
        }

        public static string ChooseMicrophone(string[] devices, string preferred, string[] keywords)
        {
            if (!string.IsNullOrWhiteSpace(preferred))
                return Array.Find(devices, d => string.Equals(d, preferred, StringComparison.OrdinalIgnoreCase)) ?? "";
            string best = "";
            int bestScore = 0;
            foreach (string device in devices)
            {
                if (string.IsNullOrWhiteSpace(device)) continue;
                int score = IsGlassesName(device) ? 2 : 0;
                if (score == 0 && keywords != null && Array.Exists(keywords, k => !string.IsNullOrWhiteSpace(k) &&
                    device.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)) score = 1;
                if (score > bestScore) { best = device; bestScore = score; }
                else if (score == bestScore) best = "";
            }
            return best;
        }
    }
}
