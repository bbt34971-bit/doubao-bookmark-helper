# Build script for Doubao Bookmark Helper (no Visual Studio required)
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $here "DoubaoBookmarkTool.cs"
$out = Join-Path $here "豆包定位小助手.exe"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$base = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
if (!(Test-Path $csc)) {
    $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
    $base = "C:\Windows\Microsoft.NET\Framework\v4.0.30319"
}

& $csc /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ `
    /out:"$out" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll `
    /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    /r:"$base\WPF\UIAutomationClient.dll" `
    /r:"$base\WPF\UIAutomationTypes.dll" `
    /r:"$base\WPF\WindowsBase.dll" `
    $src

if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
Write-Host "Built successfully: $out" -ForegroundColor Green
