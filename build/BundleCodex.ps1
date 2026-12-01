[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Destination
)

$ErrorActionPreference = 'Stop'

# Official OpenAI npm package: @openai/codex@0.172.0-win32-x64 (Apache-2.0).
# NOTICE is LICENSE from OpenAI's rust-v0.172.0 commit
# 3d86e43b075adeba2193ec5c22ac92f55afd82e6.
$version = '0.172.0-win32-x64'
$tarballUri = "https://registry.npmjs.org/@openai/codex/-/codex-$version.tgz"
$integrity = '48pULjlTwpBZ/TfbOnpnmloHaTQAYELbaiKHEX7qmrtLFIcnPigaNN3omyetPdAuvrRXrmNFRlKfvQme19ZmRA=='
$licenseSha512 = '1046F02790073E8C6B09DF2D3CCC338B8B3D90C2BE6EFDD1D4C59357C722CE52A6C02E9689C0FF080C2F4BD9831067A10A74795ECD794ABB0E7FD456B342C8D6'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$cache = Join-Path $root "obj\codex-$version"
$archive = Join-Path $cache 'codex.tgz'
$staging = Join-Path $cache 'extracted'
$archiveExecutable = 'package/vendor/x86_64-pc-windows-msvc/bin/codex.exe'
$executable = Join-Path $staging 'package\vendor\x86_64-pc-windows-msvc\bin\codex.exe'
$license = Join-Path $root 'NOTICE'

New-Item -ItemType Directory -Force -Path $cache | Out-Null

function Test-ArchiveIntegrity {
    if (-not (Test-Path -LiteralPath $archive -PathType Leaf)) { return $false }
    $sha512 = [Security.Cryptography.SHA512]::Create()
    try { $hash = $sha512.ComputeHash([IO.File]::ReadAllBytes($archive)) }
    finally { $sha512.Dispose() }
    return [Convert]::ToBase64String($hash) -ceq $integrity
}

if (-not (Test-ArchiveIntegrity)) {
    Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
    & curl.exe --fail --location --silent --show-error --connect-timeout 15 --max-time 180 --output $archive $tarballUri
    if ($LASTEXITCODE -ne 0) {
        Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
        throw 'Could not download the pinned Codex archive.'
    }
    if (-not (Test-ArchiveIntegrity)) {
        Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
        throw "Downloaded Codex archive did not match the pinned SHA512 integrity value."
    }
}

if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $staging | Out-Null
    & tar.exe -xzf $archive -C $staging $archiveExecutable
    if ($LASTEXITCODE -ne 0) { throw 'Could not extract the verified Codex archive.' }
}

if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) { throw 'The verified Codex package did not contain its Windows x64 executable.' }
if (-not (Test-Path -LiteralPath $license -PathType Leaf)) { throw 'The pinned upstream Codex Apache-2.0 license is missing.' }
if ((Get-FileHash -LiteralPath $license -Algorithm SHA512).Hash -cne $licenseSha512) { throw 'The pinned upstream Codex Apache-2.0 license did not match its SHA512.' }

Remove-Item -LiteralPath $Destination -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
Copy-Item -LiteralPath $executable -Destination (Join-Path $Destination 'codex.exe')
Copy-Item -LiteralPath $license -Destination (Join-Path $Destination 'LICENSE')
