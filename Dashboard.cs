using System.Runtime.InteropServices;
using System.Text.Json;

namespace Orbit;

internal sealed class Dashboard : Form
{
    private readonly MeterCard[] cards = Enumerable.Range(0,3).Select(i=>new MeterCard(i)).ToArray();
    private readonly Button refresh = new(), options = new(), connect = new();
    private readonly ContextMenuStrip accounts=new();
    private readonly Panel viewport=new(){AutoScroll=true,TabStop=false,BackColor=Studio.Ground};
    private readonly ToolTip tips = new() { AutoPopDelay=15000 };
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip menu = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval=60000 };
    private readonly ToolStripMenuItem pin = new("항상 위에 표시"), auto = new("1분마다 새로고침");
    private static readonly string Config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OrbitWidget","window.json");
    private string? agyPath;
    private readonly ToolStripMenuItem taskbar=new("작업표시줄에 표시"){CheckOnClick=true,Checked=true};
    private Icon? summaryIcon;
    private readonly UsageStrip strip;
    private sealed record Pref(bool Pin, bool Auto, int X, int Y, string? AgyPath = null, bool Taskbar = true);
    private bool busy, readAgain, exitRequested;
    private string updated="첫 조회 대기 중";
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    public Dashboard()
    {
        strip=new UsageStrip(Restore);
        Text="Orbit  ·  AI Usage Monitor"; Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath); BackColor=Studio.Ground; DoubleBuffered=true;
        AutoScaleMode=AutoScaleMode.None; FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
        ClientSize=new Size(476,556); Font=new Font("맑은 고딕",9); KeyPreview=true;
        Controls.Add(viewport);
        for(int i=0;i<3;i++){int id=i;viewport.Controls.Add(cards[i]);cards[i].Click+=(_,_)=>ShowDetail(id);}
        Configure(refresh,"새로고침",(_,_)=>_ = LoadMeters()); Configure(options,"설정  ···",(_,_)=>menu.Show(options,new Point(0,options.Height)));
        Configure(connect,"계정 로그인",(_,_)=>accounts.Show(connect,new Point(0,connect.Height)));
        connect.ForeColor=Studio.Accents[0]; tips.SetToolTip(connect,"서비스를 선택해 공식 로그인을 엽니다. 기존 로그인은 자동 사용합니다.");
        for(int i=0;i<3;i++){int id=i;var item=new ToolStripMenuItem(Studio.Names[id]+" · 확인 중");accounts.Items.Add(item);item.Click+=async (_,_)=>{item.Enabled=false;try{await Login(id);}finally{if(!IsDisposed)item.Enabled=true;}};}
        tips.SetToolTip(refresh,"지금 다시 읽기 (F5)");
        menu.Renderer=new ToolStripProfessionalRenderer(new Studio.MenuPalette()){RoundedEdges=false};
        menu.ForeColor=Studio.Ink;
        menu.Items.Add("위젯 열기",null,(_,_)=>Restore()); menu.Items.Add(new ToolStripSeparator()); menu.Items.Add(pin);menu.Items.Add(auto);
        pin.CheckOnClick=auto.CheckOnClick=true;auto.Checked=true;
        menu.Items.Add(taskbar);
        accounts.Renderer=menu.Renderer;accounts.ForeColor=Studio.Ink;
        menu.Items.Add("트레이로 숨기기",null,(_,_)=>Hide()); menu.Items.Add("종료",null,(_,_)=>{exitRequested=true;Close();});
        tray=new NotifyIcon { Icon=Icon,Text="Orbit · AI 사용량",ContextMenuStrip=menu,Visible=true }; tray.DoubleClick+=(_,_)=>Restore();
        try { var p=JsonSerializer.Deserialize<Pref>(File.ReadAllText(Config)); if(p!=null){taskbar.Checked=p.Taskbar;agyPath=p.AgyPath;if(agyPath!=null)Environment.SetEnvironmentVariable("ANTIGRAVITY_CLI_PATH",agyPath);TopMost=pin.Checked=p.Pin;auto.Checked=p.Auto;if(Screen.AllScreens.Any(s=>s.WorkingArea.Contains(new Rectangle(p.X,p.Y,120,80)))){StartPosition=FormStartPosition.Manual;Location=new Point(p.X,p.Y);}} } catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException) { }
        ShowInTaskbar=taskbar.Checked;
        taskbar.CheckedChanged+=(_,_)=>{ShowInTaskbar=taskbar.Checked;if(taskbar.Checked&&!Visible){WindowState=FormWindowState.Minimized;Show();}UpdateSummary();Save();};
        pin.CheckedChanged+=(_,_)=>{TopMost=pin.Checked;Save();};auto.CheckedChanged+=(_,_)=>{timer.Enabled=auto.Checked;Invalidate();Save();};
        timer.Tick+=(_,_)=>_ = LoadMeters(); Shown+=(_,_)=>{timer.Enabled=auto.Checked;UpdateSummary();_ = LoadMeters();};
        KeyDown+=(_,e)=>{if(e.KeyCode==Keys.F5){e.Handled=true;_ = LoadMeters();}};
    }
    private void SizeLayout()
    {
        float s=DeviceDpi/96f; int D(int x)=>(int)Math.Round(x*s);
        int width=D(428), gap=D(9), top=D(145), footer=D(54);
        var heights=cards.Select(card=>card.MeasureHeight(width)).ToArray();
        int content=heights.Sum()+gap*(cards.Length-1);
        int maxHeight=Screen.FromControl(this).WorkingArea.Height-(Height-ClientSize.Height)-D(12);
        int visible=Math.Min(content,Math.Max(D(64),maxHeight-top-footer));
        var scroll=-viewport.AutoScrollPosition.Y;
        viewport.SuspendLayout();viewport.AutoScrollPosition=Point.Empty;
        ClientSize=new Size(D(476),top+visible+footer);
        viewport.SetBounds(0,top,ClientSize.Width,visible);
        int y=0;for(int i=0;i<cards.Length;i++){cards[i].SetBounds(D(24),y,width,heights[i]);y+=heights[i]+gap;}
        viewport.AutoScrollMinSize=new Size(0,content);
        viewport.ResumeLayout(true);viewport.AutoScrollPosition=new Point(0,scroll);
        refresh.SetBounds(D(288),ClientSize.Height-D(41),D(82),D(29));options.SetBounds(D(377),refresh.Top,D(75),D(29));
        connect.SetBounds(D(173),refresh.Top,D(108),D(29));
        if(Visible && WindowState==FormWindowState.Normal){var area=Screen.FromControl(this).WorkingArea;if(Bottom>area.Bottom)Top=Math.Max(area.Top,area.Bottom-Height);}
        Invalidate();
    }
    protected override void OnLoad(EventArgs e){base.OnLoad(e);SizeLayout();int yes=1;DwmSetWindowAttribute(Handle,20,ref yes,4);}
    protected override void OnDpiChanged(DpiChangedEventArgs e){base.OnDpiChanged(e);SizeLayout();}
    private void Configure(Button b,string text,EventHandler action){b.Text=text;b.ForeColor=Studio.Ink;b.BackColor=Color.FromArgb(30,40,48);b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Studio.Line;b.Cursor=Cursors.Hand;b.Click+=action;Controls.Add(b);}
    private void Restore(){Show();WindowState=FormWindowState.Normal;Activate();}
    private async Task Login(int id)
    {
        try
        {
            using var cli=AccountCli.Login(id);
            if(cli==null)return;
            await cli.WaitForExitAsync();
            if(!IsDisposed)await LoadMeters();
        }
        catch(Exception e) when(e is System.ComponentModel.Win32Exception or FileNotFoundException){if(!IsDisposed)MessageBox.Show(this,$"{Studio.Names[id]} 공식 CLI를 실행할 수 없습니다. 설치 상태를 확인하세요.");}
    }
    private void Save(){try{Directory.CreateDirectory(Path.GetDirectoryName(Config)!);var loc=WindowState==FormWindowState.Normal?Location:RestoreBounds.Location;File.WriteAllText(Config,JsonSerializer.Serialize(new Pref(pin.Checked,auto.Checked,loc.X,loc.Y,agyPath,taskbar.Checked)));}catch(Exception e) when(e is IOException or UnauthorizedAccessException){}}
    private void UpdateSummary(){
        var data=cards.Select(card=>card.Data).ToArray();
        if(taskbar.Checked){strip.UpdateMeters(data);if(!strip.Visible)strip.Show();}else strip.Hide();
        string summary=TaskbarUsage.Summary(data);
        Text=taskbar.Checked?"Orbit · "+summary:"Orbit · AI Usage Monitor";
        tray.Text="한도 중 최대 사용률\n"+summary;
        var old=summaryIcon;summaryIcon=TaskbarUsage.Draw(data);Icon=summaryIcon;tray.Icon=summaryIcon;old?.Dispose();
    }
    private async Task LoadMeters()
    {
        if(IsDisposed || Disposing)return;
        if(busy){readAgain=true;return;}
        busy=true;refresh.Enabled=false;Invalidate();
        Meter ReadClaude()=>ClaudeAccountUsage.Read()??new Meter("—","계정 조회 불가","로그인 상태, 계정 권한 또는 네트워크를 확인하세요.");
        try { await Task.WhenAll(new Func<Meter>[] {CodexSource.Read,ReadClaude,AgyReport.Read}.Select(async (source,i)=>{
            Meter m;try{m=await Task.Run(source);}catch(Exception){m=new("—","조회 실패","사용 기록에 접근할 수 없습니다.");}
            bool? signedIn=m.Rows is {Count:>0}?true:null;
            if(i==1 && signedIn==null)signedIn=await Task.Run(AccountCli.ClaudeLoginStatus);
            if(!IsDisposed && !Disposing){
                var item=(ToolStripMenuItem)accounts.Items[i];item.Checked=signedIn==true;
                item.Text=Studio.Names[i]+" · "+(signedIn switch {true=>"로그인됨",false=>"로그인 필요",null=>"로그인 확인 불가"});
                item.ToolTipText=item.Checked?"클릭하면 다시 로그인합니다.":"클릭하면 공식 로그인 창을 엽니다.";
                cards[i].UpdateData(m);tips.SetToolTip(cards[i],cards[i].FullDetail);UpdateSummary();if(WindowState!=FormWindowState.Minimized)SizeLayout();}
        }));updated=$"마지막 조회  {DateTime.Now:HH:mm:ss}"; }
        finally {busy=false;if(!IsDisposed && !Disposing){refresh.Enabled=true;Invalidate();if(readAgain){readAgain=false;_ = LoadMeters();}}}
    }
    private void ShowDetail(int i)
    {
        var m=cards[i].Data;
        using var dialog=new Form {Text=Studio.Names[i]+" · 사용 기록",StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=Studio.Ground,ForeColor=Studio.Ink,Font=Font,ClientSize=new Size(390,236),AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96,96)};
        var table=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20),RowCount=4,ColumnCount=1};dialog.Controls.Add(table);
        table.RowStyles.Add(new RowStyle(SizeType.Absolute,28));table.RowStyles.Add(new RowStyle(SizeType.Absolute,43));table.RowStyles.Add(new RowStyle(SizeType.Percent,100));table.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
        table.Controls.Add(new Label{Text=Studio.Names[i].ToUpperInvariant(),Dock=DockStyle.Fill,ForeColor=Studio.Accents[i]});
        table.Controls.Add(new Label{Text=m.Value+"   "+m.Unit,Dock=DockStyle.Fill,Font=new Font(Font.FontFamily,16)});
        table.Controls.Add(new TextBox{Text=cards[i].FullDetail,ReadOnly=true,Multiline=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,BackColor=Studio.Ground,ForeColor=Studio.Muted,BorderStyle=BorderStyle.None});
        var row=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};table.Controls.Add(row);
        var close=new Button{Text="닫기",FlatStyle=FlatStyle.Flat,DialogResult=DialogResult.Cancel};row.Controls.Add(close);dialog.CancelButton=close;
        dialog.ShowDialog(this);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);var g=e.Graphics;Studio.Prepare(g,ClientSize.Width/476f);
        Studio.Type(g,"O R B I T     /     S T U D I O",24,15,250,22,11,Studio.Accents[0],"Segoe UI Semibold");
        Studio.Type(g,"DESKTOP EDITION    /    01",257,15,195,22,10,Studio.Muted,"Consolas",right:true);
        using var line=new Pen(Studio.Line);g.DrawLine(line,24,46,452,46);Studio.OrbitArt(g);
        using var titleFont=new Font("Georgia",42,GraphicsUnit.Pixel);using var titleInk=new SolidBrush(Studio.Ink);
        g.DrawString("Usage Atlas",titleFont,titleInk,new PointF(20,51));
        Studio.Type(g,"AI 사용량 모니터",25,110,240,25,15,Studio.Muted);
        float footer=ClientSize.Height/(ClientSize.Width/476f)-42;
        using var dot=new SolidBrush(auto.Checked?Studio.Accents[0]:Studio.Muted);g.FillEllipse(dot,25,footer+12,6,6);
        Studio.Type(g,busy?"사용 기록 조회 중…":updated+(connect.Visible?"":auto.Checked?"   ·   자동":"   ·   수동"),37,footer,connect.Visible?133:242,28,12,Studio.Muted);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(!exitRequested && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}
        base.OnFormClosing(e);
        if(!e.Cancel)Save();
    }
    protected override void Dispose(bool disposing){if(disposing){strip.Dispose();timer.Dispose();tray?.Dispose();menu.Dispose();accounts.Dispose();tips.Dispose();}base.Dispose(disposing);if(disposing)summaryIcon?.Dispose();}
}
