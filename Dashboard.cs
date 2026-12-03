using System.Runtime.InteropServices;
using System.Text.Json;

namespace Orbit;

internal sealed class Dashboard : Form
{
    private readonly MeterCard[] cards = Enumerable.Range(0,3).Select(i=>new MeterCard(i)).ToArray();
    private readonly Button refresh = new(), options = new(), connect = new();
    private readonly ContextMenuStrip accounts=new();
    private readonly ToolStripMenuItem cliLogin=new("CLI 로그인");
    private readonly Panel viewport=new(){AutoScroll=true,TabStop=false,BackColor=Studio.Ground};
    private readonly ToolTip tips = new() { AutoPopDelay=15000 };
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip menu = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval=15000 };
    private readonly ToolStripMenuItem pin = new("항상 위에 표시"), auto = new("자동 새로고침");
    private readonly string Config;
    private int connected;
    private int selectedProviders=7;
    private readonly ToolStripMenuItem providerView=new("보기 설정");
    private readonly Label empty=new(){ForeColor=Studio.Muted,TextAlign=ContentAlignment.MiddleCenter};
    private string? agyPath;
    private readonly ToolStripMenuItem taskbar=new("작업표시줄에 표시"){CheckOnClick=true,Checked=true};
    private Icon? summaryIcon;
    private readonly UsageStrip strip;
    private readonly Meter?[] readings=new Meter?[3];
    private readonly Meter?[] cliReadings=new Meter?[3];
    private readonly Meter?[] webReadings=new Meter?[3];
    private readonly ToolStripMenuItem usedMode=new("사용량"), remainingMode=new("남은사용량");
    private readonly ToolStripMenuItem stripDesign=new("작업표시줄 디자인");
    private readonly FileSystemWatcher claudeLiveWatcher;
    private readonly ProviderWebSession?[] webSessions=[new(0),new(1),null];
    private readonly ToolStripMenuItem[] webAccounts=[new("Codex"),new("Claude")];
    private ProviderSchedule[] webSchedules=[new(1),new(3)];
    private int webConnected;
    private bool remaining;
    private StripStyle? appearance;
    private sealed record Pref(bool Pin, bool Auto, int X, int Y, string? AgyPath = null, bool Taskbar = true, int Connected=0,
        int CodexInterval=1, int ClaudeInterval=3, int AgyInterval=1, DateTimeOffset? CodexRetryAt=null,
        DateTimeOffset? ClaudeRetryAt=null, DateTimeOffset? AgyRetryAt=null,bool Remaining=false,int SelectedProviders=7,string? MonitorDevice=null,
        StripStyle? Appearance=null,DateTimeOffset? ClaudeWebRetryAt=null,bool ClaudeWebConnected=false,
        DateTimeOffset? CodexWebRetryAt=null,bool CodexWebConnected=false);
    private ProviderSchedule[] schedules =
    [
        new ProviderSchedule(1), new ProviderSchedule(3), new ProviderSchedule(1)
    ];
    private bool exitRequested;
    private string updated="첫 조회 대기 중";
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    public Dashboard(string? configPath=null)
    {
        Config=configPath??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OrbitWidget","window.json");
        strip=new UsageStrip(Restore,()=>_ = LoadMeters(bypassInterval:true));
        Text="Orbit  ·  AI Usage Monitor"; Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath); BackColor=Studio.Ground; DoubleBuffered=true;
        AutoScaleMode=AutoScaleMode.None; FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
        ClientSize=new Size(476,556); Font=new Font("맑은 고딕",9); KeyPreview=true;
        Controls.Add(viewport);
        viewport.Controls.Add(empty);
        for(int i=0;i<3;i++){int id=i;viewport.Controls.Add(cards[i]);cards[i].Click+=(_,_)=>ShowDetail(id);}
        Configure(refresh,"새로고침",(_,_)=>_ = LoadMeters(bypassInterval:true)); Configure(options,"설정  ···",(_,_)=>menu.Show(options,new Point(0,options.Height)));
        Configure(connect,"계정 로그인",(_,_)=>accounts.Show(connect,new Point(0,connect.Height)));
        connect.ForeColor=Studio.Accents[0]; tips.SetToolTip(connect,"서비스를 선택해 공식 로그인을 엽니다. 기존 로그인은 자동 사용합니다.");
        for(int i=0;i<3;i++){int id=i;var item=new ToolStripMenuItem(Studio.Names[id]+" · 확인 중");cliLogin.DropDownItems.Add(item);item.Click+=async (_,_)=>{item.Enabled=false;try{await Login(id);}finally{if(!IsDisposed)item.Enabled=true;}};}
        accounts.Items.Add(cliLogin);
        var webLogin=new ToolStripMenuItem("웹 로그인");
        accounts.Items.Add(webLogin);
        for(int id=0;id<webAccounts.Length;id++)
        {
            int provider=id;
            var item=webAccounts[id];
            var session=webSessions[id]!;
            webLogin.DropDownItems.Add(item);
            item.Click+=(_,_) =>
            {
                try { session.Connect(this); UpdateWebStatus(provider,"로그인 후 사용량 가져오기"); }
                catch(Exception) { UpdateWebStatus(provider,"오류"); }
            };
            session.LoginFinished+=async ()=>await ReadWeb(provider,DateTimeOffset.UtcNow,true);
        }
        webLogin.DropDownItems.Add(new ToolStripMenuItem("Antigravity · CLI 로그인에서 연결"){Enabled=false});
        tips.SetToolTip(refresh,"지금 다시 읽기 (F5)");
        menu.Renderer=new ToolStripProfessionalRenderer(new Studio.MenuPalette()){RoundedEdges=false};
        menu.ForeColor=Studio.Ink;
        menu.Items.Add("위젯 열기",null,(_,_)=>Restore()); menu.Items.Add(new ToolStripSeparator()); menu.Items.Add(pin);menu.Items.Add(auto);
        var startup=new WindowsStartup(Application.ExecutablePath);
        var startAtLogin=new ToolStripMenuItem("윈도우 시작 시 자동 시작");
        menu.Items.Add(startAtLogin);
        menu.Opening+=(_,_)=>{
            try{startAtLogin.Checked=startup.IsEnabled();startAtLogin.Enabled=true;}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException){startAtLogin.Enabled=false;}
        };
        startAtLogin.Click+=(_,_)=>{
            try{startup.SetEnabled(!startAtLogin.Checked);startAtLogin.Checked=startup.IsEnabled();}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException){
                MessageBox.Show(this,"Windows 시작 설정을 변경하지 못했습니다. 현재 사용자의 시작 프로그램 권한을 확인하세요.","ORBIT");
            }
        };
        var mode=new ToolStripMenuItem("보기 모드");mode.DropDownItems.AddRange(new ToolStripItem[]{remainingMode,usedMode});menu.Items.Add(mode);
        menu.Items.Add(providerView);
        var monitors=new ToolStripMenuItem("작업표시줄 모니터");menu.Items.Add(monitors);
        menu.Opening+=(_,_)=>PopulateMonitors(monitors);
        remainingMode.Click+=(_,_)=>SetViewMode(true);usedMode.Click+=(_,_)=>SetViewMode(false);
        for (int i = 0; i < cards.Length; i++)
        {
            int id = i;
            var intervals = new ToolStripMenuItem(Studio.Names[i] + " 새로고침 간격");
            foreach (int minutes in ProviderSchedule.AllowedIntervals)
            {
                int selected = minutes;
                var choice = new ToolStripMenuItem(selected + "분") { CheckOnClick = true };
                choice.Click += (_, _) => SetInterval(id, selected);
                intervals.DropDownItems.Add(choice);
            }
            menu.Items.Add(intervals);
        }
        pin.CheckOnClick=auto.CheckOnClick=true;auto.Checked=true;
        menu.Items.Add(taskbar);
        ConfigureStripDesignMenu();
        menu.Items.Add(stripDesign);
        menu.Items.Add("Claude 상태줄 실시간 사용량 설치",null,(_,_)=>InstallClaudeLiveBridge());
        accounts.Renderer=menu.Renderer;accounts.ForeColor=Studio.Ink;
        menu.Items.Add("트레이로 숨기기",null,(_,_)=>Hide()); menu.Items.Add("종료",null,(_,_)=>{exitRequested=true;Close();});
        tray=new NotifyIcon { Icon=Icon,Text="Orbit · AI 사용량",ContextMenuStrip=menu,Visible=true }; tray.DoubleClick+=(_,_)=>Restore();
        try { var p=JsonSerializer.Deserialize<Pref>(File.ReadAllText(Config)); if(p!=null){strip.SelectMonitor(p.MonitorDevice);selectedProviders=p.SelectedProviders&7;remaining=p.Remaining;connected=p.Connected&7;schedules=[new ProviderSchedule(p.CodexInterval,p.CodexRetryAt),new ProviderSchedule(p.ClaudeInterval,p.ClaudeRetryAt),new ProviderSchedule(p.AgyInterval,p.AgyRetryAt)];webSchedules=[new(p.CodexInterval,p.CodexWebRetryAt),new(p.ClaudeInterval,p.ClaudeWebRetryAt)];webConnected=(p.CodexWebConnected&&webSessions[0]!.IsEnabled?1:0)|(p.ClaudeWebConnected&&webSessions[1]!.IsEnabled?2:0);appearance=p.Appearance; if(appearance is { } style){strip.ApplyStyle(style);appearance=strip.Style;}taskbar.Checked=p.Taskbar;agyPath=p.AgyPath;if(agyPath!=null)Environment.SetEnvironmentVariable("ANTIGRAVITY_CLI_PATH",agyPath);TopMost=pin.Checked=p.Pin;auto.Checked=p.Auto;if(Screen.AllScreens.Any(s=>s.WorkingArea.Contains(new Rectangle(p.X,p.Y,120,80)))){StartPosition=FormStartPosition.Manual;Location=new Point(p.X,p.Y);}}}catch(Exception) when(true){}
        for(int id=0;id<webAccounts.Length;id++)
            if((webConnected&(1<<id))!=0)UpdateWebStatus(id,"연결됨");
        for(int i=0;i<cards.Length;i++){
            int id=i;var choice=new ToolStripMenuItem(Studio.Names[i]){CheckOnClick=true,Checked=(selectedProviders&(1<<i))!=0};
            providerView.DropDownItems.Add(choice);
            choice.Click+=(_,_)=>SetProviderVisible(id,choice.Checked);
        }
        remainingMode.Checked=remaining;usedMode.Checked=!remaining;
        ShowInTaskbar=taskbar.Checked;
        taskbar.CheckedChanged+=(_,_)=>{ShowInTaskbar=taskbar.Checked;if(taskbar.Checked&&!Visible){WindowState=FormWindowState.Minimized;Show();}UpdateSummary();Save();};
        pin.CheckedChanged+=(_,_)=>{TopMost=pin.Checked;Save();};auto.CheckedChanged+=(_,_)=>{timer.Enabled=auto.Checked;Invalidate();Save();};
        timer.Tick+=(_,_)=>_ = LoadMeters(); Shown+=(_,_)=>{timer.Enabled=auto.Checked;UpdateSummary();_ = LoadMeters(bypassInterval:true);};
        KeyDown+=(_,e)=>{if(e.KeyCode==Keys.F5){e.Handled=true;_ = LoadMeters(bypassInterval:true);}};
        var liveDirectory=Path.GetDirectoryName(ClaudeLiveUsage.DefaultPath)!;
        Directory.CreateDirectory(liveDirectory);
        claudeLiveWatcher=new FileSystemWatcher(liveDirectory,Path.GetFileName(ClaudeLiveUsage.DefaultPath))
        {
            NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size,
            EnableRaisingEvents=Directory.Exists(liveDirectory)
        };
        claudeLiveWatcher.Changed+=OnClaudeLiveChanged;
        claudeLiveWatcher.Created+=OnClaudeLiveChanged;
        claudeLiveWatcher.Renamed+=(_,_)=>ReadClaudeLive();
        UpdateIntervalMenu();
        UpdateStripStyleMenu();
    }
    private void ConfigureStripDesignMenu()
    {
        var radius=new ToolStripMenuItem("모서리 반경");
        foreach(int value in new[]{0,6,12,20})
        {
            var item=new ToolStripMenuItem(value.ToString()){Tag=value};
            item.Click+=(_,_)=>SetStripStyle(strip.Style with { Radius=value });
            radius.DropDownItems.Add(item);
        }
        var borderWidth=new ToolStripMenuItem("테두리 두께");
        foreach(int value in new[]{0,1,2})
        {
            var item=new ToolStripMenuItem(value.ToString()){Tag=value};
            item.Click+=(_,_)=>SetStripStyle(strip.Style with { BorderWidth=value });
            borderWidth.DropDownItems.Add(item);
        }
        stripDesign.DropDownItems.Add(radius);
        stripDesign.DropDownItems.Add(borderWidth);
        stripDesign.DropDownItems.Add(new ToolStripSeparator());
        stripDesign.DropDownItems.Add("테두리 색...",null,(_,_)=>ChooseStripColor(true));
        stripDesign.DropDownItems.Add("배경 색...",null,(_,_)=>ChooseStripColor(false));
        stripDesign.DropDownItems.Add(new ToolStripSeparator());
        stripDesign.DropDownItems.Add("기본값으로 재설정",null,(_,_)=>ResetStripStyle());
        stripDesign.DropDownOpening+=(_,_)=>UpdateStripStyleMenu();
    }
    private void UpdateStripStyleMenu()
    {
        var style=strip.Style;
        foreach(ToolStripMenuItem item in ((ToolStripMenuItem)stripDesign.DropDownItems[0]).DropDownItems)
            item.Checked=item.Tag is int value&&value==style.Radius;
        foreach(ToolStripMenuItem item in ((ToolStripMenuItem)stripDesign.DropDownItems[1]).DropDownItems)
            item.Checked=item.Tag is int value&&value==style.BorderWidth;
    }
    private void ChooseStripColor(bool border)
    {
        var style=strip.Style;
        int rgb=border?style.BorderRgb:style.BackgroundRgb;
        using var dialog=new ColorDialog{FullOpen=true,Color=Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255)};
        if(dialog.ShowDialog(this)==DialogResult.OK)
        {
            int color=(dialog.Color.R<<16)|(dialog.Color.G<<8)|dialog.Color.B;
            SetStripStyle(border?style with { BorderRgb=color }:style with { BackgroundRgb=color });
        }
    }
    private void SetStripStyle(StripStyle style)
    {
        var sanitized=style with { BorderRgb=style.BorderRgb&0xFFFFFF, BackgroundRgb=style.BackgroundRgb&0xFFFFFF };
        appearance=sanitized;
        strip.ApplyStyle(sanitized);
        UpdateStripStyleMenu();
        Save();
    }
    private void ResetStripStyle()
    {
        appearance=null;
        strip.ApplyStyle(new StripStyle());
        UpdateStripStyleMenu();
        Save();
    }
    private void SizeLayout()
    {
        float s=DeviceDpi/96f; int D(int x)=>(int)Math.Round(x*s);
        int width=D(428), gap=D(7), top=D(75), footer=D(50);
        var active=Enumerable.Range(0,cards.Length).Where(IsDisplayed).ToArray();
        var heights=active.Select(i=>cards[i].MeasureHeight(width)).ToArray();
        int content=active.Length==0?D(70):heights.Sum()+gap*(active.Length-1);
        int maxHeight=Screen.FromControl(this).WorkingArea.Height-(Height-ClientSize.Height)-D(12);
        int visible=Math.Min(content,Math.Max(D(64),maxHeight-top-footer));
        var scroll=-viewport.AutoScrollPosition.Y;
        viewport.SuspendLayout();viewport.AutoScrollPosition=Point.Empty;
        ClientSize=new Size(D(476),top+visible+footer);
        viewport.SetBounds(0,top,ClientSize.Width,visible);
        empty.Text=selectedProviders==0?"설정 → 보기 설정에서 표시할 서비스를 선택하세요.":schedules.Concat(webSchedules).Any(schedule=>schedule.IsRefreshing)?"연결된 계정을 확인하고 있습니다.":"선택한 서비스의 연결 계정이 없습니다. ‘계정 로그인’을 선택하세요.";
        empty.SetBounds(D(24),0,width,D(70));empty.Visible=active.Length==0;
        for(int i=0;i<cards.Length;i++)cards[i].Visible=IsDisplayed(i);
        int y=0;for(int j=0;j<active.Length;j++){cards[active[j]].SetBounds(D(24),y,width,heights[j]);y+=heights[j]+gap;}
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
            if(!IsDisposed)await LoadMeters(bypassInterval:true,only:id);
        }
        catch(Exception e) when(e is System.ComponentModel.Win32Exception or FileNotFoundException){if(!IsDisposed)MessageBox.Show(this,$"{Studio.Names[id]} 공식 CLI를 실행할 수 없습니다. 설치 상태를 확인하세요.");}
    }
    private bool IsDisplayed(int id)=>(selectedProviders&(1<<id))!=0 &&
        ((connected|webConnected)&(1<<id))!=0;
    internal void SetProviderVisible(int id,bool visible){
        if(visible)selectedProviders|=1<<id;else selectedProviders&=~(1<<id);
        ((ToolStripMenuItem)providerView.DropDownItems[id]).Checked=visible;
        UpdateSummary();SizeLayout();Save();
    }
    private void SetInterval(int id, int minutes)
    {
        schedules[id].SetInterval(minutes, DateTimeOffset.UtcNow);
        if(id<webSchedules.Length)webSchedules[id].SetInterval(minutes,DateTimeOffset.UtcNow);
        UpdateIntervalMenu();
        Save();
    }
    private void UpdateIntervalMenu()
    {
        for (int i = 0; i < cards.Length; i++)
        {
            var menuItem = (ToolStripMenuItem)menu.Items.Cast<ToolStripItem>().Single(item => item.Text == Studio.Names[i] + " 새로고침 간격");
            foreach (ToolStripMenuItem item in menuItem.DropDownItems)
                item.Checked = item.Text == schedules[i].IntervalMinutes + "분";
        }
    }
    private void PopulateMonitors(ToolStripMenuItem menuItem){
        while(menuItem.DropDownItems.Count>0)menuItem.DropDownItems[0].Dispose();
        void Add(string label,string? device){
            var item=new ToolStripMenuItem(label){Checked=strip.PreferredMonitor==device};
            item.Click+=(_,_)=>{strip.SelectMonitor(device);Save();};
            menuItem.DropDownItems.Add(item);
        }
        Add("주 모니터 자동 선택",null);
        menuItem.DropDownItems.Add(new ToolStripSeparator());
        var target=strip.TargetScreen;
        foreach(var s in Screen.AllScreens.OrderBy(s=>s.DeviceName)){
            string name=s.DeviceName.Replace(@"\\.\DISPLAY","모니터 ");
            Add($"{name} · {s.Bounds.Width}×{s.Bounds.Height}"+(s.Primary?" · 주 모니터":"")+(s.DeviceName==target.DeviceName?" · 표시 위치":""),s.DeviceName);
        }
    }
    private void Save(){try{Directory.CreateDirectory(Path.GetDirectoryName(Config)!);var loc=WindowState==FormWindowState.Normal?Location:RestoreBounds.Location;File.WriteAllText(Config,JsonSerializer.Serialize(new Pref(pin.Checked,auto.Checked,loc.X,loc.Y,agyPath,taskbar.Checked,connected,schedules[0].IntervalMinutes,schedules[1].IntervalMinutes,schedules[2].IntervalMinutes,schedules[0].RetryAt,schedules[1].RetryAt,schedules[2].RetryAt,remaining,selectedProviders,strip.PreferredMonitor,appearance,webSchedules[1].RetryAt,(webConnected&2)!=0,webSchedules[0].RetryAt,(webConnected&1)!=0)));}catch(Exception e) when(e is IOException or UnauthorizedAccessException){}}
    internal void SetViewMode(bool showRemaining){
        remaining=showRemaining;remainingMode.Checked=remaining;usedMode.Checked=!remaining;
        for(int i=0;i<cards.Length;i++)if(readings[i] is Meter m)DisplayReading(i,m);
        UpdateSummary();SizeLayout();Save();
    }
    private void DisplayReading(int id,Meter m){cards[id].UpdateData(m.ForDisplay(remaining));tips.SetToolTip(cards[id],cards[id].FullDetail);}
    private void UpdateSummary(){
        var data=Enumerable.Range(0,cards.Length).Where(IsDisplayed).Select(i=>(Id:i,Data:cards[i].Data)).ToArray();
        if(taskbar.Checked&&data.Length>0){strip.UpdateMeters(data);if(!strip.Visible)strip.Show();}else strip.Hide();
        string summary=data.Length==0?"표시할 서비스 없음":TaskbarUsage.Summary(data,remaining);
        Text=taskbar.Checked?(remaining?"Orbit · 남은사용량 · ":"Orbit · ")+summary:"Orbit · AI Usage Monitor";
        tray.Text=(remaining?"한도 중 최소 잔여율\n":"한도 중 최대 사용률\n")+summary;
        var old=summaryIcon;summaryIcon=TaskbarUsage.Draw(data,remaining);Icon=summaryIcon;tray.Icon=summaryIcon;old?.Dispose();
    }
    private void UpdateWebStatus(int id,string status)
    {
        webAccounts[id].Checked=(webConnected&(1<<id))!=0;
        webAccounts[id].Text=Studio.Names[id]+" · "+status;
    }
    private async Task ReadWeb(int id,DateTimeOffset now,bool bypassInterval)
    {
        if(IsDisposed || Disposing || webSessions[id] is not { IsEnabled:true, IsLoginWindowOpen:false } session)return;
        var schedule=webSchedules[id];
        if(!schedule.TryStart(now,bypassInterval))
        {
            if(schedule.RetryAt is { } retryAt&&now<retryAt){
                ApplyWebReading(id,new Meter("—","웹 조회 대기",$"다음 웹 조회 가능 시간: {retryAt.LocalDateTime:HH:mm:ss}",RetryAt:retryAt));
            }
            return;
        }
        try
        {
            UpdateWebStatus(id,"확인 중");
            var meter=await session.ReadAsync();
            schedule.Complete(DateTimeOffset.UtcNow,meter.RetryAt);
            if(IsDisposed || Disposing)return;
            ApplyWebReading(id,meter);
            updated=$"마지막 조회  {DateTime.Now:HH:mm:ss}";
            Invalidate();
        }
        catch(Exception)
        {
            schedule.Complete(DateTimeOffset.UtcNow,null);
            if(!IsDisposed && !Disposing)
                ApplyWebReading(id,new Meter("—","웹 조회 실패",$"{Studio.Names[id]} 웹 사용량을 읽을 수 없습니다."));
        }
        finally
        {
            if(schedule.IsRefreshing)schedule.Cancel();
        }
    }
    internal void ApplyWebReading(int id,Meter meter)
    {
        if(meter.SignedIn==true)webConnected|=1<<id;
        else if(meter.SignedIn==false)webConnected&=~(1<<id);
        UpdateWebStatus(id,meter.SignedIn switch
        {
            true=>"연결됨",
            false=>"로그인 필요",
            _=>meter.RetryAt is not null?"대기 중":"오류"
        });
        webReadings[id]=meter;
        DisplayAvailableReading(id);
        Save();
    }
    private static bool HasUsage(Meter? meter) => meter?.Percent is not null ||
        meter?.Rows?.Any(row=>row.Percent is not null)==true;

    private async Task LoadMeters(bool bypassInterval=false, int? only=null)
    {
        if(IsDisposed || Disposing)return;
        Meter ReadClaude()=>ClaudeLiveUsage.Read()??ClaudeAccountUsage.Read()??new Meter("—","계정 조회 불가","로그인 상태, 계정 권한 또는 네트워크를 확인하세요.");
        var now=DateTimeOffset.UtcNow;
        var tasks=new Func<Meter>[] {CodexSource.Read,ReadClaude,AgyReport.Read}.Select(async (source,i)=>{
            if(only is not null && i!=only)return;
            if(i==1 && schedules[i].RetryAt is {} deadline && now<deadline){
                if(ClaudeLiveUsage.Read() is {} live)ApplyReading(1,live,null);
                else await ReadWeb(i,now,bypassInterval);
                return;
            }
            if(!schedules[i].TryStart(now,bypassInterval))
            {
                if(!schedules[i].IsRefreshing && !HasUsage(cliReadings[i]))
                    await ReadWeb(i,now,bypassInterval);
                return;
            }
            try
            {
                Meter m;try{m=await Task.Run(source);}catch(Exception){m=new("—","조회 실패","사용 기록에 접근할 수 없습니다.");}
                bool? signedIn=m.SignedIn??(m.Rows is {Count:>0}?true:null);
                if(i==1 && signedIn==null && m.RetryAt is null)signedIn=await Task.Run(AccountCli.ClaudeLoginStatus);
                if(!IsDisposed && !Disposing)ApplyReading(i,m,signedIn);
                schedules[i].Complete(DateTimeOffset.UtcNow,m.RetryAt);
                Save();
                if(!HasUsage(m))await ReadWeb(i,DateTimeOffset.UtcNow,bypassInterval);
                updated=$"마지막 조회  {DateTime.Now:HH:mm:ss}";
            }
            finally
            {
                if(schedules[i].IsRefreshing)schedules[i].Cancel();
            }
        });
        Invalidate();
        await Task.WhenAll(tasks);
        if(!IsDisposed && !Disposing){if(!Enumerable.Range(0,cards.Length).Any(IsDisplayed))SizeLayout();Invalidate();}
    }
    private void OnClaudeLiveChanged(object? sender, FileSystemEventArgs e)
    {
        if (!IsDisposed)
            BeginInvoke((Action)ReadClaudeLive);
    }
    private void ReadClaudeLive()
    {
        if (IsDisposed || Disposing)
            return;
        var live=ClaudeLiveUsage.Read();
        if (live is null)
            return;
        // The status-line snapshot has no account identifier; never merge it with OAuth model rows.
        ApplyReading(1,live,null);
        updated=$"Claude 상태줄 업데이트  {DateTime.Now:HH:mm:ss}";
        Invalidate();
    }
    private void InstallClaudeLiveBridge()
    {
        try
        {
            ClaudeLiveBridge.Install();
            var directory=Path.GetDirectoryName(ClaudeLiveUsage.DefaultPath)!;
            claudeLiveWatcher.EnableRaisingEvents=Directory.Exists(directory);
            MessageBox.Show(this,"Claude 상태줄 실시간 사용량 연결을 설치했습니다.","Orbit",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
        catch(Exception exception) when(exception is IOException or UnauthorizedAccessException or InvalidOperationException or FileNotFoundException or System.ComponentModel.Win32Exception or PlatformNotSupportedException)
        {
            MessageBox.Show(this,$"Claude 상태줄 연결을 설치하지 못했습니다.{Environment.NewLine}{exception.Message}","Orbit",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }
    internal void ApplyReading(int id,Meter meter,bool? signedIn){
        var old=connected;
        if(signedIn==true)connected|=1<<id;else if(signedIn==false)connected&=~(1<<id);
        if(old!=connected)Save();
        var item=(ToolStripMenuItem)cliLogin.DropDownItems[id];item.Checked=signedIn==true;
        item.Text=Studio.Names[id]+" · "+(signedIn switch {true=>"로그인됨",false=>"로그인 필요",null=>"로그인 확인 불가"});
        item.ToolTipText=item.Checked?"클릭하면 다시 로그인합니다.":"클릭하면 공식 로그인 창을 엽니다.";
        if(signedIn==true && meter.Rows is not {Count:>0} && meter.Percent==null)meter=meter with{Unit="로그인됨 · 사용량 조회 불가"};
        cliReadings[id]=meter;
        DisplayAvailableReading(id);
    }
    private void DisplayAvailableReading(int id)
    {
        var cli=cliReadings[id];
        var web=webReadings[id];
        // Accounts can differ between sources. Display one reading at a time.
        var meter=HasUsage(cli)?cli: (webConnected&(1<<id))!=0?web ?? cli:cli ?? web;
        SetReading(id,meter ?? new Meter("—","계정 조회 대기","계정에 연결한 뒤 사용량을 확인하세요."));
    }
    private void SetReading(int id,Meter meter)
    {
        readings[id]=meter;DisplayReading(id,meter);UpdateSummary();SizeLayout();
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
        Studio.Type(g,"O R B I T",24,9,250,16,10,Studio.Accents[0],"Segoe UI Semibold");
        Studio.OrbitArt(g);
        using var titleFont=new Font("Georgia",28,GraphicsUnit.Pixel);using var titleInk=new SolidBrush(Studio.Ink);
        g.DrawString("Usage Atlas",titleFont,titleInk,new PointF(21,27));
        float footer=ClientSize.Height/(ClientSize.Width/476f)-42;
        using var dot=new SolidBrush(auto.Checked?Studio.Accents[0]:Studio.Muted);g.FillEllipse(dot,25,footer+12,6,6);
        Studio.Type(g,schedules.Concat(webSchedules).Any(schedule=>schedule.IsRefreshing)?"사용 기록 조회 중…":updated+(connect.Visible?"":auto.Checked?"   ·   자동":"   ·   수동"),37,footer,connect.Visible?133:242,28,12,Studio.Muted);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(!exitRequested && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}
        base.OnFormClosing(e);
        if(!e.Cancel)Save();
    }
    protected override void Dispose(bool disposing){if(disposing){foreach(var session in webSessions)session?.Dispose();claudeLiveWatcher.Dispose();strip.Dispose();timer.Dispose();tray?.Dispose();menu.Dispose();accounts.Dispose();tips.Dispose();}base.Dispose(disposing);if(disposing)summaryIcon?.Dispose();}
}
