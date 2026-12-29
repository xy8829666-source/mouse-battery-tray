using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MouseBatteryTray
{
    // Only Logitech's long vendor report collection is opened for HID++ requests.
    internal sealed class Endpoint
    {
        internal string Path;
        internal int UsagePage, Input, Output;
        internal bool Cable;
        internal bool LongReports
        {
            get { return (UsagePage == 0xFF00 || UsagePage == 0xFF43) && Input == 20 && Output == 20; }
        }
    }

    // Model-level product filters only. Never accept an instance path or a serial number.
    internal static class DeviceFilter
    {
        internal static int Number(string value)
        {
            ushort n;
            if (value == null || value.Length != 4 ||
                !ushort.TryParse(value,System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture,out n) || n == 0) return -1;
            return n;
        }
        // Shared product codes for the tested model. Never store individual device data.
        internal const int DefaultVendor=0x046D, DefaultMouse=0xC09B;
        internal const int DefaultReceiver=0xC54D, DefaultWireless=0x40A9;

        internal static int Resolve(string value, int fallback, bool allowOff)
        {
            if (String.IsNullOrEmpty(value)) return fallback;
            if (allowOff && String.Equals(value, "off", StringComparison.OrdinalIgnoreCase)) return 0;
            return Number(value); // An invalid override must never open the default device.
        }
        internal static readonly int Vendor = Resolve(Environment.GetEnvironmentVariable("MBT_VENDOR"),DefaultVendor,false);
        internal static readonly int Mouse = Resolve(Environment.GetEnvironmentVariable("MBT_MOUSE"),DefaultMouse,false);
        internal static readonly int Receiver = Resolve(Environment.GetEnvironmentVariable("MBT_RECEIVER"),DefaultReceiver,true);
        internal static readonly int Wireless = Resolve(Environment.GetEnvironmentVariable("MBT_WIRELESS"),DefaultWireless,false);
        internal static bool Ready
        {
            get { return Vendor>0 && Mouse>0 && Receiver>=0 && Receiver!=Mouse && Wireless>0; }
        }
        internal static bool Matches(string path)
        {
            if (!Ready || string.IsNullOrEmpty(path)) return false;
            string prefix = "vid_" + Vendor.ToString("X4") + "&pid_";
            return path.IndexOf(prefix+Mouse.ToString("X4"),StringComparison.OrdinalIgnoreCase)>=0 ||
              (Receiver>0 && path.IndexOf(prefix+Receiver.ToString("X4"),StringComparison.OrdinalIgnoreCase)>=0);
        }
    }

    internal static class Discovery
    {
        [StructLayout(LayoutKind.Sequential)]
        struct InterfaceData
        {
            internal int Size;
            internal Guid Class;
            internal uint Flags;
            internal IntPtr Reserved;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Attributes { internal int Size; internal ushort Vendor, Product, Version; }

        [StructLayout(LayoutKind.Sequential, Size=64)]
        struct Caps { internal ushort Usage, Page, Input, Output, Feature; }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attributes att);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, out Caps caps);
        [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid g, string s, IntPtr wnd, int flags);
        [DllImport("setupapi.dll", SetLastError=true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid g, int i, ref InterfaceData di);
        [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData di, IntPtr detail, int n, out int len, IntPtr dev);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        internal static extern SafeFileHandle CreateFile(string path, uint access, uint sharing, IntPtr security, uint open, uint flags, IntPtr tmpl);

        internal static List<Endpoint> List()
        {
            Guid hid;
            HidD_GetHidGuid(out hid);
            IntPtr set = SetupDiGetClassDevs(ref hid, null, IntPtr.Zero, 0x12); // PRESENT | DEVICEINTERFACE
            if (set == new IntPtr(-1)) throw new Win32Exception();
            List<Endpoint> result = new List<Endpoint>();
            try
            {
                InterfaceData di = new InterfaceData();
                di.Size = Marshal.SizeOf(di);
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hid, i, ref di); ++i)
                {
                    int bytes;
                    SetupDiGetDeviceInterfaceDetail(set, ref di, IntPtr.Zero, 0, out bytes, IntPtr.Zero);
                    if (bytes < 8 || bytes > 65536) continue;
                    IntPtr buf = Marshal.AllocHGlobal(bytes);
                    string path;
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref di, buf, bytes, out bytes, IntPtr.Zero)) continue;
                        path = Marshal.PtrToStringUni(IntPtr.Add(buf, 4));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                    if (!DeviceFilter.Matches(path)) continue;
                    using (SafeFileHandle h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                    {
                        Attributes a = new Attributes();
                        a.Size = Marshal.SizeOf(a);
                        IntPtr pre;
                        if (h.IsInvalid || !HidD_GetAttributes(h, ref a) || a.Vendor != DeviceFilter.Vendor ||
                            (a.Product != DeviceFilter.Mouse && (DeviceFilter.Receiver==0 || a.Product != DeviceFilter.Receiver)) || !HidD_GetPreparsedData(h, out pre)) continue;
                        try
                        {
                            Caps caps;
                            if (HidP_GetCaps(pre, out caps) != 0x110000 || caps.Page < 0xFF00) continue;
                            result.Add(new Endpoint { Path=path, Cable=a.Product==DeviceFilter.Mouse, UsagePage=caps.Page,
                                Input=caps.Input, Output=caps.Output });
                        }
                        finally { HidD_FreePreparsedData(pre); }
                    }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return result;
        }
    }

    internal sealed class HidChannel : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Overlap { internal IntPtr State, Size; internal long Offset; internal IntPtr Event; }

        [DllImport("kernel32.dll", SetLastError=true)]
        static extern unsafe bool WriteFile(SafeFileHandle h, byte* buf, int size, out int n, ref Overlap ov);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern unsafe bool ReadFile(SafeFileHandle h, byte* buf, int size, out int n, ref Overlap ov);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool GetOverlappedResult(SafeFileHandle h, ref Overlap ov, out int n, bool wait);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h, ref Overlap ov);

        readonly SafeFileHandle file;
        readonly ManualResetEvent signal;
        readonly byte slot;
        int tag;
        bool firstRequest=true;

        internal HidChannel(Endpoint ep, byte address)
        {
            if (!ep.LongReports) throw new ArgumentException("No HID++ long reports");
            file = Discovery.CreateFile(ep.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (file.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                file.Dispose();
                throw new Win32Exception(err);
            }
            signal = new ManualResetEvent(false);
            slot = address;
            tag = Environment.TickCount & 3;
        }

        // Do not release the pinned buffer or stack OVERLAPPED until cancelled I/O has actually ended.
        unsafe int Transfer(bool send, byte[] data, int timeout)
        {
            signal.Reset();
            Overlap op = new Overlap();
            op.Event = signal.SafeWaitHandle.DangerousGetHandle();
            fixed (byte* p = data)
            {
                int count;
                bool done = send ? WriteFile(file, p, data.Length, out count, ref op)
                                 : ReadFile(file, p, data.Length, out count, ref op);
                if (!done)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != 997) throw new Win32Exception(err);
                    if (!signal.WaitOne(timeout))
                    {
                        CancelIoEx(file, ref op);
                        GetOverlappedResult(file, ref op, out count, true);
                        throw new TimeoutException("HID++ timeout");
                    }
                    if (!GetOverlappedResult(file, ref op, out count, false)) throw new Win32Exception();
                }
                return count;
            }
        }

        // Functions used by this program are limited to root, identification and battery queries.
        internal byte[] Ask(byte index, int function, params byte[] parameters)
        {
            byte[] q = new byte[20];
            q[0]=0x11;
            q[1]=slot;
            q[2]=index;
            q[3]=(byte)((function << 4) | (12 + (++tag & 3)));
            Buffer.BlockCopy(parameters, 0, q, 4, parameters.Length);
            if (Transfer(true, q, 450) != q.Length) throw new IOException("Short HID write");
            byte[] r = new byte[20];
            // An idle LIGHTSPEED link can take considerably longer to answer
            // the first request than subsequent ones. Wait without retransmission.
            int deadline = firstRequest ? 2500 : 1200;
            firstRequest=false;
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < deadline)
            {
                int n = Transfer(false, r, Math.Max(1, deadline - (int)sw.ElapsedMilliseconds));
                if (n != 20 || r[0] != 0x11 || r[1] != slot) continue;
                if (r[2] == 0xFF && r[3] == q[2] && r[4] == q[3])
                    throw new IOException("HID++ error 0x" + r[5].ToString("X2"));
                if (r[2] != q[2] || r[3] != q[3]) continue;
                byte[] payload = new byte[16];
                Buffer.BlockCopy(r, 4, payload, 0, 16);
                return payload;
            }
            throw new TimeoutException("No matching HID++ reply");
        }
        internal byte[] Lookup(int feature)
        {
            return Ask(0, 0, (byte)(feature >> 8), (byte)feature);
        }
        public void Dispose() { file.Dispose(); signal.Dispose(); }
    }
}
