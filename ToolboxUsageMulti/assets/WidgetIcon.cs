using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;

// Render every target from a continuous design. All coordinates are in pixels.
internal static class WidgetIcon
{
    static readonly int[] Sizes={16,20,24,32,40,48,60,64,72,80,96,120,128,160,192,256};
    static double Clamp(double x)=>Math.Max(0,Math.Min(1,x));
    static int Blend(int a,int b,double t)
    {
        t=Clamp(t);
        int C(int shift)=> (int)(((a>>shift)&255)*(1-t)+((b>>shift)&255)*t+.5);
        return (C(16)<<16)|(C(8)<<8)|C(0);
    }
    static double Dist(double x,double y)=>Math.Sqrt(x*x+y*y);
    static int Sample(int n,double x,double y)
    {
        double half=n*.5, u=x/half, v=y/half;
        double margin=n<=24?0:Math.Round(n*.029);
        double corner=n*.235, core=half-margin-corner;
        double dx=Math.Abs(x)-core, dy=Math.Abs(y)-core;
        double depth=corner-Dist(Math.Max(0,dx),Math.Max(0,dy))-Math.Min(0,Math.Max(dx,dy));
        if(depth<0)return -1;
        double light=Clamp(.5-.17*u-.39*v);
        int night=Blend(0x080E22,0x1A2D4B,light);
        int tile=Blend(night,0x224964,.25*Clamp(1-1.15*Dist(u+.45,v+.54)));
        if(depth<Math.Max(.55,n*.011))
            return Blend(0x1B2948,0x516987,light);
        if(n>=48 && depth<n*.024)
            return Blend(tile,0x9EC4FF,.12*light*(1-depth/(n*.024)));
        // Three aligned meters distinguish Multi at 16 px and at desktop scale.
        double w=Math.Max(2,Math.Round(n*.122));
        double h=w*.5, step=Math.Round(n*.207);
        double side=Math.Round(n*.327)-h;
        int row=y<-step*.5?0:y>step*.5?2:1;
        double dyRow=y-(row-1)*step;
        double edge=side-n*(row==0?.105:row==1?.285:.19);
        double track=Dist(x-Math.Max(-side,Math.Min(side,x)),dyRow);
        double bar=Dist(x-Math.Max(-side,Math.Min(edge,x)),dyRow);
        if(bar<=h)
        {
            double t=.5+.6*u+.16*v;
            if(row==0)return Blend(0x80ffe5,0x09d5ad,t);
            if(row==1)return Blend(0x9fe8ff,0x5baffe,t);
            return Blend(0x739dff,0x446afa,t);
        }
        if(track<=h)return Blend(tile,0x497094,.65);
        return tile;
    }

    internal static Bitmap Render(int n)
    {
        var frame=new Bitmap(n,n,PixelFormat.Format32bppArgb);
        int scale=n<40?16:8;
        for(int y=0;y<n;++y)
        for(int x=0;x<n;++x)
        {
            int a=0,r=0,g=0,b=0;
            for(int i=0;i<scale;++i)
            for(int j=0;j<scale;++j)
            {
                int c=Sample(n,x+(i+.5)/scale-n*.5,y+(j+.5)/scale-n*.5);
                if(c<0)continue;
                a++;r+=c>>16;g+=(c>>8)&255;b+=c&255;
            }
            if(a>0)frame.SetPixel(x,y,Color.FromArgb((int)Math.Round(a*255.0/(scale*scale)),
                  (r+a/2)/a,(g+a/2)/a,(b+a/2)/a));
        }
        return frame;
    }
    // Small frames use a 32-bit DIB and a DWORD-aligned fallback AND mask.
    // Bigger frames use RGBA PNG data, with 256 encoded as zero in ICONDIRENTRY.
    static byte[] Frame(int n)
    {
        using (var bmp=Render(n))
        using (var stream=new MemoryStream())
        using (var writer=new BinaryWriter(stream))
        {
            if(n>=64)bmp.Save(stream,ImageFormat.Png);
            else
            {
                int stride=((n+31)/32)*4;
                writer.Write(40);writer.Write(n);writer.Write(n*2);
                writer.Write((ushort)1);writer.Write((ushort)32);
                writer.Write(0);writer.Write(4*n*n);
                for(int i=0;i<4;++i)writer.Write(0);
                var mask=new byte[stride*n];
                for(int row=0;row<n;++row)
                for(int x=0;x<n;++x)
                {
                    var pixel=bmp.GetPixel(x,n-row-1);
                    writer.Write(pixel.A==0?0:pixel.ToArgb());
                    if(pixel.A==0)mask[row*stride+x/8]|=(byte)(0x80>>(x%8));
                }
                writer.Write(mask);
            }
            return stream.ToArray();
        }
    }

    static int Main(string[] args)
    {
        if(args.Length!=1||File.Exists(args[0]))return 2;
        var frames=new List<byte[]>();
        foreach(int n in Sizes)frames.Add(Frame(n));
        using(var stream=new FileStream(args[0],FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var w=new BinaryWriter(stream))
        {
            w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)Sizes.Length);
            int offset=6+16*Sizes.Length;
            for(int i=0;i<Sizes.Length;++i)
            {
                byte dim=Sizes[i]==256?(byte)0:(byte)Sizes[i];
                w.Write(dim);w.Write(dim);w.Write((ushort)0);
                w.Write((ushort)1);w.Write((ushort)32);
                w.Write(frames[i].Length);w.Write(offset);
                offset+=frames[i].Length;
            }
            foreach(byte[] frame in frames)w.Write(frame);
        }
        return 0;
    }
}

