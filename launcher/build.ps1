$ErrorActionPreference = 'Stop'
$projectDirectory = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$outputFile = Join-Path $projectDirectory 'dist\CommercialVantageSetup.exe'
$browserDirectory = Join-Path $PSScriptRoot 'webview2'
$browserArguments = @(
    "/reference:$browserDirectory\Microsoft.Web.WebView2.Core.dll",
    "/reference:$browserDirectory\Microsoft.Web.WebView2.WinForms.dll",
    "/resource:$browserDirectory\Microsoft.Web.WebView2.Core.dll,Microsoft.Web.WebView2.Core.dll",
    "/resource:$browserDirectory\Microsoft.Web.WebView2.WinForms.dll,Microsoft.Web.WebView2.WinForms.dll",
    "/resource:$browserDirectory\WebView2Loader.x64.dll,WebView2Loader.x64.dll",
    "/resource:$browserDirectory\WebView2Loader.x86.dll,WebView2Loader.x86.dll",
    "/resource:$browserDirectory\LICENSE.txt,WebView2-LICENSE.txt"
)
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 "/out:$outputFile" "/win32manifest:$PSScriptRoot\app.manifest" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:System.Web.Extensions.dll @browserArguments "$PSScriptRoot\Launcher.cs" "$PSScriptRoot\BrowserReader.cs"
if ($LASTEXITCODE -ne 0) { throw 'Launcher compilation failed.' }
Compress-Archive -LiteralPath $outputFile -DestinationPath (Join-Path $projectDirectory 'dist\Commercial_Vantage_EXE.zip') -Force
Get-FileHash -LiteralPath $outputFile -Algorithm SHA256 | Select-Object Hash,Path
