using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class MakeIcon
{
    static GraphicsPath Round(float x,float y,float w,float h,float d)
    {
        GraphicsPath p=new GraphicsPath();
        p.AddArc(x,y,d,d,180,90);
        p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);
        p.AddArc(x,y+h-d,d,d,90,90);
        p.CloseFigure();
        return p;
    }
    static byte[] Icon(int size)
    {
        using(Bitmap b=new Bitmap(size,size))
        using(Graphics g=Graphics.FromImage(b))
        using(MemoryStream png=new MemoryStream())
        using(GraphicsPath tile=Round(2,2,124,124,38))
        using(GraphicsPath mouse=Round(32,14,64,100,64))
        using(GraphicsPath wheel=Round(59,25,10,23,10))
        using(LinearGradientBrush bg=new LinearGradientBrush(new Point(0,0),new Point(0,128),Color.FromArgb(40,57,79),Color.FromArgb(14,22,40)))
        using(SolidBrush white=new SolidBrush(Color.FromArgb(239,247,252)))
        using(SolidBrush mint=new SolidBrush(Color.FromArgb(80,243,179)))
        using(Pen border=new Pen(white,7))
        {
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.SmoothingMode=SmoothingMode.HighQuality;
            g.ScaleTransform(size/128f,size/128f);
            g.FillPath(bg,tile);
            g.DrawPath(border,mouse);
            g.FillPath(white,wheel);
            g.FillPolygon(mint,new Point[]{new Point(71,50),new Point(45,79),new Point(61,79),new Point(55,100),new Point(84,68),new Point(67,68)});
            b.Save(png,ImageFormat.Png);
            return png.ToArray();
        }
    }
    static void Main(string[] args)
    {
        int[] sizes={16,20,24,32,40,48,64,128,256};
        byte[][] frames=new byte[sizes.Length][];
        using(BinaryWriter w=new BinaryWriter(File.Create(args[0])))
        {
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int off=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;++i)
            {
                int size=sizes[i];
                frames[i]=Icon(size);
                w.Write((byte)size); w.Write((byte)size); w.Write((short)0);
                w.Write((short)1);w.Write((short)32); w.Write(frames[i].Length);w.Write(off);
                off+=frames[i].Length;
            }
            foreach(byte[] b in frames) w.Write(b);
        }
    }
}
