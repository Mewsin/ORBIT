using System.Runtime.InteropServices;

namespace Orbit;

internal static class TaskbarUsage
{
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);
    internal static double? Peak(Meter m)=>m.Rows is {Count:>0} rows?rows.Max(r=>r.Percent):m.Percent;
    internal static string Summary(IReadOnlyList<Meter> data)=>string.Join("  ·  ",data.Select((m,i)=>$"{Studio.Names[i]} {(Peak(m) is double p?$"{p:0.#}%":"—")}"));
    internal static Icon Draw(IReadOnlyList<Meter> data)
    {
        using var bitmap=new Bitmap(32,32);using var g=Graphics.FromImage(bitmap);g.Clear(Studio.Ground);
        using var track=new SolidBrush(Studio.Line);
        for(int i=0;i<3;i++){
            int x=3+9*i;g.FillRectangle(track,x,3,7,26);using var color=new SolidBrush(Studio.Accents[i]);
            if(Peak(data[i]) is double p){int height=Math.Clamp((int)Math.Round(p*.25)+1,1,26);g.FillRectangle(color,x,29-height,7,height);}
            else{g.FillRectangle(Brushes.Gray,x,15,7,2);}
        }
        var native=bitmap.GetHicon();try{using var borrowed=Icon.FromHandle(native);return (Icon)borrowed.Clone();}finally{DestroyIcon(native);}
    }
}
