# Builds dist\StudyTracker.exe with the C# compiler that ships with Windows. Nothing to install.
# Run: powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$version = '1.0.4443.33'
$src = Join-Path $PSScriptRoot 'src'
$lib = Join-Path $PSScriptRoot 'lib'
$dist = Join-Path $PSScriptRoot 'dist'

# WebView2 SDK (Microsoft, from nuget.org), downloaded once
if (-not (Test-Path "$lib\WebView2Loader.dll")) {
    [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
    New-Item -ItemType Directory -Force $lib | Out-Null
    Invoke-WebRequest "https://www.nuget.org/api/v2/package/Microsoft.Web.WebView2/$version" -OutFile "$lib\sdk.zip" -UseBasicParsing
    Expand-Archive "$lib\sdk.zip" "$lib\sdk" -Force
    Copy-Item "$lib\sdk\lib\net462\Microsoft.Web.WebView2.Core.dll", "$lib\sdk\lib\net462\Microsoft.Web.WebView2.WinForms.dll", "$lib\sdk\runtimes\win-x64\native\WebView2Loader.dll" $lib
    Remove-Item -Recurse -Force "$lib\sdk", "$lib\sdk.zip"
}

New-Item -ItemType Directory -Force $dist | Out-Null
$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
    "/out:$dist\StudyTracker.exe", "/win32icon:$src\icon.ico", "/win32manifest:$src\app.manifest",
    "/reference:$lib\Microsoft.Web.WebView2.Core.dll", "/reference:$lib\Microsoft.Web.WebView2.WinForms.dll",
    "/resource:$lib\Microsoft.Web.WebView2.Core.dll,Microsoft.Web.WebView2.Core.dll",
    "/resource:$lib\Microsoft.Web.WebView2.WinForms.dll,Microsoft.Web.WebView2.WinForms.dll",
    "/resource:$lib\WebView2Loader.dll,WebView2Loader.dll",
    "/resource:$src\index.html,index.html"
)
Get-ChildItem "$src\fonts\*.woff2" | ForEach-Object { $cscArgs += "/resource:$($_.FullName),fonts/$($_.Name)" }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" $cscArgs "$src\App.cs"
if ($LASTEXITCODE) { throw 'Build failed' }
Get-Item "$dist\StudyTracker.exe"
