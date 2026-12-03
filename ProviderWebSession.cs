using System.Globalization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Orbit;

/// <summary>
/// Reads usage through a user-owned, isolated WebView2 profile. Authentication is
/// performed only in the window opened by <see cref="Connect"/>.
/// </summary>
internal sealed class ProviderWebSession : IDisposable
{
    private const int MaximumResponseBytes = 1024 * 1024;
    private readonly int provider;
    private readonly string name;
    private readonly Uri usagePage;
    private readonly string userDataFolder;
    private Form? host;
    private WebView2? browser;
    private Task<Meter>? activeRead;
    private TaskCompletionSource<Meter>? readCompletion;
    private Action? startRead;
    private DateTimeOffset? webRetryAt;
    private bool disposed;
    private bool googleNoticeShown;

    internal ProviderWebSession(int provider, string? profileFolder = null)
    {
        this.provider = provider;
        (name, usagePage) = provider switch
        {
            0 => ("Codex", new Uri("https://chatgpt.com/codex/settings/usage")),
            1 => ("Claude", new Uri("https://claude.ai/settings/usage")),
            _ => throw new ArgumentOutOfRangeException(nameof(provider))
        };
        userDataFolder = profileFolder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OrbitWidget", name + "Web");
    }

    internal bool IsEnabled => File.Exists(Path.Combine(userDataFolder, "orbit-enabled"));
    internal bool IsLoginWindowOpen => host is { Visible: true, ShowInTaskbar: true };
    internal event Action? LoginFinished;

    public void Connect(IWin32Window owner)
    {
        ThrowIfDisposed();
        RequireUiThread();
        googleNoticeShown = false;
        Directory.CreateDirectory(userDataFolder);
        File.WriteAllText(Path.Combine(userDataFolder,"orbit-enabled"),"1");
        EnsureBrowser(visible: true, owner);
        if (browser!.CoreWebView2 is not null && activeRead is null)
            browser.CoreWebView2.Navigate(usagePage.AbsoluteUri);
        host!.Show();
        host.Activate();
    }

    public Task<Meter> ReadAsync()
    {
        ThrowIfDisposed();
        RequireUiThread();
        if (!IsEnabled) return Task.FromResult(LoginRequired());
        if (webRetryAt is { } retryAt && retryAt > DateTimeOffset.UtcNow)
            return Task.FromResult(WebCooldown(retryAt));

        if (activeRead is not null)
            return activeRead;

        try
        {
            EnsureBrowser(visible: false, null);
        }
        catch
        {
            return Task.FromResult(InitializationFailed());
        }
        activeRead = ReadUsagePageAsync(browser!);
        return activeRead;
    }

    private void EnsureBrowser(bool visible, IWin32Window? owner)
    {
        if (browser is not null)
        {
            if (visible)
            {
                host!.Opacity = 1;
                host.ShowInTaskbar = true;
                if (owner is Form ownerForm) host.Owner = ownerForm;
                if (!host.Visible) host.Show();
                host.Activate();
            }
            return;
        }

        Directory.CreateDirectory(userDataFolder);
        host = new Form
        {
            Text = $"ORBIT · {name} 웹 로그인",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(1050, 760),
            MinimizeBox = true,
            ShowInTaskbar = visible
        };
        host.FormClosing += (_, eventArgs) =>
        {
            if (!disposed && eventArgs.CloseReason == CloseReason.UserClosing)
            {
                eventArgs.Cancel = true;
                FinishLogin();
            }
        };
        var finishLogin = new Button
        {
            Text = "로그인 완료 · 사용량 가져오기",
            Dock = DockStyle.Bottom,
            Height = 40
        };
        finishLogin.Click += (_, _) => FinishLogin();
        browser = new WebView2 { Dock = DockStyle.Fill };
        host.Controls.Add(browser);
        host.Controls.Add(finishLogin);
        if (visible)
            host.Show(owner);
        else
        {
            host.Opacity = 0;
            host.ShowInTaskbar = false;
            host.Show();
        }

        browser.CoreWebView2InitializationCompleted += (_, eventArgs) =>
        {
            if (!eventArgs.IsSuccess || browser is null)
            {
                readCompletion?.TrySetResult(InitializationFailed());
                return;
            }
            var core = browser.CoreWebView2;
            core.WebResourceResponseReceived += OnWebResourceResponseReceived;
            core.Settings.IsWebMessageEnabled = false;
            core.NavigationStarting += (_, args) =>
            {
                if (!AllowNavigation(args.Uri)) args.Cancel = true;
            };
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (AllowNavigation(args.Uri)) core.Navigate(args.Uri);
            };
            if (startRead is { } start)
                start();
            else if (IsLoginWindowOpen)
                core.Navigate(usagePage.AbsoluteUri);
        };
        _ = InitializeAsync();

        async Task InitializeAsync()
        {
            try
            {
                var environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
                await browser.EnsureCoreWebView2Async(environment);
            }
            catch
            {
                var failure = InitializationFailed();
                readCompletion?.TrySetResult(failure);
                if (IsLoginWindowOpen && !disposed)
                    MessageBox.Show(host, failure.Detail, $"ORBIT · {name}", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                ResetBrowser();
            }
        }
    }

    private bool AllowNavigation(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return false;
        if (!uri.Host.Equals("accounts.google.com", StringComparison.OrdinalIgnoreCase))
            return true;

        const string detail = "Google 계정 로그인은 이 창에서 사용할 수 없습니다. 이메일로 로그인하거나 CLI 로그인으로 연결하세요.";
        readCompletion?.TrySetResult(Unavailable(detail));
        if (IsLoginWindowOpen && !googleNoticeShown)
        {
            googleNoticeShown = true;
            // Leave the account selection page available for a different sign-in method.
            host!.BeginInvoke((Action)(() => MessageBox.Show(host, detail, "ORBIT · 웹 로그인",
                MessageBoxButtons.OK, MessageBoxIcon.Information)));
        }
        return false;
    }

    private void FinishLogin()
    {
        host!.Opacity = 0;
        host.ShowInTaskbar = false;
        host.Owner?.Activate();
        LoginFinished?.Invoke();
    }

    private Task<Meter> ReadUsagePageAsync(WebView2 webView)
    {
        var completion = readCompletion = new TaskCompletionSource<Meter>(TaskCreationOptions.RunContinuationsAsynchronously);
        var navigationFailed = false;

        void NavigationCompleted(object? _, CoreWebView2NavigationCompletedEventArgs eventArgs)
        {
            if (!eventArgs.IsSuccess)
                navigationFailed = true;
            else if (!IsUsageOrigin(webView.CoreWebView2.Source) ||
                     new Uri(webView.CoreWebView2.Source).AbsolutePath.StartsWith("/login",StringComparison.OrdinalIgnoreCase) ||
                     new Uri(webView.CoreWebView2.Source).AbsolutePath.StartsWith("/auth/login",StringComparison.OrdinalIgnoreCase))
                completion.TrySetResult(LoginRequired());
        }

        void StartNavigation()
        {
            webView.CoreWebView2.NavigationCompleted += NavigationCompleted;
            webView.CoreWebView2.Navigate(usagePage.AbsoluteUri);
        }

        startRead = StartNavigation;
        _ = CompleteAsync();
        if (webView.CoreWebView2 is not null)
            StartNavigation();
        return completion.Task;

        async Task CompleteAsync()
        {
            var winner = await Task.WhenAny(completion.Task, Task.Delay(TimeSpan.FromSeconds(15)));
            if (winner != completion.Task)
                completion.TrySetResult(Unavailable(navigationFailed ? $"{name} 사용량 페이지를 열 수 없습니다." :
                    $"{name} 사용량 응답 시간이 초과되었습니다."));
            if(!webView.IsDisposed && webView.CoreWebView2 is { } core)core.NavigationCompleted -= NavigationCompleted;
            try { await completion.Task; }
            finally
            {
                activeRead = null;
                if (ReferenceEquals(readCompletion, completion))
                    readCompletion = null;
                startRead = null;
            }
        }
    }

    private async void OnWebResourceResponseReceived(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs eventArgs)
    {
        if (readCompletion is not { Task.IsCompleted: false } completion || browser?.CoreWebView2 is null ||
            !IsUsageOrigin(browser.CoreWebView2.Source) || !IsUsageRequest(provider, eventArgs.Request.Uri))
            return;

        try
        {
            var response = eventArgs.Response;
            if (response.StatusCode == 429)
            {
                var retryAt = ReadRetryAfter(response.Headers) ?? DateTimeOffset.UtcNow.AddMinutes(5);
                webRetryAt = retryAt;
                Complete(WebCooldown(retryAt));
                return;
            }
            if (response.StatusCode == 401)
            {
                Complete(LoginRequired());
                return;
            }
            if (response.StatusCode != 200)
            {
                Complete(Unavailable($"{name} 웹 사용량 조회 실패 (HTTP {response.StatusCode})."));
                return;
            }
            if (TryContentLength(response.Headers) is > MaximumResponseBytes)
            {
                Complete(Unavailable($"{name} 웹 사용량 응답이 허용 크기를 초과했습니다."));
                return;
            }

            await using var content = await response.GetContentAsync();
            using var memory = new MemoryStream();
            var buffer = new byte[81920];
            var remaining = MaximumResponseBytes;
            while (true)
            {
                var read = await content.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining + 1)));
                if (read == 0)
                    break;
                if (read > remaining)
                {
                    Complete(Unavailable($"{name} 웹 사용량 응답이 허용 크기를 초과했습니다."));
                    return;
                }
                await memory.WriteAsync(buffer.AsMemory(0, read));
                remaining -= read;
            }

            var json = System.Text.Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
            var meter = provider == 0 ? CodexSource.ParseWeb(json) : ClaudeAccountUsage.Parse(json);
            Complete(meter is null ? Unavailable($"{name} 웹 사용량 응답을 해석할 수 없습니다.") :
                meter with { SignedIn = true, Detail = $"{name} 웹 계정 사용량" });
        }
        catch
        {
            Complete(Unavailable($"{name} 웹 사용량 응답을 읽을 수 없습니다."));
        }

        void Complete(Meter meter)
        {
            completion.TrySetResult(meter);
        }
    }

    internal static bool IsUsageRequest(int provider, string requestUri)
    {
        if (!Uri.TryCreate(requestUri, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort)
            return false;

        return provider switch
        {
            0 => uri.Host.Equals("chatgpt.com", StringComparison.OrdinalIgnoreCase) &&
                uri.AbsolutePath == "/backend-api/wham/usage",
            1 => uri.Host.Equals("claude.ai", StringComparison.OrdinalIgnoreCase) &&
                uri.Segments.Length == 5 && uri.Segments[1] == "api/" && uri.Segments[2] == "organizations/" &&
                Guid.TryParse(uri.Segments[3].TrimEnd('/'), out _) && uri.Segments[4] == "usage",
            _ => false
        };
    }

    private bool IsUsageOrigin(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Equals(usagePage.Host, StringComparison.OrdinalIgnoreCase) && uri.IsDefaultPort;

    private static int? TryContentLength(CoreWebView2HttpResponseHeaders headers) =>
        headers.Contains("Content-Length") && int.TryParse(headers.GetHeader("Content-Length"), NumberStyles.None, CultureInfo.InvariantCulture, out var length) && length >= 0 ? length : null;

    private static DateTimeOffset? ReadRetryAfter(CoreWebView2HttpResponseHeaders headers)
    {
        var value = headers.Contains("Retry-After")?headers.GetHeader("Retry-After"):"";
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0)
            return DateTimeOffset.UtcNow.AddSeconds(seconds);
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var retryAt) && retryAt > DateTimeOffset.UtcNow ? retryAt : null;
    }

    private Meter LoginRequired() => new("—", "웹 로그인 필요", $"{name} 웹 로그인 창에서 계정에 로그인하세요.", SignedIn: false);
    private Meter Unavailable(string detail) => new("—", "웹 사용량 조회 불가", detail);
    private Meter InitializationFailed() => Unavailable($"{name} 웹 브라우저를 초기화할 수 없습니다. 다른 ORBIT 창이 실행 중이면 종료한 뒤 다시 시도하세요.");
    private Meter WebCooldown(DateTimeOffset retryAt) => new("—", "웹 사용량 대기", $"{name} 웹 조회 요청 한도에 도달했습니다. 다음 조회 가능 시간: {retryAt.LocalDateTime:yyyy년 M월 d일 HH:mm:ss}.", RetryAt: retryAt);

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        readCompletion?.TrySetCanceled();
        ResetBrowser();
    }

    private void ResetBrowser()
    {
        if (browser?.CoreWebView2 is not null)
            browser.CoreWebView2.WebResourceResponseReceived -= OnWebResourceResponseReceived;
        browser?.Dispose();
        host?.Dispose();
        browser = null;
        host = null;
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(ProviderWebSession));
    }

    private static void RequireUiThread()
    {
        if (Application.MessageLoop && Application.OpenForms.Cast<Form>().FirstOrDefault()?.InvokeRequired == true)
            throw new InvalidOperationException("ProviderWebSession must be used from the UI thread.");
    }
}
