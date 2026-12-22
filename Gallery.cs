using System;
using System.Drawing;
using System.Runtime.InteropServices;

static class Gallery {
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,int flag);
    public static void PhysicalCoordinates(){
        SetThreadDpiAwarenessContext(new IntPtr(-4));
    }
    // UI Automation returns physical desktop coordinates, including negative monitor origins.
    public static bool Highlighted(IntPtr hwnd,System.Windows.Rect bounds){
        if(bounds.IsEmpty || bounds.Width<80 || bounds.Height<60 || bounds.Width>10000 || bounds.Height>10000)return false;
        int x=(int)Math.Round(bounds.X),y=(int)Math.Round(bounds.Y);
        int w=(int)Math.Round(bounds.Width),h=(int)Math.Round(bounds.Height);
        int sides=0;
        try{
            for(int side=0;side<4;side++){
                bool vertical=side<2;
                int length=(vertical?h:w)/2;
                const int depth=9;
                int left=x+(vertical?(side==0?0:w-depth):w/4);
                int top=y+(vertical?h/4:(side==2?0:h-depth));
                using(var strip=new Bitmap(vertical?depth:length,vertical?length:depth)){
                    using(var g=Graphics.FromImage(strip))
                        g.CopyFromScreen(left,top,0,0,strip.Size);
                    int matches=0;
                    for(int j=1;j<=5;j++){
                        int offset=length*j/6;
                        var point=new Point(left+(vertical?depth/2:offset),top+(vertical?offset:depth/2));
                        if(GetAncestor(WindowFromPoint(point),2)!=hwnd)continue;
                        for(int d=0;d<depth;d++){
                            Color c=strip.GetPixel(vertical?d:offset,vertical?offset:d);
                            if(Math.Abs(c.R-91)<=5 && Math.Abs(c.G-95)<=5 && Math.Abs(c.B-199)<=5){
                                matches++;break;
                            }
                        }
                    }
                    if(matches>=3)sides++;
                }
                if(sides>=3)return true;
                if(sides+3-side<3)return false;
            }
        }catch(System.ComponentModel.Win32Exception){return false;}
        return false;
    }
}
