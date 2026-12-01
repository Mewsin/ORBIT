[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$OriginalCommandBase64
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

try {
    $originalCommand = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($OriginalCommandBase64))
}
catch {
    throw 'Orbit Claude status wrapper received an invalid preserved command.'
}

# Statusline input is forwarded unchanged; Orbit only inspects the documented rate-limit fields below.
$stdin = [Console]::In.ReadToEnd()

try {
    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardInput = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $useBash = ($env:SHELL -match '(?i)(^|[\\/])bash(?:\.exe)?$') -or
        ($originalCommand -match '^\s*(?:bash|sh)\b')
    if ($useBash -and (Get-Command bash -ErrorAction SilentlyContinue)) {
        $startInfo.FileName = 'bash'
        # Quote one Windows process argument without interpreting the command itself.
        $quotedCommand = [regex]::Replace($originalCommand, '(\\*)"', '$1$1\"')
        $quotedCommand = [regex]::Replace($quotedCommand, '(\\+)$', '$1$1')
        $startInfo.Arguments = '-lc "' + $quotedCommand + '"'
    }
    else {
        $startInfo.FileName = $env:ComSpec
        if ([string]::IsNullOrWhiteSpace($startInfo.FileName)) { $startInfo.FileName = 'cmd.exe' }
        $startInfo.Arguments = '/d /s /c ' + $originalCommand
    }

    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $startInfo
    if ($process.Start()) {
        $process.StandardInput.Write($stdin)
        $process.StandardInput.Close()
        $stdout = $process.StandardOutput.ReadToEnd()
        $stderr = $process.StandardError.ReadToEnd()
        $process.WaitForExit()
        [Console]::Out.Write($stdout)
        if ($stderr.Length -gt 0) { [Console]::Error.Write($stderr) }
    }
}
catch {
    # Preserve statusline availability even when the old command cannot be started.
}

if ([string]::IsNullOrWhiteSpace($stdin)) { return }

try {
    $inputObject = $stdin | ConvertFrom-Json -ErrorAction Stop
    $limitsProperty = $inputObject.PSObject.Properties['rate_limits']
    if ($null -eq $limitsProperty) { return }
    $limits = $limitsProperty.Value
    if ($null -eq $limits) { return }

    function Get-SanitizedLimit($value) {
        if ($null -eq $value) { return $null }
        $percentProperty = $value.PSObject.Properties['used_percentage']
        if ($null -eq $percentProperty) { return $null }
        $percent = $percentProperty.Value
        $number = 0.0
        if (-not [double]::TryParse([string]$percent, [Globalization.NumberStyles]::Float,
                [Globalization.CultureInfo]::InvariantCulture, [ref]$number) -or
            [double]::IsNaN($number) -or [double]::IsInfinity($number) -or $number -lt 0 -or $number -gt 100) {
            return $null
        }
        $resetProperty = $value.PSObject.Properties['resets_at']
        if ($null -eq $resetProperty) { return $null }
        $reset = 0L
        if (-not [Int64]::TryParse([string]$resetProperty.Value, [Globalization.NumberStyles]::Integer,
                [Globalization.CultureInfo]::InvariantCulture, [ref]$reset) -or $reset -lt 0) {
            return $null
        }
        $result = [ordered]@{
            used_percentage = [Math]::Round($number, 2)
            resets_at = $reset
        }
        return [pscustomobject]$result
    }

    $fiveHourProperty = $limits.PSObject.Properties['five_hour']
    $sevenDayProperty = $limits.PSObject.Properties['seven_day']
    $fiveHour = if ($null -eq $fiveHourProperty) { $null } else { Get-SanitizedLimit $fiveHourProperty.Value }
    $sevenDay = if ($null -eq $sevenDayProperty) { $null } else { Get-SanitizedLimit $sevenDayProperty.Value }
    if ($null -eq $fiveHour -and $null -eq $sevenDay) { return }

    $directory = Join-Path $env:LOCALAPPDATA 'OrbitWidget'
    $path = Join-Path $directory 'claude-live.json'
    $current = $null
    if (Test-Path -LiteralPath $path) {
        try { $current = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -ErrorAction Stop } catch { }
    }
    $same = $null -ne $current
    $currentLimits = $null
    if ($null -ne $current) {
        $currentLimitsProperty = $current.PSObject.Properties['rate_limits']
        if ($null -ne $currentLimitsProperty) { $currentLimits = $currentLimitsProperty.Value }
    }
    foreach ($name in @('five_hour', 'seven_day')) {
        $next = if ($name -eq 'five_hour') { $fiveHour } else { $sevenDay }
        $previousProperty = if ($null -eq $currentLimits) { $null } else {
            $currentLimits.PSObject.Properties[$name]
        }
        $previous = if ($null -eq $previousProperty) { $null } else { $previousProperty.Value }
        if (($null -eq $next) -ne ($null -eq $previous) -or
            ($null -ne $next -and (($next.used_percentage -ne $previous.used_percentage) -or ($next.resets_at -ne $previous.resets_at)))) {
            $same = $false
        }
    }
    if ($same) { return }

    $rateLimits = [ordered]@{}
    if ($null -ne $fiveHour) { $rateLimits.five_hour = $fiveHour }
    if ($null -ne $sevenDay) { $rateLimits.seven_day = $sevenDay }
    $payload = [ordered]@{
        observedAt = [DateTimeOffset]::UtcNow.ToString('o')
        rate_limits = $rateLimits
    }
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $temporary = Join-Path $directory ('.claude-live-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    [IO.File]::WriteAllText($temporary, ($payload | ConvertTo-Json -Compress), [Text.UTF8Encoding]::new($false))
    if (Test-Path -LiteralPath $path) {
        $backup = $path + '.orbit-backup'
        [IO.File]::Replace($temporary, $path, $backup)
        Remove-Item -LiteralPath $backup -Force -ErrorAction Ignore
    }
    else {
        Move-Item -LiteralPath $temporary -Destination $path
    }
}
catch {
    # A malformed statusline payload must not change the existing live event.
}
