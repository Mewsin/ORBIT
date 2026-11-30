using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Orbit;

internal static class Studio
{
    internal sealed class MenuPalette : ProfessionalColorTable
    {
        private static readonly Color Panel = Color.FromArgb(30, 39, 46);
        public override Color ToolStripDropDownBackground => Panel;
        public override Color ImageMarginGradientBegin => Panel;
        public override Color ImageMarginGradientMiddle => Panel;
        public override Color ImageMarginGradientEnd => Panel;
        public override Color MenuBorder => Line;
        public override Color MenuItemSelected => Color.FromArgb(48, 64, 69);
        public override Color MenuItemBorder => Color.FromArgb(72, 97, 98);
        public override Color CheckBackground => Accents[0];
        public override Color CheckSelectedBackground => Accents[0];
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Panel;
    }
    internal static readonly Color Ground = Color.FromArgb(17, 23, 30), Ink = Color.FromArgb(239, 242, 236), Muted = Color.FromArgb(166, 181, 187), Line = Color.FromArgb(55, 68, 76);
    internal static readonly Color[] Accents = { Color.FromArgb(147, 229, 196), Color.FromArgb(249, 185, 146), Color.FromArgb(185, 176, 249) };
    internal static readonly string[] Names = { "Codex", "Claude Code", "Antigravity" };
    internal static void Prepare(Graphics g, float s)
    {
        g.ScaleTransform(s,s); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    }
    internal static void Type(Graphics g, string text, float x, float y, float w, float h, float px, Color c, string family = "맑은 고딕", bool bold = false, bool right = false)
    {
        using var f = new Font(family, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        using var b = new SolidBrush(c);
        using var fmt = new StringFormat { Alignment = right ? StringAlignment.Far : StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(text, f, b, new RectangleF(x,y,w,h), fmt);
    }
    internal static GraphicsPath Rounded(float w, float h, float r)
    {
        var p = new GraphicsPath(); float d = r * 2;
        p.AddArc(1,1,d,d,180,90); p.AddArc(w-d-1,1,d,d,270,90); p.AddArc(w-d-1,h-d-1,d,d,0,90); p.AddArc(1,h-d-1,d,d,90,90); p.CloseFigure(); return p;
    }
    internal static void OrbitArt(Graphics g)
    {
        var state = g.Save(); g.TranslateTransform(411,38); g.ScaleTransform(.53f,.53f); g.RotateTransform(-24);
        using var line = new Pen(Color.FromArgb(74,114,116),.9f); using var faint = new Pen(Color.FromArgb(48,74,80),.8f);
        g.DrawEllipse(faint,-60,-48,120,96); g.DrawEllipse(line,-75,-23,150,46); g.DrawEllipse(faint,-70,-35,140,70); g.RotateTransform(74); g.DrawEllipse(line,-56,-18,112,36);
        using var pearl = new SolidBrush(Accents[0]); g.FillEllipse(pearl,-5,-5,10,10); g.FillEllipse(pearl,39,-15,5,5); g.Restore(state);
    }
}

internal sealed class MeterCard : Button
{
    readonly int index;
    internal Meter Data { get; private set; } = new("—", "확인 중", "계정의 사용 한도를 확인하고 있습니다.");
    public MeterCard(int index)
    {
        this.index=index; FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; BackColor=Studio.Ground; Cursor=Cursors.Hand; DoubleBuffered=true; UpdateData(Data);
    }
    internal string FullDetail => Data.Rows is { Count: >0 } rows
        ? string.Join(Environment.NewLine, rows.Select(r=>$"{r.Label}   {FormatPercent(r.Percent)}   {r.Note}"))
        : Data.Detail;
    private static string FormatPercent(double? p) => p is double value ? $"{value:0.#}%" : "—";
    public void UpdateData(Meter m) { Data=m; AccessibleName=$"{Studio.Names[index]}: {m.Value} {m.Unit}"; AccessibleDescription=FullDetail; Invalidate(); }
    private float Body(Graphics g,bool paint)
    {
        using var label=new Font("맑은 고딕",13,FontStyle.Bold,GraphicsUnit.Pixel);
        using var note=new Font("맑은 고딕",12,GraphicsUnit.Pixel);
        using var number=new Font("Segoe UI Semibold",15,GraphicsUnit.Pixel);
        using var ink=new SolidBrush(Studio.Ink);
        using var muted=new SolidBrush(Studio.Muted);
        var tint=Studio.Accents[index];
        using var track=new Pen(Studio.Line,2);
        float y=42;
        void Line(string text,Font f,Brush brush,int width,float top,out float height)
        {
            height=(float)Math.Ceiling(g.MeasureString(text,f,width).Height)+2;
            if(paint)g.DrawString(text,f,brush,new RectangleF(17,top,width,height));
        }
        void Row(string name,string value,double? percent,string detail)
        {
            var color=Meter.Warning(percent,Data.ShowsRemaining)??tint;
            using var progress=new Pen(color,2.5f);
            int valueWidth=Math.Clamp((int)Math.Ceiling(g.MeasureString(value,number).Width)+4,40,132);
            Line(name,label,ink,393-valueWidth-8,y,out var lh);
            if(paint)Studio.Type(g,value,410-valueWidth,y,valueWidth,Math.Max(lh,21),number.Size,color,"Segoe UI Semibold",right:true);
            y+=Math.Max(lh,21);
            if(!string.IsNullOrWhiteSpace(detail)){Line(detail,note,muted,393,y,out var nh);y+=nh;}
            if(percent is double p && paint){g.DrawLine(track,19,y+4,409,y+4);if(p>0)g.DrawLine(progress,19,y+4,19+390*(float)Math.Clamp(p/100,0,1),y+4);}
            y+=11;
        }
        if(Data.Rows is {Count:>0} rows){foreach(var row in rows)Row(row.Label,FormatPercent(row.Percent),row.Percent,row.Note);}
        else Row(Data.Unit,Data.Value,Data.Percent,Data.Detail);
        return y+4;
    }
    internal int MeasureHeight(int width)
    {
        using var g=CreateGraphics(); float scale=width/428f;Studio.Prepare(g,scale);
        return (int)Math.Ceiling(Body(g,false)*scale);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics; float s=Width/428f; Studio.Prepare(g,s); float h=Height/s; bool active=ClientRectangle.Contains(PointToClient(Cursor.Position)) || Focused;
        g.Clear(Studio.Ground);using var shape=Studio.Rounded(428,h,14); var tint=Studio.Accents[index];
        using var fill=new LinearGradientBrush(new RectangleF(0,0,428,h), Color.FromArgb(active?42:32,active?53:43,active?60:50), Color.FromArgb(26,34,43), 12f);
        using var edge=new Pen(active?tint:Studio.Line,1); g.FillPath(fill,shape); g.DrawPath(edge,shape);
        var icon=g.Save();g.TranslateTransform(3,-3);g.ScaleTransform(.84f,.84f);
        using var badge=new SolidBrush(Color.FromArgb(23,tint)); g.FillEllipse(badge,17,16,33,33);
        using var mark=new Pen(tint,1.7f) { StartCap=LineCap.Round,EndCap=LineCap.Round };
        if(index==0) { g.DrawLines(mark,new Point[]{new(25,28),new(30,32),new(25,36)}); g.DrawLine(mark,33,37,40,37); }
        else if(index==1) { for(int i=0;i<10;i++){double a=i*Math.PI/5;g.DrawLine(mark,34,32,34+(float)Math.Cos(a)*9,32+(float)Math.Sin(a)*9);} }
        else { g.DrawBezier(mark,24,37,32,36,32,17,35,27); g.DrawBezier(mark,35,27,37,33,38,36,43,36); }
        g.Restore(icon);
        Studio.Type(g,Studio.Names[index],50,8,285,32,16,Studio.Ink,"Segoe UI Semibold");
        Body(g,true);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Invalidate();}
}
