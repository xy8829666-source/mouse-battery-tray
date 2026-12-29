using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

[assembly: AssemblyTitle("鼠标电量助手")]
[assembly: AssemblyDescription("Logitech PRO X SUPERLIGHT 2 鼠标电量助手")]
[assembly: AssemblyProduct("MouseBatteryTray")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace MouseBatteryTray
{
    internal sealed class App
    {
        const string ClassName="MouseBatteryTray.Preview.Window";
        const string Name="鼠标电量助手";
        const uint Complete=0x8002;
        const int Poll=1, Change=2, Restore=3;
        readonly Win.WindowProc callback;
        readonly AutoResetEvent request=new AutoResetEvent(false);
        readonly Thread worker;
        readonly Settings settings=Settings.Load();
        IntPtr window,watch;
        TrayIcon icon, mouseIcon;
        bool busy, again, suspended, menu;
        volatile bool shuttingDown;
        DateTime nextProbe;
        bool checkingIdle;
        uint previousInput;
        int generation, counter, failures, workerGeneration;
        string cause;
        volatile Reading pending;
        Reading current=Reading.Missing("正在读取");
        uint taskbarCreated;

        App()
        {
            callback=Handle;
            worker=new Thread(ReadLoop) { Name="Mouse battery HID", IsBackground=true };
        }

        [STAThread]
        public static int Main(string[] args)
        {
            if(args.Length==1 && args[0]=="--exit")
            {
                IntPtr h=Win.FindWindow(ClassName,null);
                if(h!=IntPtr.Zero) Win.PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);
                return 0;
            }
            bool first;
            using(Mutex unique=new Mutex(true,@"Local\MouseBatteryTray.Preview",out first))
            {
                if(!first) return 0;
                try { return new App().Run(); }
                catch(Exception ex)
                {
                    Log.Once("Startup error "+ex.GetType().Name+" "+ex.Message);
                    Win.MessageBox(IntPtr.Zero,"启动失败。\n"+ex.Message,Name,0x10);
                    return 1;
                }
                finally { unique.ReleaseMutex(); }
            }
        }
        int Run()
        {
            Win.WindowClass wc=new Win.WindowClass { instance=Win.GetModuleHandle(null), className=ClassName, proc=callback };
            if(Win.RegisterClass(ref wc)==0) throw new Win32Exception();
            taskbarCreated=Win.RegisterWindowMessage("TaskbarCreated");
            window=Win.CreateWindowEx(0x80,ClassName,Name,0x80000000,0,0,0,0,IntPtr.Zero,IntPtr.Zero,wc.instance,IntPtr.Zero);
            if(window==IntPtr.Zero) throw new Win32Exception();
            try
            {
                Win.DeviceFilter filter=new Win.DeviceFilter { size=Marshal.SizeOf(typeof(Win.DeviceFilter)), type=5,
                    classId=new Guid("4D1E55B2-F16F-11CF-88CB-001111000030") };
                watch=Win.RegisterDeviceNotification(window,ref filter,0);
                if(watch==IntPtr.Zero) Log.Once("HID arrival notifications unavailable");
                icon=new TrayIcon(window);
                worker.Start();
                Refresh("start");
                Render(false);
                Win.Message m;
                while(Win.GetMessage(out m,IntPtr.Zero,0,0)>0)
                {
                    Win.TranslateMessage(ref m);
                    Win.DispatchMessage(ref m);
                }
            }
            finally
            {
                shuttingDown=true;
                Stop(Poll); Stop(Change); Stop(Restore);
                if(watch!=IntPtr.Zero) Win.UnregisterDeviceNotification(watch);
                if(mouseIcon!=null) mouseIcon.Dispose();
                if(icon!=null) icon.Dispose();
                request.Set();
                if(!worker.IsAlive || worker.Join(5500)) request.Dispose();
                Win.DestroyWindow(window);
                Log.Once("Stopped");
            }
            return 0;
        }
        void Timer(int id, int ms) { Win.SetTimer(window,(UIntPtr)id,(uint)ms,IntPtr.Zero); }
        void Stop(int id) { Win.KillTimer(window,(UIntPtr)id); }

        void Refresh(string why)
        {
            if(shuttingDown || suspended) return;
            if(busy) { again=true; return; }
            Stop(Poll);
            busy=true;
            cause=why;
            workerGeneration=generation;
            request.Set();
        }

        // One sleeping worker. No open HID handles between reads and no pool churn.
        void ReadLoop()
        {
            while(request.WaitOne())
            {
                if(shuttingDown) return;
                try { pending=Battery.Read(); }
                catch(Exception e)
                {
                    Log.Once("Read failed "+e.GetType().Name);
                    pending=Reading.Missing("读取失败");
                }
                if(shuttingDown) return;
                Win.PostMessage(window,Complete,IntPtr.Zero,IntPtr.Zero);
            }
        }

        void Schedule()
        {
            if(suspended || shuttingDown) return;
            int seconds=settings.Seconds;
            checkingIdle=false;
            if(failures>0)
            {
                // Back off for idle PCs. Once input resumes the next check is normal again.
                Win.LastInput info=new Win.LastInput { size=8 };
                bool idle=Win.GetLastInputInfo(ref info) && unchecked((uint)Environment.TickCount-info.time)>90000;
                seconds=Math.Max(seconds,idle ? Math.Min(300,60*Math.Min(5,failures)) : 30);
                if(idle)
                {
                    checkingIdle=true;
                    previousInput=info.time;
                    nextProbe=DateTime.UtcNow.AddSeconds(seconds);
                    seconds=10;
                }
            }
            Timer(Poll,seconds*1000);
        }
        void PollIfDue()
        {
            if(checkingIdle && DateTime.UtcNow<nextProbe)
            {
                // During radio sleep only check the OS idle timestamp, never keys or pointer data.
                Win.LastInput input=new Win.LastInput { size=8 };
                if(!Win.GetLastInputInfo(ref input) || input.time==previousInput)
                {
                    Timer(Poll,10000);
                    return;
                }
            }
            checkingIdle=false;
            Refresh("timer");
        }
        void Received()
        {
            if(!busy || pending==null) return;
            busy=false;
            if(Reading.AcceptResult(workerGeneration,generation,suspended))
            {
                current=pending;
                counter++;
                failures=current.Valid ? 0 : Math.Min(10,failures+1);
                Schedule();
                Render(false);
                int threshold=settings.Observe(current);
                if(threshold!=0) icon.Alert(current,threshold);
            }
            pending=null;
            if(again) { again=false; Refresh("manual"); }
        }

        void Render(bool recreate)
        {
            icon.Update(current,recreate);
            if(settings.ShowMouse)
            {
                if(mouseIcon==null) mouseIcon=new TrayIcon(window,true);
                mouseIcon.Update(current,recreate);
            }
            else if(mouseIcon!=null)
            {
                mouseIcon.Dispose();
                mouseIcon=null;
            }
            if(!icon.Registered || (mouseIcon!=null && !mouseIcon.Registered)) Timer(Restore,5000);
            else Stop(Restore);
            // The hidden window caption makes the current read and its age inspectable without disk writes.
            Win.SetWindowText(window,Name+" | "+current.Tooltip.Replace("\n"," | ")+" | #"+counter+" "+cause+
                " | "+settings.Seconds+"s | "+icon.Pixels+"px | "+(icon.Registered?"tray":"retry"));
        }
        void DeviceChange(bool remove)
        {
            ++generation;
            Stop(Poll);
            if(remove)
            {
                current=Reading.AfterChange(current,remove);
                Render(false);
            }
            if(!suspended) Timer(Change,1300);
        }
        IntPtr Handle(IntPtr h,uint msg,IntPtr w,IntPtr l)
        {
            try
            {
                if(icon==null || shuttingDown) return Win.DefWindowProc(h,msg,w,l);
                if(msg==taskbarCreated)
                {
                    Render(true);
                    return IntPtr.Zero;
                }
                switch(msg)
                {
                    case 0x10: // WM_CLOSE
                        shuttingDown=true;
                        Win.PostQuitMessage(0);
                        return IntPtr.Zero;
                    case 0x11: return (IntPtr)1; // WM_QUERYENDSESSION
                    case 0x16: if(w!=IntPtr.Zero) Win.PostQuitMessage(0); break;
                    case 0x113: // WM_TIMER
                        int timer=w.ToInt32();
                        Stop(timer);
                        if(timer==Poll) PollIfDue();
                        if(timer==Change) Refresh("reconnect");
                        if(timer==Restore) Render(true);
                        return IntPtr.Zero;
                    case Complete: Received(); return IntPtr.Zero;
                    case 0x219: // WM_DEVICECHANGE for configured USB products only
                        if((w==(IntPtr)0x8000 || w==(IntPtr)0x8004) && l!=IntPtr.Zero &&
                            Marshal.ReadInt32(l,4)==5 && Marshal.ReadInt32(l)>=30)
                        {
                            string path=Marshal.PtrToStringUni(IntPtr.Add(l,28));
                            if(DeviceFilter.Matches(path))
                                DeviceChange(w==(IntPtr)0x8004);
                        }
                        break;
                    case 0x218: // WM_POWERBROADCAST
                        if(w==(IntPtr)4)
                        {
                            suspended=true; Stop(Change); Stop(Poll);
                            generation++; current=Reading.Missing("暂停读取"); Render(false);
                        }
                        else if(w==(IntPtr)7 || w==(IntPtr)18 || w==(IntPtr)6)
                        {
                            suspended=false; DeviceChange(true);
                        }
                        return (IntPtr)1;
                    case 0x1A: case 0x15: case 0x31A: case 0x7E: case 0x2E0:
                        Render(false); break; // theme, settings, display or DPI
                    case TrayIcon.Callback:
                        int op=unchecked((int)l.ToInt64())&0xFFFF;
                        if(op==0x7B && !menu) ShowMenu(w);
                        else if(op==0x400 || op==0x401) Refresh("manual");
                        return IntPtr.Zero;
                }
            }
            catch(Exception ex)
            {
                Log.Once("Window "+msg+" "+ex.GetType().Name+" "+ex.Message);
                if(!busy && !suspended) Schedule();
            }
            return Win.DefWindowProc(h,msg,w,l);
        }

        static void Item(IntPtr menu,int id,string text,bool tick=false)
        {
            Win.AppendMenu(menu,tick ? 8U:0U,(IntPtr)id,text);
        }
        static void Line(IntPtr menu) { Win.AppendMenu(menu,0x800,IntPtr.Zero,null); }
        static string Duration(int n) { return n==300 ? "5 分钟" : n+" 秒"; }
        void ShowMenu(IntPtr pos)
        {
            menu=true;
            int chosen=0;
            IntPtr main=Win.CreatePopupMenu();
            try
            {
                string info=current.Valid ? current.Level+"  ·  "+current.Charge : "--  ·  "+current.Reason;
                Item(main,1,"鼠标电量   "+info);
                Win.SetMenuDefaultItem(main,1,false);
                Line(main);
                Item(main,2,"立即刷新");
                Item(main,3,"打开 Logitech G HUB");
                Line(main);
                IntPtr sub=Win.CreatePopupMenu();
                foreach(int sec in Settings.Intervals) Item(sub,1000+sec,Duration(sec),sec==settings.Seconds);
                Win.AppendMenu(main,0x10,sub,"刷新间隔\t"+Duration(settings.Seconds));
                Item(main,4,"开机自动启动",Startup.Enabled);
                Item(main,5,"低电量提醒",settings.Alerts);
                Item(main,8,"显示鼠标图标",settings.ShowMouse);
                Line(main);
                Item(main,6,"关于");
                Item(main,7,"退出程序");
                Win.Point pt=new Win.Point { x=unchecked((short)pos.ToInt64()),y=unchecked((short)(pos.ToInt64()>>16)) };
                if(pt.x==-1 && pt.y==-1) Win.GetCursorPos(out pt);
                Win.SetForegroundWindow(window);
                chosen=Win.TrackPopupMenu(main,0x100|0x80|0x20|8|2,pt.x,pt.y,0,window,IntPtr.Zero);
                Win.PostMessage(window,0,IntPtr.Zero,IntPtr.Zero);
            }
            finally { Win.DestroyMenu(main); menu=false; }
            if(chosen!=0) Execute(chosen);
        }
        void Execute(int cmd)
        {
            try
            {
                if(Array.IndexOf(Settings.Intervals,cmd-1000)>=0)
                {
                    settings.Seconds=cmd-1000;
                    if(!busy) Schedule();
                    Render(false);
                    if(!settings.Save()) throw new IOException("无法保存刷新间隔。");
                    return;
                }
                switch(cmd)
                {
                    case 1: Win.MessageBox(window,current.Tooltip,Name,0x40); break;
                    case 2: Refresh("manual"); break;
                    case 3:
                        if(!File.Exists(Paths.GHub)) throw new FileNotFoundException("找不到 Logitech G HUB。");
                        using(Process g=Process.Start(new ProcessStartInfo(Paths.GHub){WorkingDirectory=Path.GetDirectoryName(Paths.GHub),UseShellExecute=true})) {}
                        break;
                    case 4: Startup.Set(!Startup.Enabled); break;
                    case 5:
                        settings.Alerts=!settings.Alerts;
                        if(!settings.Save()) throw new IOException("无法保存提醒设置。");
                        break;
                    case 6:
                        Win.MessageBox(window,"鼠标电量助手  1.1\n"+Reading.DeviceName+
                            "\n\n通过 HID++ 直接读取鼠标电量，无需启动 G HUB。"+
                            "\n单击鼠标图标或数字可刷新，右键可调整设置。"+
                            "\n灰色双横线表示尚未取得本次读数。"+
                            "\n\n低电量提醒阈值为 20%、10% 和 5%。",Name,0x40);
                        break;
                    case 7: Win.PostMessage(window,0x10,IntPtr.Zero,IntPtr.Zero); break;
                    case 8:
                        settings.ShowMouse=!settings.ShowMouse;
                        Render(false);
                        if(!settings.Save()) throw new IOException("无法保存图标设置。");
                        break;
                }
            }
            catch(Exception ex) { Win.MessageBox(window,ex.Message,Name,0x30); }
        }
    }
}
