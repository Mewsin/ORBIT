using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Orbit;

internal sealed class UsageStrip : Form
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string? title);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    readonly System.Windows.Forms.Timer stacking=new(){Interval=150};
    readonly System.Windows.Forms.Timer placement=new(){Interval=6000};
    readonly List<(string model,string label,double? percent)>[,] rows=new List<(string,string,double?)>[3,2];
    readonly float[] groupWidths=new float[3];
    readonly List<(float model,float label,float value)>[] columns=[[],[],[]];
    readonly int[] providerIds=new int[3];
    int providerCount;
    const float IconWidth=26, RailWidth=24, CellGap=6;
    readonly Font metricFont=new("맑은 고딕",11,GraphicsUnit.Pixel);
    readonly StringFormat right=new(){Alignment=StringAlignment.Far,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
    readonly StringFormat modelFormat=new(){Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
    float naturalWidth;
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams {get {var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80;return cp;}}
    internal UsageStrip(Action open)
    {
        Text="Orbit · 작업표시줄 요약";AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;BackColor=Studio.Ground;Cursor=Cursors.Hand;DoubleBuffered=true;
        for(int i=0;i<3;i++)for(int r=0;r<2;r++)rows[i,r]=[];
        Click+=(_,_)=>open();placement.Tick+=(_,_)=>PositionStrip();
        stacking.Tick+=(_,_)=>RestoreAboveTaskbar();
        VisibleChanged+=(_,_)=>stacking.Enabled=placement.Enabled=Visible;
    }
    private void RestoreAboveTaskbar()
    {
        var bounds=Bounds;
        var hit=WindowFromPoint(new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2));
        if(hit==IntPtr.Zero || hit==Handle)return;
        // Only correct Explorer covering the strip, not menus, flyouts or other apps.
        var bar=FindWindow("Shell_TrayWnd",null);
        if(bar!=IntPtr.Zero && GetAncestor(hit,2 /* GA_ROOT */)==bar)
            SetWindowPos(Handle,new IntPtr(-1) /* HWND_TOPMOST */,0,0,0,0,0x0013 /* NOMOVE | NOSIZE | NOACTIVATE */);
    }
    internal void UpdateMeters(IReadOnlyList<(int Id,Meter Data)> data)
    {
        using var g=CreateGraphics();naturalWidth=0;providerCount=data.Count;
        for(int i=0;i<3;i++){
            groupWidths[i]=0;
            rows[i,0].Clear();rows[i,1].Clear();var groups=new List<string>();int index=0;
            if(i>=data.Count){columns[i].Clear();continue;}
            var provider=data[i];
            providerIds[i]=provider.Id;
            foreach(var row in provider.Data.Rows??[new QuotaRow(provider.Data.Unit,provider.Data.Percent,"")]){
                var parts=row.Label.Split(" · ",2);string group=parts.Length==2?parts[0]:"";
                string model="";string label=parts[^1].Replace(" 한도","").Replace(" 사용률","").Replace(" 잔여율","").Replace("7일","주간");int r;
                if(provider.Id==0){r=index%2;if(group!=""&&!group.Equals("codex",StringComparison.OrdinalIgnoreCase))label=group+" "+label;}
                else if(provider.Id==1){r=label.Any(char.IsAsciiLetter)?1:0;}
                else{bool first=!groups.Contains(group);if(first)groups.Add(group);r=groups.IndexOf(group)%2;
                    if(first)model=group.Replace("Gemini Models","Gemini",StringComparison.OrdinalIgnoreCase).Replace("Claude and GPT models","Claude/GPT",StringComparison.OrdinalIgnoreCase);}
                rows[i,r].Add((model,label,row.Percent));index++;
            }
            int n=Math.Max(rows[i,0].Count,rows[i,1].Count);columns[i].Clear();
            for(int c=0;c<n;c++){
                float model=0,label=0,value=0;
                for(int r=0;r<2;r++){int j=c-(n-rows[i,r].Count);if(j<0)continue;
                    var cell=rows[i,r][j];if(cell.model.Length>0)model=Math.Max(model,cell.model is "Gemini" or "Claude/GPT"?28:g.MeasureString(cell.model,metricFont).Width+4);label=Math.Max(label,g.MeasureString(cell.label,metricFont).Width);
                    value=Math.Max(value,g.MeasureString(Percent(cell.percent),metricFont).Width);}
                columns[i].Add((model,label,value));
            }
            groupWidths[i]=IconWidth+columns[i].Sum(c=>c.model+c.label+3+RailWidth+2+c.value)+Math.Max(0,n-1)*CellGap+2;
            naturalWidth+=groupWidths[i];
        }
        PositionStrip();
    }
    static string Percent(double? pct)=>pct is double p?$"{p:0.#}%":"—";
    void DrawModel(Graphics g,string model,RectangleF box,Brush accent){
        if(model is not ("Gemini" or "Claude/GPT")){g.DrawString(model,metricFont,accent,box,modelFormat);return;}
        var state=g.Save();g.TranslateTransform(box.Left+box.Width/2,box.Top+box.Height/2);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if(model=="Gemini"){
            using var star=new System.Drawing.Drawing2D.GraphicsPath();
            star.AddBezier(0,-7,1,-2,2,-1,7,0);star.AddBezier(7,0,2,1,1,2,0,7);
            star.AddBezier(0,7,-1,2,-2,1,-7,0);star.AddBezier(-7,0,-2,-1,-1,-2,0,-7);
            using var blue=new SolidBrush(Color.CornflowerBlue);g.FillPath(blue,star);
        }else{
            using var sun=new Pen(Studio.Accents[1],1.4f);
            for(int j=0;j<11;j++){double a=j*Math.PI*2/11;g.DrawLine(sun,-6,0,-6+5*(float)Math.Cos(a),5*(float)Math.Sin(a));}
            using var knot=new Pen(Studio.Accents[0],1f);g.TranslateTransform(6,0);
            for(int j=0;j<6;j++){g.DrawEllipse(knot,-1,-4.6f,4.3f,6);g.RotateTransform(60);}
        }
        g.Restore(state);
    }
    static void DrawMark(Graphics g,int id,float x){
        using var pen=new Pen(Studio.Accents[id],1.8f){StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round,LineJoin=System.Drawing.Drawing2D.LineJoin.Round};
        var state=g.Save();g.TranslateTransform(x+13,21);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if(id==0){g.DrawLines(pen,new PointF[]{new(-7,-5),new(-2,0),new(-7,5)});g.DrawLine(pen,0,5,6,5);}
        else if(id==1){for(int j=0;j<13;j++){double a=j*Math.PI*2/13;float len=j%3==0?8:6.4f;g.DrawLine(pen,0,0,len*(float)Math.Cos(a),len*(float)Math.Sin(a));}}
        else{g.DrawBezier(pen,-8,5,-4,5,-3,0,-1,-5);g.DrawBezier(pen,-1,-5,2,-11,2,4,8,5);}
        g.Restore(state);
    }
    private Rectangle FreeSpace(){var screen=Screen.PrimaryScreen!;var area=screen.WorkingArea;try{
        var bar=AutomationElement.FromHandle(FindWindow("Shell_TrayWnd",null));var b=bar.Current.BoundingRectangle;
        if(b.Width>b.Height && b.Height>=32){int cursor=(int)b.Left+4;Rectangle best=Rectangle.Empty;
            var buttons=bar.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button)).Cast<AutomationElement>().Select(e=>e.Current.BoundingRectangle).Where(r=>!r.IsEmpty&&r.Width>0).OrderBy(r=>r.Left).ToArray();
            void Gap(int end){if(end-cursor>best.Width)best=new Rectangle(cursor,(int)b.Top,end-cursor,(int)b.Height);}
            if(buttons.Length>0){foreach(var r in buttons){Gap((int)r.Left-5);cursor=Math.Max(cursor,(int)Math.Ceiling(r.Right)+5);}Gap((int)b.Right-5);if(best.Width>=150)return best;}
        }
    }catch(Exception e) when(e is ElementNotAvailableException or InvalidOperationException or ArgumentException or COMException){}
    return new Rectangle(area.Left,area.Bottom-44,area.Width,44);}
    void PositionStrip(){if(naturalWidth<=0)return;var space=FreeSpace();float dpi=DeviceDpi/96f;
        int w=Math.Min(space.Width,(int)Math.Ceiling(naturalWidth*dpi)),h=Math.Min(space.Height,(int)Math.Ceiling(42*dpi));SetBounds(space.Right-w,space.Top+(space.Height-h)/2,w,h);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(Studio.Ground);if(naturalWidth<=0)return;g.ScaleTransform(Width/naturalWidth,Height/42f);
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using var rail=new SolidBrush(Studio.Line);using var text=new SolidBrush(Studio.Ink);using var muted=new SolidBrush(Studio.Muted);
        float x=0;
        for(int i=0;i<providerCount;i++){
            int id=providerIds[i];
            using var accent=new SolidBrush(Studio.Accents[id]);
            if(i>0)g.FillRectangle(rail,x,6,1,30);
            DrawMark(g,id,x);
            for(int r=0;r<2;r++){float pos=x+IconWidth;float y=rows[i,1-r].Count==0?11:2+r*19;
                for(int c=0;c<columns[i].Count;c++){
                    var col=columns[i][c];int j=c-(columns[i].Count-rows[i,r].Count);
                    if(j>=0){var (model,label,pct)=rows[i,r][j];
                        if(model.Length>0)DrawModel(g,model,new RectangleF(pos,y,col.model-4,18),accent);
                        g.DrawString(label,metricFont,muted,new RectangleF(pos+col.model,y,col.label,18),right);
                        float bx=pos+col.model+col.label+3;g.FillRectangle(rail,bx,y+8,RailWidth,3);
                        if(pct is double p)g.FillRectangle(accent,bx,y+8,(float)Math.Clamp(p/100,0,1)*RailWidth,3);
                        g.DrawString(Percent(pct),metricFont,text,new RectangleF(bx+RailWidth+2,y,col.value,18),right);
                    }
                    pos+=col.model+col.label+3+RailWidth+2+col.value+CellGap;
                }
            }x+=groupWidths[i];
        }
    }
    protected override void Dispose(bool disposing){if(disposing){stacking.Dispose();placement.Dispose();metricFont.Dispose();right.Dispose();modelFormat.Dispose();}base.Dispose(disposing);}
}
