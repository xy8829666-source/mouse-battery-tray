using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Reflection;

namespace MouseBatteryTray
{
    internal static class Paths
    {
        internal static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        internal static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MouseBatteryTrayPreview");
        internal static readonly string Ini = Path.Combine(Data,"settings.ini");
        internal static readonly string GHub = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"LGHUB","lghub.exe");
    }

    internal static class Log
    {
        // Never persist hardware or exception details in this distribution.
        internal static void Once(string message) { System.Diagnostics.Debug.WriteLine(message); }
    }

    internal sealed class Settings
    {
        internal static readonly int[] Intervals={10,30,60,300};
        internal int Seconds=30;
        internal bool Alerts=true;
        internal bool ShowMouse=true;
        int notified;
        internal bool NewUser;

        internal static Settings Load()
        {
            Settings s=new Settings();
            s.NewUser=!File.Exists(Paths.Ini);
            if (s.NewUser) return s;
            try
            {
                foreach(string line in File.ReadAllLines(Paths.Ini))
                {
                    int value;
                    string[] kv=line.Split('=');
                    if(kv.Length!=2 || !int.TryParse(kv[1],out value)) continue;
                    if(kv[0]=="interval" && Array.IndexOf(Intervals,value)>=0) s.Seconds=value;
                    if(kv[0]=="notify") s.Alerts=value!=0;
                    if(kv[0]=="mouseIcon") s.ShowMouse=value!=0;
                    if(kv[0]=="sent") s.notified=value & 7;
                }
            }
            catch(Exception ex) { Log.Once("Read preferences "+ex.GetType().Name); }
            return s;
        }

        internal bool Save()
        {
            try
            {
                Directory.CreateDirectory(Paths.Data);
                string tmp=Paths.Ini+".tmp";
                File.WriteAllText(tmp,"interval="+Seconds+"\r\nnotify="+(Alerts?1:0)+"\r\nsent="+notified+
                    "\r\nmouseIcon="+(ShowMouse?1:0)+"\r\n", Encoding.ASCII);
                if(File.Exists(Paths.Ini)) File.Replace(tmp,Paths.Ini,null);
                else File.Move(tmp,Paths.Ini);
                return true;
            }
            catch(Exception ex) { Log.Once("Write preferences "+ex.GetType().Name); return false; }
        }

        // Mark every crossed threshold even when several are crossed between readings.
        // Recharge only re-arms thresholds the battery has actually recovered past.
        internal int Observe(Reading r)
        {
            return Observe(r, true);
        }

        // Offline tests can replay readings without persisting notification state.
        internal int Observe(Reading r, bool persist)
        {
            if(!r.Valid) return 0;
            int bits = (r.Percent<=20?1:0) | (r.Percent<=10?2:0) | (r.Percent<=5?4:0);
            int old=notified, threshold=0;
            if(r.Charging || r.State==3) notified &= bits;
            else if(r.State==0 && Alerts && (bits & ~notified)!=0)
            {
                threshold=(bits&4)!=0 ? 5 : ((bits&2)!=0 ? 10 : 20);
                notified |= bits;
            }
            if(persist && old!=notified) Save();
            return threshold;
        }
    }

    // Use a normal current-user Shell link. No Run keys or scheduled tasks.
    internal static class Startup
    {
        [ComImport,Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink {}
        [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLink
        {
            void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,IntPtr data,uint flags);
            void GetIDList(out IntPtr p);
            void SetIDList(IntPtr p);
            void GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder s,int n);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string desc);
            void GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder s,int n);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
            void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder s,int n);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int cmd);
            void SetShowCmd(int cmd);
            void GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder s,int n,out int idx);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path,int idx);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path,uint reserved);
            void Resolve(IntPtr window,uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
        internal static readonly string Link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"鼠标电量助手 Preview.lnk");
        internal static bool Enabled
        {
            get
            {
                if(!File.Exists(Link)) return false;
                IShellLink sl=(IShellLink)new ShellLink();
                try
                {
                    ((IPersistFile)sl).Load(Link,0);
                    StringBuilder sb=new StringBuilder(1024);
                    sl.GetPath(sb,sb.Capacity,IntPtr.Zero,4);
                    return string.Equals(sb.ToString(), Paths.Exe, StringComparison.OrdinalIgnoreCase);
                }
                catch(COMException) { return false; }
                finally { Marshal.FinalReleaseComObject(sl); }
            }
        }
        internal static void Set(bool on)
        {
            if(File.Exists(Link))
            {
                if(!Enabled) throw new IOException("启动文件夹已有同名快捷方式，已保留原文件。");
                if(!on) File.Delete(Link);
                return;
            }
            if(!on) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Link));
            IShellLink sl=(IShellLink)new ShellLink();
            try
            {
                sl.SetPath(Paths.Exe);
                sl.SetWorkingDirectory(Path.GetDirectoryName(Paths.Exe));
                sl.SetDescription("在系统托盘显示罗技鼠标电量");
                sl.SetIconLocation(Paths.Exe,0);
                ((IPersistFile)sl).Save(Link,true);
            }
            finally { Marshal.FinalReleaseComObject(sl); }
        }
    }
}
