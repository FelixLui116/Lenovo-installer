#requires -Version 5.1
<#
Run in a normal Windows PowerShell session. Only Lenovo's installer requests UAC.
Default: discover the package currently linked on Lenovo HF003321, prepare, install, open app.
If Lenovo denies automated page access, stop and request a manually copied official ZIP URL.
No execution policies, security controls, or certificate validation settings are changed.
#>
[CmdletBinding()]
param(
    [uri]$PackageUrl,
    [switch]$CheckOnly,
    [switch]$PrepareOnly,
    [switch]$CheckApp
)

$ErrorActionPreference = 'Stop'
$officialPage = 'https://support.lenovo.com/us/en/solutions/hf003321'

function Get-OfficialPackage {
    param([Parameter(Mandatory)][uri]$Url)
    if ($Url.Scheme -ne 'https' -or $Url.DnsSafeHost -ne 'download.lenovo.com' -or
        $Url.Port -ne 443 -or $Url.UserInfo -or $Url.Query -or $Url.Fragment) {
        throw 'Only a direct HTTPS ZIP URL on download.lenovo.com is accepted.'
    }
    $match = [regex]::Match($Url.AbsolutePath, '^/pccbbs/thinkvantage_en/metroapps/Vantage/(?<name>LenovoCommercialVantage_(?<version>\d+\.\d+\.\d+\.\d+)\.(?<stamp>\d{14}))\.zip$', 'IgnoreCase')
    if (-not $match.Success) { throw 'The URL is not a recognized Commercial Vantage enterprise package ZIP.' }
    [pscustomobject]@{
        Url = $Url.AbsoluteUri
        Name = $match.Groups['name'].Value
        Version = [version]$match.Groups['version'].Value
        Build = $match.Groups['stamp'].Value
    }
}

function Find-PagePackage {
    param([Parameter(Mandatory)][string]$Html)
    $decoded = [Net.WebUtility]::HtmlDecode($Html).Replace('\/', '/')
    $matches = [regex]::Matches($decoded, 'https://download\.lenovo\.com/pccbbs/thinkvantage_en/metroapps/Vantage/LenovoCommercialVantage_\d+\.\d+\.\d+\.\d+\.\d{14}\.zip', 'IgnoreCase')
    $candidates = @($matches | ForEach-Object { Get-OfficialPackage -Url ([uri]$_.Value) } |
        Sort-Object -Property @{Expression='Version';Descending=$true}, @{Expression='Build';Descending=$true})
    if ($candidates.Count -eq 0) { throw 'No official Commercial Vantage ZIP was found. The page may need a browser or its format may have changed. No older package will be selected automatically.' }
    $candidates[0]
}

function Get-DownloadsFolder {
    $folder = Get-ItemPropertyValue -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders' -Name '{374DE290-123F-4565-9164-39C4925E467B}'
    [IO.Path]::GetFullPath([Environment]::ExpandEnvironmentVariables($folder))
}

function Get-PackagePath {
    param([string]$Root, [string]$Relative)
    $prefix = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    $path = [IO.Path]::GetFullPath((Join-Path $prefix $Relative))
    if (-not $path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -or $Relative.Contains(':')) {
        throw 'Package path is outside its installation folder.'
    }
    $path
}

function Confirm-Package {
    param([Parameter(Mandatory)][string]$Folder)
    foreach ($file in @('VantageInstaller.exe','config.json','Lenovo.CertificateValidation.Native.dll')) {
        if (-not (Test-Path -LiteralPath (Get-PackagePath $Folder $file) -PathType Leaf)) { throw "Incomplete package: $file" }
    }
    $config = Get-Content -LiteralPath (Get-PackagePath $Folder 'config.json') -Raw | ConvertFrom-Json
    foreach ($key in @('bundle','license','suhelper')) {
        if (-not $config.$key -or -not (Test-Path -LiteralPath (Get-PackagePath $Folder $config.$key) -PathType Leaf)) { throw "Incomplete package: $key" }
    }
    foreach ($key in @('addins','system_data')) {
        if (-not $config.$key -or -not (Test-Path -LiteralPath (Get-PackagePath $Folder $config.$key) -PathType Container)) { throw "Incomplete package: $key" }
    }
    if (-not $config.dependencies) { throw 'Incomplete package: dependencies' }
    foreach ($dependency in $config.dependencies) {
        if (-not (Test-Path -LiteralPath (Get-PackagePath $Folder $dependency) -PathType Leaf)) { throw "Missing dependency: $dependency" }
    }
    $signature = Get-AuthenticodeSignature -LiteralPath (Get-PackagePath $Folder 'VantageInstaller.exe')
    if ($signature.Status -ne 'Valid' -or -not $signature.SignerCertificate -or
        $signature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false) -ne 'Lenovo') {
        throw 'The installer does not have a trusted Lenovo signature. Installation has stopped.'
    }
}

function Get-CommercialVantageAppId {
    $app = Get-StartApps | Where-Object { $_.AppID -like 'E046963F.LenovoSettingsforEnterprise_*!*' } | Select-Object -First 1
    if ($app) { return [string]$app.AppID }
    $package = Get-AppxPackage -Name 'E046963F.LenovoSettingsforEnterprise' | Select-Object -First 1
    if ($package) {
        $manifest = Get-AppxPackageManifest -Package $package.PackageFullName
        $application = @($manifest.Package.Applications.Application)[0]
        if ($application.Id) { return $package.PackageFamilyName + '!' + $application.Id }
    }
    return $null
}

function Open-CommercialVantage {
    for ($attempt = 0; $attempt -lt 15; $attempt++) {
        $appId = Get-CommercialVantageAppId
        if ($appId) {
            Start-Process -FilePath (Join-Path $env:WINDIR 'explorer.exe') -ArgumentList "shell:AppsFolder\$appId" | Out-Null
            Write-Host 'Commercial Vantage launch requested for the current user.'
            return
        }
        if ($attempt -lt 14) { Start-Sleep -Seconds 2 }
    }
    throw 'Commercial Vantage is not registered for the current user. Open it from Start after signing in again or restarting Windows.'
}

try {
    if ($CheckApp) {
        $appId = Get-CommercialVantageAppId
        if (-not $appId) { throw 'Commercial Vantage is not registered for the current user.' }
        Write-Output "App ID: $appId"
        Write-Output 'Check only. No installation or app launch was started.'
        return
    }
    if ($PackageUrl) {
        Write-Warning 'Using the official ZIP URL you supplied. Latest-version discovery has not been confirmed.'
        $package = Get-OfficialPackage -Url $PackageUrl
    } else {
        Write-Host "Checking Lenovo's official page: $officialPage"
        try {
            $page = Invoke-WebRequest -Uri $officialPage -UseBasicParsing -TimeoutSec 30
            if ($page.BaseResponse.ResponseUri -and $page.BaseResponse.ResponseUri.Host -ne 'support.lenovo.com') { throw 'The official page redirected to another host.' }
            $package = Find-PagePackage -Html ([string]$page.Content)
        } catch {
            throw "Unable to confirm the latest official package. No download or installation was started. Open $officialPage in a browser and copy its ZIP link. Then run this script with -PackageUrl '<official ZIP URL>'. Detail: $($_.Exception.Message)"
        }
    }
    $downloads = Get-DownloadsFolder
    $target = Get-PackagePath $downloads $package.Name
    Write-Host "Package version: $($package.Version); build: $($package.Build)"
    Write-Host "Source: $($package.Url)"
    Write-Host "Folder: $target"
    if ($CheckOnly) { Write-Output 'Check only. No download, installation or app launch was started.'; return }
    $ready = $false
    if (Test-Path -LiteralPath $target -PathType Container) {
        try { Confirm-Package -Folder $target; $ready = $true; Write-Host 'Reusing the complete package with a trusted Lenovo installer.' }
        catch { Write-Warning "Existing package requires preparation: $($_.Exception.Message)" }
    }
    if (-not $ready) {
        New-Item -ItemType Directory -Path $downloads -Force | Out-Null
        $zip = Get-PackagePath $downloads ($package.Name + '.zip')
        if (-not (Test-Path -LiteralPath $zip -PathType Leaf)) {
            $partial = Get-PackagePath $downloads ('.CV-' + [guid]::NewGuid().ToString('N') + '.partial')
            try {
                Write-Host 'Downloading the package directly from Lenovo...'
                Invoke-WebRequest -Uri $package.Url -OutFile $partial -UseBasicParsing -TimeoutSec 1800
                Move-Item -LiteralPath $partial -Destination $zip
            } finally { if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial -Force } }
        }
        $stage = Get-PackagePath $downloads ('.CV-' + [guid]::NewGuid().ToString('N').Substring(0,8))
        New-Item -ItemType Directory -Path $stage | Out-Null
        try {
            Write-Host 'Extracting the ZIP and checking the Lenovo installer signature...'
            Expand-Archive -LiteralPath $zip -DestinationPath $stage
            Confirm-Package -Folder $stage
            if (Test-Path -LiteralPath $target) {
                $backup = Get-PackagePath $downloads ($package.Name + '.backup-' + [guid]::NewGuid().ToString('N'))
                # Verify both absolute move paths remain inside Downloads before moving a directory.
                $target = Get-PackagePath $downloads $package.Name
                Move-Item -LiteralPath $target -Destination $backup
                try { Move-Item -LiteralPath $stage -Destination $target }
                catch { Move-Item -LiteralPath $backup -Destination $target; throw }
                Write-Host "Previous package preserved: $backup"
            } else { Move-Item -LiteralPath $stage -Destination $target }
        } finally {
            $safeStage = Get-PackagePath $downloads (Split-Path -Leaf $stage)
            if ($stage -eq $safeStage -and (Split-Path -Leaf $stage) -like '.CV-*' -and (Test-Path -LiteralPath $stage)) {
                Remove-Item -LiteralPath $safeStage -Recurse -Force
            }
        }
    }
    Confirm-Package -Folder $target
    if ($PrepareOnly) { Write-Output 'Package ready. No installation or app launch was started.'; return }
    Write-Host 'Accept the Windows administrator prompt to install Commercial Vantage.'
    $installer = Start-Process -FilePath (Get-PackagePath $target 'VantageInstaller.exe') -ArgumentList 'Install -Vantage' -WorkingDirectory $target -Verb RunAs -Wait -PassThru
    if ($installer.ExitCode -eq 0) {
        Write-Host 'Installation completed successfully. Opening Commercial Vantage...'
        try { Open-CommercialVantage }
        catch { Write-Warning "Installation completed, but the app could not be opened automatically: $($_.Exception.Message)" }
    } elseif ($installer.ExitCode -in @(3010,1641)) {
        Write-Warning "Installation completed; Windows restart required (code $($installer.ExitCode)). Open Commercial Vantage after restarting."
    } else { throw "Lenovo installer returned exit code $($installer.ExitCode). The app was not opened." }
} catch {
    Write-Error $_ -ErrorAction Continue
    exit 1
}
