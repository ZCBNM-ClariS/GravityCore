// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WindowDockHub
{
    public static class AudioMuteHelper
    {
        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator
        {
        }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int NotImpl1();
            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            int NotImpl1();
            int NotImpl2();
            [PreserveSig]
            int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        }

        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig]
            int GetCount(out int SessionCount);
            [PreserveSig]
            int GetSession(int SessionCount, out IAudioSessionControl Session);
        }

        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
            int NotImpl1();
        }

        [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            [PreserveSig]
            int GetState(out int pRetVal);
            int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
            int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
            int GetGroupingParam(out Guid pRetVal);
            int SetGroupingParam(ref Guid Override, ref Guid EventContext);
            int RegisterAudioSessionNotification(IntPtr NewNotifications);
            int UnregisterAudioSessionNotification(IntPtr NewNotifications);
            int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig]
            int GetProcessId(out uint pRetVal);
        }

        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            [PreserveSig]
            int GetPeakValue(out float pfPeak);
        }

        [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig]
            int SetMasterVolume(float fLevel, ref Guid EventContext);
            [PreserveSig]
            int GetMasterVolume(out float pfLevel);
            [PreserveSig]
            int SetMute(bool bMute, ref Guid EventContext);
            [PreserveSig]
            int GetMute(out bool pbMute);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32W
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private const int eRender = 0;
        private const int eMultimedia = 1;
        private const int CLSCTX_ALL = 23;
        private const int AudioSessionStateActive = 1;
        private const float ActivePeakThreshold = 0.001f;
        private const uint TH32CS_SNAPPROCESS = 0x00000002;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        private class ProcessSnapshot
        {
            public Dictionary<uint, uint> ParentByPid;
            public Dictionary<uint, string> ExeNameNoExtByPid;

            public ProcessSnapshot()
            {
                ParentByPid = new Dictionary<uint, uint>();
                ExeNameNoExtByPid = new Dictionary<uint, string>();
            }
        }

        private static string NormalizeProcessName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            string s = name.Trim().ToLowerInvariant();
            if (s.EndsWith(".exe", StringComparison.Ordinal))
                s = s.Substring(0, s.Length - 4);
            return s;
        }

        private static ProcessSnapshot CaptureProcessSnapshot()
        {
            ProcessSnapshot snap = new ProcessSnapshot();
            IntPtr hSnap = IntPtr.Zero;
            try
            {
                hSnap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
                if (hSnap == IntPtr.Zero || hSnap == INVALID_HANDLE_VALUE)
                    return snap;

                PROCESSENTRY32W entry = new PROCESSENTRY32W();
                entry.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W));
                if (Process32FirstW(hSnap, ref entry))
                {
                    do
                    {
                        uint pid = entry.th32ProcessID;
                        if (pid != 0)
                        {
                            snap.ParentByPid[pid] = entry.th32ParentProcessID;
                            if (!string.IsNullOrEmpty(entry.szExeFile))
                                snap.ExeNameNoExtByPid[pid] = NormalizeProcessName(entry.szExeFile);
                        }
                    }
                    while (Process32NextW(hSnap, ref entry));
                }
            }
            catch { }
            finally
            {
                if (hSnap != IntPtr.Zero && hSnap != INVALID_HANDLE_VALUE)
                {
                    try { CloseHandle(hSnap); } catch { }
                }
            }
            return snap;
        }

        public static HashSet<uint> GetActiveAudibleProcessIds()
        {
            HashSet<uint> result = new HashSet<uint>();
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioSessionManager2 mgr = null;
            IAudioSessionEnumerator sessionEnum = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
                if (enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia, out device) != 0 || device == null)
                    return result;

                Guid iid = typeof(IAudioSessionManager2).GUID;
                object mgrObj;
                if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out mgrObj) != 0 || mgrObj == null)
                    return result;
                mgr = (IAudioSessionManager2)mgrObj;

                if (mgr.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum == null)
                    return result;

                int count;
                if (sessionEnum.GetCount(out count) != 0 || count <= 0)
                    return result;

                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl ctrl = null;
                    try
                    {
                        if (sessionEnum.GetSession(i, out ctrl) != 0 || ctrl == null) continue;
                        IAudioSessionControl2 ctrl2 = ctrl as IAudioSessionControl2;
                        if (ctrl2 == null) continue;

                        int state;
                        if (ctrl2.GetState(out state) != 0 || state != AudioSessionStateActive) continue;

                        uint spid;
                        if (ctrl2.GetProcessId(out spid) != 0 || spid == 0) continue;

                        ISimpleAudioVolume vol = ctrl as ISimpleAudioVolume;
                        if (vol != null)
                        {
                            bool isMuted;
                            if (vol.GetMute(out isMuted) == 0 && isMuted) continue;
                            float masterVol;
                            if (vol.GetMasterVolume(out masterVol) == 0 && masterVol <= ActivePeakThreshold) continue;
                        }

                        IAudioMeterInformation meter = ctrl as IAudioMeterInformation;
                        if (meter != null)
                        {
                            float peak;
                            if (meter.GetPeakValue(out peak) != 0 || peak <= ActivePeakThreshold) continue;
                        }

                        result.Add(spid);
                    }
                    catch { }
                    finally
                    {
                        if (ctrl != null) try { Marshal.ReleaseComObject(ctrl); } catch { }
                    }
                }
            }
            catch { }
            finally
            {
                if (sessionEnum != null) try { Marshal.ReleaseComObject(sessionEnum); } catch { }
                if (mgr != null) try { Marshal.ReleaseComObject(mgr); } catch { }
                if (device != null) try { Marshal.ReleaseComObject(device); } catch { }
                if (enumerator != null) try { Marshal.ReleaseComObject(enumerator); } catch { }
            }
            return result;
        }

        public static HashSet<string> DetectAudibleAppIds(IList<ManagedAppState> chromiumApps)
        {
            HashSet<string> audibleAppIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (chromiumApps == null || chromiumApps.Count == 0) return audibleAppIds;

            List<ManagedAppState> candidates = new List<ManagedAppState>();
            for (int i = 0; i < chromiumApps.Count; i++)
            {
                ManagedAppState st = chromiumApps[i];
                if (st == null || st.Config == null || !st.IsRunning || st.Config.IsMuted) continue;
                candidates.Add(st);
            }
            if (candidates.Count == 0) return audibleAppIds;

            HashSet<uint> activePids = GetActiveAudibleProcessIds();
            if (activePids.Count == 0) return audibleAppIds;

            ProcessSnapshot snap = CaptureProcessSnapshot();
            Dictionary<uint, string> appIdByRootPid = new Dictionary<uint, string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                uint pid = candidates[i].Pid;
                if (pid != 0 && !appIdByRootPid.ContainsKey(pid))
                    appIdByRootPid[pid] = candidates[i].Config.Id;
            }

            // Pass 1: exact PID or ancestor chain match (up to 8 levels)
            HashSet<uint> matchedPids = new HashSet<uint>();
            foreach (uint ap in activePids)
            {
                uint cur = ap;
                for (int depth = 0; depth < 8 && cur != 0; depth++)
                {
                    string matchedAppId;
                    if (appIdByRootPid.TryGetValue(cur, out matchedAppId))
                    {
                        audibleAppIds.Add(matchedAppId);
                        matchedPids.Add(ap);
                        break;
                    }
                    uint parent;
                    if (!snap.ParentByPid.TryGetValue(cur, out parent) || parent == cur)
                        break;
                    cur = parent;
                }
            }

            // Pass 2: fallback by normalized executable name (covers Chrome AudioService under sibling/launcher tree)
            if (matchedPids.Count < activePids.Count)
            {
                Dictionary<string, string> appIdByExeName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < candidates.Count; i++)
                {
                    ManagedAppState st = candidates[i];
                    string exeKey = NormalizeProcessName(st.Config.ProcessName);
                    if (string.IsNullOrEmpty(exeKey) && st.Pid != 0)
                        snap.ExeNameNoExtByPid.TryGetValue(st.Pid, out exeKey);
                    if (!string.IsNullOrEmpty(exeKey) && !appIdByExeName.ContainsKey(exeKey))
                        appIdByExeName[exeKey] = st.Config.Id;
                }

                if (appIdByExeName.Count > 0)
                {
                    foreach (uint ap in activePids)
                    {
                        if (matchedPids.Contains(ap)) continue;
                        string apExe;
                        if (snap.ExeNameNoExtByPid.TryGetValue(ap, out apExe) && !string.IsNullOrEmpty(apExe))
                        {
                            string matchedAppId;
                            if (appIdByExeName.TryGetValue(apExe, out matchedAppId))
                            {
                                audibleAppIds.Add(matchedAppId);
                            }
                        }
                    }
                }
            }

            return audibleAppIds;
        }

        public static bool SetProcessMuteByNameOrPid(string processName, uint knownPid, bool muted)
        {
            HashSet<uint> targetPids = new HashSet<uint>();
            if (knownPid != 0) targetPids.Add(knownPid);

            if (!string.IsNullOrEmpty(processName))
            {
                try
                {
                    Process[] procs = Process.GetProcessesByName(processName);
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { targetPids.Add((uint)procs[i].Id); } catch { }
                        try { procs[i].Dispose(); } catch { }
                    }
                }
                catch { }
            }

            if (targetPids.Count == 0) return false;
            return SetMuteForPids(targetPids, muted);
        }

        public static bool SetMuteForPids(HashSet<uint> pids, bool muted)
        {
            if (pids == null || pids.Count == 0) return false;
            bool touched = false;
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioSessionManager2 mgr = null;
            IAudioSessionEnumerator sessionEnum = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
                if (enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia, out device) != 0 || device == null)
                    return false;

                Guid iid = typeof(IAudioSessionManager2).GUID;
                object mgrObj;
                if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out mgrObj) != 0 || mgrObj == null)
                    return false;
                mgr = (IAudioSessionManager2)mgrObj;

                if (mgr.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum == null)
                    return false;

                int count;
                if (sessionEnum.GetCount(out count) != 0 || count <= 0)
                    return false;

                Guid ctx = Guid.Empty;
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl ctrl = null;
                    try
                    {
                        if (sessionEnum.GetSession(i, out ctrl) != 0 || ctrl == null) continue;
                        IAudioSessionControl2 ctrl2 = ctrl as IAudioSessionControl2;
                        if (ctrl2 == null) continue;
                        uint spid;
                        if (ctrl2.GetProcessId(out spid) != 0) continue;
                        if (pids.Contains(spid))
                        {
                            ISimpleAudioVolume vol = ctrl as ISimpleAudioVolume;
                            if (vol != null)
                            {
                                vol.SetMute(muted, ref ctx);
                                touched = true;
                            }
                        }
                    }
                    catch { }
                    finally
                    {
                        if (ctrl != null) try { Marshal.ReleaseComObject(ctrl); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("AudioMuteHelper failed", ex);
            }
            finally
            {
                if (sessionEnum != null) try { Marshal.ReleaseComObject(sessionEnum); } catch { }
                if (mgr != null) try { Marshal.ReleaseComObject(mgr); } catch { }
                if (device != null) try { Marshal.ReleaseComObject(device); } catch { }
                if (enumerator != null) try { Marshal.ReleaseComObject(enumerator); } catch { }
            }
            return touched;
        }
    }
}
