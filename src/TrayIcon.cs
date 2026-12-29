using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MouseBatteryTray
{
    internal static class Artwork
    {
        internal static Color Ink(Reading r, bool light)
        {
            if(!r.Valid) return light ? Color.FromArgb(96,101,110) : Color.FromArgb(179,184,192);
            if(r.Charging || r.State==3) return light ? Color.FromArgb(0,114,57) : Color.FromArgb(95,231,152);
            if(r.Percent<=10) return light ? Color.FromArgb(193,27,43) : Color.FromArgb(255,96,91);
            if(r.Percent<=20) return light ? Color.FromArgb(159,77,0) : Color.FromArgb(255,187,66);
            return light ? Color.FromArgb(26,26,26) : Color.White;
        }

        // A separate square lets the mouse and the battery digits keep their native size.
        internal static Bitmap RenderMouse(Reading r, int size, bool light)
        {
            Bitmap bitmap = new Bitmap(size,size,PixelFormat.Format32bppArgb);
            using(Graphics g=Graphics.FromImage(bitmap))
            using(GraphicsPath body=new GraphicsPath())
            using(Pen outline=new Pen(Ink(r,light),1.85f))
            using(Pen split=new Pen(Ink(r,light),1.55f))
            using(Pen wheel=new Pen(Ink(r,light),2.25f))
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.ScaleTransform(size/24f,size/24f);
                body.AddBezier(12,2,7.4f,2,5,5,5,9);
                body.AddLine(5,9,5,14.5f);
                body.AddBezier(5,14.5f,5,19,7.7f,22,12,22);
                body.AddBezier(12,22,16.3f,22,19,19,19,14.5f);
                body.AddLine(19,14.5f,19,9);
                body.AddBezier(19,9,19,5,16.6f,2,12,2);
                body.CloseFigure();
                g.DrawPath(outline,body);
                g.DrawLine(split,5,11,19,11);
                wheel.StartCap=wheel.EndCap=LineCap.Round;
                g.DrawLine(wheel,12,5.7f,12,7.65f);
            }
            return bitmap;
        }

        // Work from the outline's black box, with no font line spacing or side bearings.
        internal static Bitmap Render(Reading r, int size, bool light)
        {
            Bitmap bitmap = new Bitmap(size,size,PixelFormat.Format32bppArgb);
            using(Graphics g=Graphics.FromImage(bitmap))
            using(SolidBrush brush=new SolidBrush(Ink(r,light)))
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                if(!r.Valid)
                {
                    float t=(float)Math.Max(2,Math.Round(size*.105));
                    g.FillRectangle(brush, size*.09f,(size-t)/2,size*.33f,t);
                    g.FillRectangle(brush, size*.58f,(size-t)/2,size*.33f,t);
                    return bitmap;
                }
                string text=r.Percent.ToString(CultureInfo.InvariantCulture);
                using(FontFamily font=new FontFamily("Segoe UI"))
                using(StringFormat format=StringFormat.GenericTypographic)
                using(GraphicsPath glyphs=new GraphicsPath())
                {
                    glyphs.AddString(text,font,(int)FontStyle.Bold,128,PointF.Empty,format);
                    RectangleF b=glyphs.GetBounds();
                    float ratio=text.Length==3 ? .65f : .75f;
                    if(r.Charging) ratio=Math.Min(ratio,.625f);
                    float height=(float)Math.Round(size*ratio);
                    float width=Math.Min(size-1f,height*b.Width/b.Height);
                    float x=(size-width)/2, y=r.Charging ? size*.055f : (size-height)/2;
                    float sx=width/b.Width, sy=height/b.Height;
                    using(Matrix tx=new Matrix(sx,0,0,sy,x-b.Left*sx,y-b.Top*sy))
                        glyphs.Transform(tx);
                    g.FillPath(brush,glyphs);
                }
                if(r.Charging)
                {
                    g.ScaleTransform(size,size);
                    g.FillPolygon(brush, new PointF[] { new PointF(.53f,.70f), new PointF(.35f,.87f),
                        new PointF(.49f,.87f), new PointF(.45f,.995f), new PointF(.66f,.80f),
                        new PointF(.51f,.80f) });
                }
            }
            return bitmap;
        }
    }

    internal sealed class TrayIcon : IDisposable
    {
        internal const uint Callback=0x8001;
        static readonly Guid LevelId=new Guid("D10909A5-2D63-4A74-A823-8B1B238097A9");
        static readonly Guid MouseId=new Guid("B376D6B6-5507-49EA-A230-41BFD420D719");
        readonly bool mouse;
        readonly IntPtr hwnd;
        IntPtr handle;
        string key;
        internal bool Registered { get; private set; }
        internal int Pixels { get; private set; }

        internal TrayIcon(IntPtr window, bool isMouse=false) { hwnd=window; mouse=isMouse; }
        Win.Notify Data(uint flags)
        {
            return new Win.Notify { size=Marshal.SizeOf(typeof(Win.Notify)), window=hwnd,id=mouse ? 2U : 1U,
                flags=flags | 0x20, guid=mouse ? MouseId : LevelId,callback=Callback,icon=handle };
        }
        internal void Update(Reading reading, bool recreate)
        {
            bool light=Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",0))!=0;
            uint dpi=Win.GetDpiForWindow(Win.FindWindow("Shell_TrayWnd",null));
            Pixels=Math.Max(16,Win.GetSystemMetricsForDpi(49,dpi==0 ? 96U : dpi)); // SM_CXSMICON
            string next=mouse ? Artwork.Ink(reading,light).ToArgb()+" "+Pixels
                              : reading.Level+" "+reading.State+" "+Pixels+" "+light;
            bool changed=next!=key;
            if(changed)
            {
                IntPtr fresh;
                using(Bitmap bmp=mouse ? Artwork.RenderMouse(reading,Pixels,light) : Artwork.Render(reading,Pixels,light))
                    fresh=bmp.GetHicon();
                if(handle!=IntPtr.Zero) Win.DestroyIcon(handle);
                handle=fresh;
                key=next;
            }
            if(recreate) Registered=false;
            // NIF_SHOWTIP is needed for the system tooltip under NOTIFYICON_VERSION_4.
            Win.Notify n=Data(0x80|4|1|(changed||!Registered ? 2U:0U));
            n.tip=mouse && !reading.Valid && reading.Reason=="正在读取" ? "鼠标 · "+Reading.DeviceName : reading.Tooltip;
            if(Registered && Win.Shell_NotifyIcon(1,ref n)) return;
            n.flags|=2;
            Registered=Win.Shell_NotifyIcon(0,ref n) || Win.Shell_NotifyIcon(1,ref n);
            if(Registered)
            {
                n.version=4;
                Win.Shell_NotifyIcon(4,ref n);
            }
        }
        internal void Alert(Reading r, int threshold)
        {
            Win.Notify n=Data(0x10);
            n.title="鼠标电量低 · "+r.Level;
            n.body="PRO X SUPERLIGHT 2 已降至 "+threshold+"% 或以下，请及时充电。";
            n.infoFlags=0x80|1; // NIIF_RESPECT_QUIET_TIME | NIIF_INFO
            Win.Shell_NotifyIcon(1,ref n);
        }
        public void Dispose()
        {
            if(Registered)
            {
                Win.Notify n=Data(0);
                Win.Shell_NotifyIcon(2,ref n);
                Registered=false;
            }
            if(handle!=IntPtr.Zero) { Win.DestroyIcon(handle); handle=IntPtr.Zero; }
        }
    }
}
