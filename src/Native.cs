using System;
using System.Runtime.InteropServices;

namespace MouseBatteryTray
{
    internal static class Win
    {
        internal delegate IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        internal struct WindowClass
        {
            internal uint style;
            internal WindowProc proc;
            internal int cbClassExtra, cbWindowExtra;
            internal IntPtr instance,icon,cursor,background;
            internal string menuName,className;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Message
        {
            internal IntPtr hwnd;
            internal uint msg;
            internal IntPtr w,l;
            internal uint time;
            internal int x,y;
            internal uint extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Point { internal int x,y; }

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        internal struct Notify
        {
            internal int size;
            internal IntPtr window;
            internal uint id,flags,callback;
            internal IntPtr icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] internal string tip;
            internal uint state,mask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=256)] internal string body;
            internal uint version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=64)] internal string title;
            internal uint infoFlags;
            internal Guid guid;
            internal IntPtr largeIcon;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct DeviceFilter
        {
            internal int size,type,reserved;
            internal Guid classId;
            internal ushort name;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct LastInput { internal int size; internal uint time; }

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern ushort RegisterClass(ref WindowClass wc);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        internal static extern IntPtr CreateWindowEx(uint ex,string name,string title,uint style,int x,int y,int width,int height,
                                                     IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr DefWindowProc(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetMessage(out Message m,IntPtr hwnd,uint min,uint max);
        [DllImport("user32.dll")] internal static extern bool TranslateMessage(ref Message m);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr DispatchMessage(ref Message m);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern bool PostMessage(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] internal static extern void PostQuitMessage(int code);
        [DllImport("user32.dll")] internal static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern bool SetWindowText(IntPtr hwnd,string title);
        [DllImport("user32.dll")] internal static extern UIntPtr SetTimer(IntPtr hwnd,UIntPtr id,uint ms,IntPtr cb);
        [DllImport("user32.dll")] internal static extern bool KillTimer(IntPtr hwnd,UIntPtr id);
        [DllImport("user32.dll")] internal static extern bool GetLastInputInfo(ref LastInput data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr RegisterDeviceNotification(IntPtr hwnd,ref DeviceFilter filter,uint flags);
        [DllImport("user32.dll")] internal static extern bool UnregisterDeviceNotification(IntPtr handle);
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern int GetSystemMetricsForDpi(int metric,uint dpi);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point pt);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern bool AppendMenu(IntPtr menu,uint flags,IntPtr id,string label);
        [DllImport("user32.dll")] internal static extern bool SetMenuDefaultItem(IntPtr menu,uint id,bool byPos);
        [DllImport("user32.dll")] internal static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll")] internal static extern int TrackPopupMenu(IntPtr h,uint flags,int x,int y,int reserved,IntPtr owner,IntPtr rect);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int MessageBox(IntPtr h,string text,string title,uint style);
        [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] internal static extern bool Shell_NotifyIcon(uint action,ref Notify data);
    }
}
