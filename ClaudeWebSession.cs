using System.Globalization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Orbit;

/// <summary>
/// Reads Claude usage through a user-owned, isolated WebView2 profile. Authentication is
/// performed only in the window opened by <see cref="Connect"/>.
/// </summary>
internal sealed class ClaudeWebSession : IDisposable
{
    private const int MaximumResponseBytes = 1024 * 1024;
    private static readonly Uri UsagePage = new("https://claude.ai/settings/usage");
    private readonly string userDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OrbitWidget", "ClaudeWeb");
    private Form? host;
    private WebView2? browser;
    private Task<Meter>? activeRead;
    private TaskCompletionSource<Meter>? readCompletion;
    private Action? startRead;
    private DateTimeOffset? webRetryAt;
    private bool disposed;

    internal bool IsEnabled => File.Exists(Path.Combine(userDataFolder, "orbit-enabled"));
    internal bool IsLoginWindowOpen => host is { Visible: true, ShowInTaskbar: true };
    internal event Action? LoginFinished;

    public void Connect(IWin32Window owner)
    {
        ThrowIfDisposed();
        RequireUiThread();
        Directory.CreateDirectory(userDataFolder);
        File.WriteAllText(Path.Combine(userDataFolder,"orbit-enabled"),"1");
        EnsureBrowser(visible: true, owner);
        if (browser!.CoreWebView2 is not null && activeRead is null)
            browser.CoreWebView2.Navigate(UsagePage.AbsoluteUri);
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
            return Task.FromResult(Unavailable("Claude 웹 브라우저를 초기화할 수 없습니다."));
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
            Text = "Orbit · Claude 로그인",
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
                readCompletion?.TrySetResult(Unavailable("Claude 웹 브라우저를 초기화할 수 없습니다."));
                return;
            }
            browser.CoreWebView2.WebResourceResponseReceived += OnWebResourceResponseReceived;
            if (startRead is { } start)
                start();
            else if (IsLoginWindowOpen)
                browser.CoreWebView2.Navigate(UsagePage.AbsoluteUri);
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
                readCompletion?.TrySetResult(Unavailable("Claude 웹 브라우저를 초기화할 수 없습니다."));
            }
        }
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
            else if (!IsClaudeTopLevelOrigin(webView.CoreWebView2.Source) || new Uri(webView.CoreWebView2.Source).AbsolutePath.StartsWith("/login",StringComparison.OrdinalIgnoreCase))
                completion.TrySetResult(LoginRequired());
        }

        void StartNavigation()
        {
            webView.CoreWebView2.NavigationCompleted += NavigationCompleted;
            webView.CoreWebView2.Navigate(UsagePage.AbsoluteUri);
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
                completion.TrySetResult(navigationFailed ? Unavailable("Claude 사용량 페이지를 열 수 없습니다.") : Unavailable("Claude 사용량 응답 시간이 초과되었습니다."));
            if(webView.CoreWebView2 is { } core)core.NavigationCompleted -= NavigationCompleted;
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
        if (readCompletion is not { } completion || browser?.CoreWebView2 is null || !IsClaudeTopLevelOrigin(browser.CoreWebView2.Source) ||
            !IsUsageRequest(eventArgs.Request.Uri))
            return;

        try
        {
            var response = eventArgs.Response;
            if (response.StatusCode == 429)
            {
                var retryAt = ReadRetryAfter(response.Headers);
                if (retryAt is not null)
                {
                    webRetryAt = retryAt;
                    Complete(WebCooldown(retryAt.Value));
                }
                else
                    Complete(Unavailable("Claude 웹 사용량 조회가 요청 한도에 도달했습니다 (HTTP 429)."));
                return;
            }
            if (response.StatusCode is 401 or 403)
            {
                Complete(LoginRequired());
                return;
            }
            if (response.StatusCode != 200)
            {
                Complete(Unavailable($"Claude 웹 사용량 조회 실패 (HTTP {response.StatusCode})."));
                return;
            }
            if (TryContentLength(response.Headers) is > MaximumResponseBytes)
            {
                Complete(Unavailable("Claude 웹 사용량 응답이 허용 크기를 초과했습니다."));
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
                    Complete(Unavailable("Claude 웹 사용량 응답이 허용 크기를 초과했습니다."));
                    return;
                }
                await memory.WriteAsync(buffer.AsMemory(0, read));
                remaining -= read;
            }

            var meter = ClaudeAccountUsage.Parse(System.Text.Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length));
            Complete(meter is null?Unavailable("Claude 웹 사용량 응답을 해석할 수 없습니다."):meter with {SignedIn=true,Detail="Claude 웹 계정 사용량"});
        }
        catch
        {
            Complete(Unavailable("Claude 웹 사용량 응답을 읽을 수 없습니다."));
        }

        void Complete(Meter meter)
        {
            completion.TrySetResult(meter);
        }
    }

    private static bool IsUsageRequest(string requestUri) =>
        Uri.TryCreate(requestUri, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Equals("claude.ai", StringComparison.OrdinalIgnoreCase) &&
        uri.Segments.Length == 5 && uri.Segments[1] == "api/" && uri.Segments[2] == "organizations/" &&
        Guid.TryParse(uri.Segments[3].TrimEnd('/'), out _) && uri.Segments[4] == "usage";

    private static bool IsClaudeTopLevelOrigin(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Equals("claude.ai", StringComparison.OrdinalIgnoreCase) && uri.IsDefaultPort;

    private static int? TryContentLength(CoreWebView2HttpResponseHeaders headers) =>
        headers.Contains("Content-Length") && int.TryParse(headers.GetHeader("Content-Length"), NumberStyles.None, CultureInfo.InvariantCulture, out var length) && length >= 0 ? length : null;

    private static DateTimeOffset? ReadRetryAfter(CoreWebView2HttpResponseHeaders headers)
    {
        var value = headers.Contains("Retry-After")?headers.GetHeader("Retry-After"):"";
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0)
            return DateTimeOffset.UtcNow.AddSeconds(seconds);
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var retryAt) && retryAt > DateTimeOffset.UtcNow ? retryAt : null;
    }

    private static Meter LoginRequired() => new("—", "Claude 로그인 필요", "Claude 사용량을 보려면 Claude 로그인 창에서 계정에 로그인하세요.", SignedIn: false);
    private static Meter Unavailable(string detail) => new("—", "Claude 웹 사용량 조회 불가", detail);
    private static Meter WebCooldown(DateTimeOffset retryAt) => new("—", "Claude 웹 사용량 대기", $"Claude 웹 조회 요청 한도에 도달했습니다. 다음 조회 가능 시간: {retryAt.LocalDateTime:yyyy년 M월 d일 HH:mm:ss}.", RetryAt: retryAt);

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        if (browser?.CoreWebView2 is not null)
            browser.CoreWebView2.WebResourceResponseReceived -= OnWebResourceResponseReceived;
        host?.Close();
        browser?.Dispose();
        host?.Dispose();
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(ClaudeWebSession));
    }

    private static void RequireUiThread()
    {
        if (Application.MessageLoop && Application.OpenForms.Cast<Form>().FirstOrDefault()?.InvokeRequired == true)
            throw new InvalidOperationException("ClaudeWebSession must be used from the UI thread.");
    }
}
