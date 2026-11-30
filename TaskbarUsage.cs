using System.Runtime.InteropServices;

namespace Orbit;

internal static class TaskbarUsage
{
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);
    internal static double? Limiting(Meter m,bool remaining)=>m.Rows is {Count:>0} rows?(remaining?rows.Min(r=>r.Percent):rows.Max(r=>r.Percent)):m.Percent;
    internal static string Summary(IReadOnlyList<(int Id,Meter Data)> data,bool remaining)=>
        data.Count==0?"No connected accounts":string.Join("  ·  ",data.Select(provider=>$"{Studio.Names[provider.Id]} {(Limiting(provider.Data,remaining) is double p?$"{p:0.#}%":"—")}"));
    internal static Icon Draw(IReadOnlyList<(int Id,Meter Data)> data,bool remaining)
    {
        using var bitmap=new Bitmap(32,32);using var g=Graphics.FromImage(bitmap);g.Clear(Studio.Ground);
        using var track=new SolidBrush(Studio.Line);
        if(data.Count==0)g.FillRectangle(Brushes.Gray,3,15,26,2);
        else{
            int width=(26-(data.Count-1)*2)/data.Count;
            for(int i=0;i<data.Count;i++){
                var provider=data[i];int x=3+i*(width+2);g.FillRectangle(track,x,3,width,26);
                if(Limiting(provider.Data,remaining) is double p){using var color=new SolidBrush(Meter.Warning(p,remaining)??Studio.Accents[provider.Id]);int height=Math.Clamp((int)Math.Round(p*.25)+1,1,26);g.FillRectangle(color,x,29-height,width,height);}
                else{g.FillRectangle(Brushes.Gray,x,15,width,2);}
            }
        }
        var native=bitmap.GetHicon();try{using var borrowed=Icon.FromHandle(native);return (Icon)borrowed.Clone();}finally{DestroyIcon(native);}
    }
}
