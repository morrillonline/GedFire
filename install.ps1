# Installs GedFire for the current user from its GitHub release. Needs no .NET.
#
#   irm https://raw.githubusercontent.com/morrillonline/GedFire/main/install.ps1 | iex
#
# Run it again to update. Optional environment variables:
#   GEDFIRE_VERSION          a release to install, such as 4.2.13 (default: the latest)
#   GEDFIRE_INSTALL_DIR      where gedfire.exe goes (default: %LOCALAPPDATA%\Programs\GedFire)
#   GEDFIRE_NO_MODIFY_PATH   set to 1 to leave PATH alone

# Runs in a child scope so nothing leaks into the session that piped this script to iex.
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'

    $archive = 'GedFire-win-x64'
    $releases = 'https://github.com/morrillonline/GedFire/releases'

    function Get-DownloadUrl {
        $version = "$env:GEDFIRE_VERSION".Trim().TrimStart('v')
        if ($version) { return "$releases/download/v$version/$archive.zip" }
        return "$releases/latest/download/$archive.zip"
    }

    # A running gedfire, such as an MCP server, locks its file against deletion but not against a rename.
    function Remove-OrSetAside([string]$path) {
        if (-not (Test-Path -LiteralPath $path)) { return $false }
        try {
            Remove-Item -LiteralPath $path -Force
            return $false
        }
        catch {
            Rename-Item -LiteralPath $path -NewName "$(Split-Path -Leaf $path).$([Guid]::NewGuid().ToString('N')).old"
            return $true
        }
    }

    function Test-OnPath([string]$pathList, [string]$directory) {
        $wanted = $directory.TrimEnd('\')
        foreach ($entry in "$pathList".Split(';')) {
            if ([Environment]::ExpandEnvironmentVariables($entry).TrimEnd('\') -ieq $wanted) { return $true }
        }
        return $false
    }

    # The user's PATH is read and written unexpanded, so entries such as %USERPROFILE%\bin stay as they are.
    function Add-ToUserPath([string]$directory) {
        $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $true)
        try {
            $current = [string]$key.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            if (Test-OnPath $current $directory) { return $false }
            $entries = @($current.Split(';') | Where-Object { $_ }) + $directory
            $key.SetValue('Path', ($entries -join ';'), [Microsoft.Win32.RegistryValueKind]::ExpandString)
        }
        finally { $key.Dispose() }

        # Clearing a variable that does not exist changes nothing, but tells running programs the environment changed.
        [Environment]::SetEnvironmentVariable('GEDFIRE_PATH_CHANGED', $null, 'User')
        return $true
    }

    if (-not [Environment]::Is64BitOperatingSystem) {
        throw 'GedFire releases are built for 64-bit Windows.'
    }
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $installDir = if ($env:GEDFIRE_INSTALL_DIR) { $env:GEDFIRE_INSTALL_DIR } else { Join-Path $env:LOCALAPPDATA 'Programs\GedFire' }
    $installDir = [IO.Path]::GetFullPath($installDir)
    $target = Join-Path $installDir 'gedfire.exe'
    $work = Join-Path ([IO.Path]::GetTempPath()) "gedfire-install-$([Guid]::NewGuid().ToString('N'))"
    $url = Get-DownloadUrl

    try {
        New-Item -ItemType Directory -Force -Path $work, $installDir | Out-Null
        Write-Host "Downloading $url"
        try { Invoke-WebRequest -Uri $url -OutFile "$work\$archive.zip" -UseBasicParsing }
        catch { throw "Could not download $url. $($_.Exception.Message)" }

        Expand-Archive -LiteralPath "$work\$archive.zip" -DestinationPath $work
        $downloaded = Join-Path $work "$archive\GedFire.exe"
        if (-not (Test-Path -LiteralPath $downloaded)) { throw "The release archive holds no $archive\GedFire.exe." }

        Get-ChildItem -LiteralPath $installDir -Filter 'gedfire.exe.*.old' | Remove-Item -Force -ErrorAction SilentlyContinue
        $stillRunning = Remove-OrSetAside $target
        Move-Item -LiteralPath $downloaded -Destination $target
    }
    finally {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }

    $version = & $target --version
    if ($LASTEXITCODE -ne 0) { throw "gedfire was installed to $target but did not run." }
    Write-Host "Installed $version to $target"
    if ($stillRunning) {
        Write-Host 'A gedfire that is still running, such as an MCP server, keeps the previous version until it restarts.'
    }

    if ($env:GEDFIRE_NO_MODIFY_PATH -eq '1') {
        Write-Host "PATH was left alone. Run it as $target"
        return
    }
    if (Add-ToUserPath $installDir) { Write-Host "Added $installDir to your PATH." }
    if (-not (Test-OnPath $env:Path $installDir)) { $env:Path = "$env:Path;$installDir" }

    $first = Get-Command gedfire -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($first -and $first.Source -ine $target) {
        Write-Host "Note: another gedfire comes first on your PATH: $($first.Source)"
        Write-Host '      If it is the .NET tool, remove it with: dotnet tool uninstall --global gedfire'
    }
    else {
        Write-Host 'Run "gedfire help" to get started. Programs that were already open see it after they restart.'
    }
}
