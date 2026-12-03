using System.Text.Json;
using Orbit;

internal static class Checks
{
    static void Check(bool passed, string name)
    {
        if (!passed)
            throw new InvalidOperationException(name);
        Console.WriteLine("PASS " + name);
    }

    [STAThread]
    static void Main()
    {
        ScheduleChecks.Run();
        RetryChecks.Run();
        LiveChecks.Run();
        WebChecks.Run();
        string testKey=@"Software\OrbitTests-"+Guid.NewGuid().ToString("N");
        try{
            var path=Path.Combine(Path.GetTempPath(),"테스트 폴더","Orbit.exe");
            var startup=new WindowsStartup(path,testKey);
            startup.SetEnabled(true);
            using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(testKey,true)){
                Check(k?.GetValue("ORBIT") as string==$"\"{path}\"","startup registers quoted absolute path");
                k!.SetValue("Other","unchanged");
            }
            Check(new WindowsStartup(path,testKey).IsEnabled(),"startup registration survives reopening");
            startup.SetEnabled(false);
            using var read=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(testKey);
            Check(!startup.IsEnabled()&&Equals(read?.GetValue("Other"),"unchanged"),"disable removes only ORBIT startup entry");
        }finally{Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(testKey,false);}
        Check(QuotaRow.ResetNote(new DateTimeOffset(new DateTime(2027,3,8,7,5,0,DateTimeKind.Local)))=="재설정 03/08 07:05","reset date uses two digits and a literal slash");
        var claude = ClaudeAccountUsage.Parse("""
            {"five_hour":{"utilization":11,"resets_at":"2026-12-01T04:00:00Z"},"seven_day":{"utilization":42,"resets_at":"2026-12-06T04:00:00Z"},"limits":[{"kind":"weekly_scoped","group":"weekly","percent":67,"resets_at":"2026-12-06T04:00:00Z","scope":{"model":{"id":"fable","display_name":"Fable"}}},{"kind":"weekly_scoped","group":"weekly","percent":false,"scope":{"model":{"display_name":"Invalid"}}}]}
            """);
        Check(claude?.Rows is { Count: 3 } claudeRows &&
              claudeRows[2].Label.Contains("Fable") &&
              claudeRows.Select(row => row.Percent).SequenceEqual(new double?[] { 11, 42, 67 }),
            "parse Claude OAuth usage response");
        Check(ClaudeAccountUsage.Parse("{}") is null, "reject Claude response without authenticated usage");

        var agy = AgyReport.Parse("""
            {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[{"name":"Model","buckets":[{"name":"Daily","window":"daily","enabled":true,"remaining_fraction":0.75,"reset_time":"2026-12-01T04:00:00Z"},{"name":"Weekly","window":"weekly","enabled":true,"remaining_fraction":0.25,"reset_time":"2026-12-06T04:00:00Z"}]}]}}}
            """);
        Check(agy?.Percent == 75 && agy.Detail.Contains("주간"), "parse Antigravity usage response");
        Check(agy?.Rows?.Select(row => row.Percent).SequenceEqual(new double?[] { 25, 75 }) == true,
            "retain Antigravity quota windows");
        Check(AgyReport.Parse("[]") is null, "reject missing Antigravity CLI response");
        var reversed=agy! with {Rows=[new("Gemini · 주간 사용률",70,""),new("Claude/GPT · 주간 사용률",50,""),new("Gemini · 5시간 사용률",20,""),new("Claude/GPT · 5시간 사용률",10,"")]};
        foreach(bool remaining in new[]{false,true}){
            var windows=reversed.ForDisplay(remaining).Rows!;
            Check(windows[0].Label.Contains("Gemini · 5시간") && windows[1].Label.Contains("Gemini · 주간") && windows[2].Label.Contains("Claude/GPT · 5시간") && windows[3].Label.Contains("Claude/GPT · 주간"),"five-hour quota leads each model group");
        }

        using var codexDocument = JsonDocument.Parse("""
            {"rateLimitsByLimitId":{"codex":{"limitName":"Codex","primary":{"usedPercent":37,"windowDurationMins":300,"resetsAt":RESET},"secondary":{"usedPercent":62,"windowDurationMins":10080,"resetsAt":RESET}}}}
            """.Replace("RESET",DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var codex = CodexSource.Parse(codexDocument.RootElement);
        Check(codex.Percent == 37 && codex.Detail == "Codex ChatGPT 계정 실시간 사용량", "parse Codex account rate limits response");
        Check(codex.Rows?.Select(row => row.Percent).SequenceEqual(new double?[] { 37, 62 }) == true,
            "retain Codex primary and secondary windows");
        using var missingCodexDocument = JsonDocument.Parse("{}");
        Check(CodexSource.Parse(missingCodexDocument.RootElement).Percent is null,
            "report missing Codex CLI or account usage without login attempt");

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        foreach(var (left,expected) in new (double,Color?)[]{(21,null),(20,Color.Orange),(10.1,Color.Orange),(10,Color.OrangeRed),(5,Color.OrangeRed),(4.99,Color.Red),(0,Color.Red)})
            Check(Meter.Warning(left,true)==expected && Meter.Warning(100-left,false)==expected,$"quota warnings agree in both modes at {left}% remaining");
        Check(Meter.Warning(null,false)==null,"unknown usage has no threshold warning");
        int opened=0,refreshed=0;
        using(var strip=new UsageStrip(()=>opened++,()=>refreshed++)){
            ((ToolStripMenuItem)strip.ContextMenuStrip!.Items.Cast<ToolStripItem>().Single(i=>i.Text=="새로고침")).PerformClick();
            Check(refreshed==1 && opened==0,"strip refresh action does not open the dashboard");
            strip.UpdateMeters([(0,new Meter("50%","주간","",50))]);
            strip.ApplyStyle(new StripStyle(20,2,0xff00ff,0x102030));
            Check(strip.Region!=null&&!strip.Region.IsVisible(0,0)&&strip.Region.IsVisible(strip.Width/2,strip.Height/2),"rounded window clips physical corners");
            using(var pixels=new Bitmap(strip.Width,strip.Height)){
                strip.DrawToBitmap(pixels,strip.ClientRectangle);
                Check(Enumerable.Range(0,pixels.Height).Any(y=>pixels.GetPixel(pixels.Width/2,y).ToArgb()==Color.Magenta.ToArgb()),"custom outline color renders");
            }
            strip.ApplyStyle(new StripStyle(0,0));
            Check(strip.Region==null,"square mode clears rounded region");
            foreach(var screen in Screen.AllScreens){
                strip.SelectMonitor(screen.DeviceName);
                Check(screen.Bounds.Contains(strip.Bounds),$"strip placed on {screen.DeviceName} (primary={screen.Primary})");
            }
            strip.SelectMonitor("disconnected-device");
            Check(Screen.PrimaryScreen!.Bounds.Contains(strip.Bounds),"disconnected target falls back to primary");
        }
        using var profile= new TemporaryProfile();
        using var form = new Dashboard(profile.File);
        form.CreateControl();
        using var image = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
        var cards = form.Controls.OfType<Panel>().Single().Controls.OfType<MeterCard>().ToArray();
        var unknown=new Meter("—","조회 불가","네트워크 오류");
        form.ApplyReading(1,new Meter("42%","주간","계정",42),true);
        Check(form.Text.Contains("Claude")&&!form.Text.Contains("Codex")&&!form.Text.Contains("Antigravity"),"only connected Claude appears in summary");
        form.ApplyReading(1,new Meter("20%","주간","계정",20,[new("주간",20,""),new("Fable",75,""),new("미확인",null,"")]),true);
        form.SetViewMode(true);
        Check(cards[1].Data.Rows!.Select(r=>r.Percent).SequenceEqual(new double?[]{80,25,null}) && form.Text.Contains("25%"),"remaining rows preserve unknown and summarize most limited quota");
        using(var reopened=new Dashboard(profile.File)){reopened.ApplyReading(1,new Meter("100%","주간","계정",100),true);Check(reopened.Text.Contains("남은사용량")&&reopened.Text.EndsWith(" 0%"),"reopened dashboard remembers remaining mode");}
        form.SetViewMode(false);Check(cards[1].Data.Rows![0].Percent==20&&form.Text.Contains("75%"),"switch back to original usage without refetch");
        int singleHeight=form.Height;
        form.ApplyReading(0,unknown,null);
        Check(form.Height==singleHeight,"unconfirmed provider adds no dashboard space");
        form.ApplyReading(1,unknown,null);
        Check(form.Text.Contains("Claude")&&form.Text.Contains("—"),"temporary quota failure retains connected provider without stale usage");
        using(var restored=new Dashboard(profile.File)){restored.ApplyReading(1,unknown,null);Check(restored.Text.Contains("Claude"),"connection survives restart during outage");}
        form.ApplyReading(0,new Meter("8%","주간","계정",8),true);
        Check(form.Height>singleHeight&&form.Text.Contains("Codex"),"second connection adds a dashboard card");
        form.SetProviderVisible(0,false);
        Check(!form.Text.Contains("Codex")&&form.Text.Contains("Claude"),"hide Codex without disconnecting");
        using(var restored=new Dashboard(profile.File)){restored.ApplyReading(0,new Meter("11%","주간","계정",11),true);Check(!restored.Text.Contains("Codex"),"hidden provider stays hidden after restart and refresh");}
        form.SetProviderVisible(1,false);form.SetProviderVisible(2,false);
        Check(form.Text.Contains("표시할 서비스 없음"),"empty selection shows no services");
        form.SetProviderVisible(0,true);
        Check(form.Text.Contains("Codex")&&!form.Text.Contains("Claude"),"restore hidden connected provider without another login");
        form.ApplyReading(1,unknown,false);form.ApplyReading(0,unknown,false);
        Check(!form.Text.Contains("Claude")&&!form.Text.Contains("Codex"),"confirmed logout removes providers");

        form.SetProviderVisible(1,true);
        var webOnly=new Meter("28%","주간","Claude 웹 계정 사용량",28,[new("주간",28,"")],SignedIn:true);
        form.ApplyWebReading(1,webOnly);
        Check(form.Text.Contains("Claude") && cards[1].Data.Percent==28,"web login alone adds the Claude card");
        form.ApplyReading(1,unknown,false);
        Check(form.Text.Contains("Claude") && cards[1].Data.Percent==28,"missing Claude CLI login preserves web usage");
        form.ApplyWebReading(1,unknown);
        Check(form.Text.Contains("Claude") && cards[1].Data.Percent is null,"web outage preserves the card without stale usage");
        form.ApplyWebReading(1,unknown with { SignedIn=false });
        Check(!form.Text.Contains("Claude"),"confirmed web logout hides a web-only Claude card");
        form.ApplyReading(1,new Meter("42%","주간","Claude Code",42),true);
        form.ApplyWebReading(1,unknown with { SignedIn=false });
        Check(form.Text.Contains("Claude") && cards[1].Data.Percent==42,"web logout preserves local Claude Code usage");

        using var browserProfile = new TemporaryProfile();
        using var browserForm = new Dashboard(browserProfile.File);
        browserForm.ApplyReading(0,unknown,false);
        browserForm.ApplyWebReading(0,webOnly with {Detail="Codex 웹 계정 사용량"});
        Check(browserForm.Text.Contains("Codex") && browserForm.Text.Contains("28%"),"Codex appears with web login alone");
        browserForm.ApplyReading(0,new Meter("19%","사용률","CLI",19),true);
        Check(browserForm.Text.Contains("19%"),"Codex displays the available CLI usage");
        browserForm.ApplyReading(0,unknown,false);
        Check(browserForm.Text.Contains("28%"),"Codex falls back to web usage after CLI logout");
        browserForm.ApplyWebReading(0,unknown with {SignedIn=false});
        Check(!browserForm.Text.Contains("Codex"),"Codex hides when both sources disconnect");

        using var card = new MeterCard(2);
        card.UpdateData(agy!);
        foreach (var width in new[] { 428, 535, 642 })
        {
            card.Size = new Size(width, card.MeasureHeight(width));
            using var bitmap = new Bitmap(card.Width, card.Height);
            card.DrawToBitmap(bitmap, card.ClientRectangle);
            var rails = Enumerable.Range(0, card.Height).Where(y =>
            {
                var filled = bitmap.GetPixel(width / 7, y);
                var empty = bitmap.GetPixel(width * 9 / 10, y);
                return filled.B > 210 && empty.B < 100;
            }).ToList();
            Check(rails.Count > 1 && rails.Max() - rails.Min() > 30, $"both quota bars visible at width {width}");
            var reference=new Meter("100%","잔여율","",100,[new("주간",100,"재설정 시각 없음")]);
            card.UpdateData(reference);int oneLine=card.MeasureHeight(width);
            foreach(string period in new[]{"주간","5시간"}){
                card.UpdateData(reference with {Rows=[new($"Claude and GPT models · {period} 잔여율",100,"재설정 시각 없음")]});
                Check(card.MeasureHeight(width)==oneLine,$"{period} Antigravity label fits beside 100% at width {width}");
            }
            card.UpdateData(agy!);
        }

        var shortHeight = card.MeasureHeight(428);
        card.UpdateData(agy! with
        {
            Rows = [new QuotaRow(new string('한', 140), 25, new string('글', 200)), agy.Rows![1]]
        });
        Check(card.MeasureHeight(428) > shortHeight + 65, "long labels and reset notes wrap and grow card");
    }
    private sealed class TemporaryProfile : IDisposable{
        readonly DirectoryInfo dir=Directory.CreateTempSubdirectory("orbit-display-");
        internal string File=>Path.Combine(dir.FullName,"window.json");
        public void Dispose()=>dir.Delete(true);
    }
}
