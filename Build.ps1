param([switch]$Preview)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$options=@('/nologo','/optimize+','/platform:x64','/win32icon:app.ico','/win32manifest:app.manifest','/resource:Main.xaml,Main.xaml','/resource:app.png,app.png','/r:System.Xaml.dll',"/r:$framework\WPF\WindowsBase.dll","/r:$framework\WPF\PresentationCore.dll","/r:$framework\WPF\PresentationFramework.dll")
$files=@('Audio.cs','Engine.cs','Sessions.cs','Limiter.cs','Resampler.cs','Interop.cs','Interface.cs')
if ($Preview) {
 & "$framework\csc.exe" @options /target:exe /main:Preview /out:Preview.exe @files Preview.cs
} else {
 & "$framework\csc.exe" @options /target:winexe /main:Program /out:轻响.exe @files
}
if($LASTEXITCODE -ne 0){throw 'Compilation failed.'}
