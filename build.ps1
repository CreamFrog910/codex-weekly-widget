param([switch]$Test, [switch]$Live, [switch]$WindowTest, [switch]$BlackTest)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$csc='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$common=@('/nologo','/noconfig','/nostdlib+','/optimize+','/debug-','/codepage:65001','/langversion:latest','/platform:x64','/utf8output','/deterministic+','/warnaserror+')
foreach($name in @('mscorlib','System','System.Core','System.Web.Extensions','System.Drawing','System.Windows.Forms')){
  $common+="/reference:$fx\$name.dll"
}
foreach($file in @('Panel','Full','Bar','Percent','Duration','Unavailable','ResetBadge')){
  $common+="/resource:assets\$file.png,$file.png"
}
$common+='/win32manifest:app.manifest'
$common+='/win32icon:assets\Widget.ico'
$src=@(Get-ChildItem -LiteralPath 'src' -File -Filter '*.cs' | ForEach-Object { $_.FullName })
if(-not (Test-Path -LiteralPath $csc)){
    throw 'The installed VS 2022 Build Tools C# compiler was not found. Update the compiler path in build.ps1.'
}
function Invoke-WidgetCompilation {
    param([string]$Entry,[string]$OutputFile,[string]$Type,[string[]]$ExtraSources)
    & $csc @common "/target:$Type" "/main:CodexWeeklyWidget.$Entry" "/out:$OutputFile" @src @ExtraSources
    if($LASTEXITCODE -ne 0){ throw "Compilation failed for $Entry" }
}
$suites=@()
if($Test){ $suites+='Tests' }
if($Live){ $suites+='ReadLive' }
if($WindowTest){ $suites+='WindowTest' }
if($BlackTest){ $suites+='BlackWindow' }
if($suites.Count -eq 0){
    Invoke-WidgetCompilation -Entry Program -OutputFile 'CodexWeeklyWidget.Resets.exe' -Type 'winexe'
    Write-Output 'Built CodexWeeklyWidget.Resets.exe'
}
if($suites.Count -gt 0){
    $temp=Join-Path ([System.IO.Path]::GetTempPath()) ('CodexWeeklyWidget-Tests-'+[Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temp | Out-Null
    try {
        foreach($suite in $suites){
            $bin=Join-Path $temp "$suite.exe"
            Invoke-WidgetCompilation -Entry $suite -OutputFile $bin -Type 'exe' -ExtraSources @("tests\$suite.cs")
            if($suite -eq 'BlackWindow'){
                $dir=Join-Path $PSScriptRoot ('verification\'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
                New-Item -ItemType Directory -Path $dir | Out-Null
                & $bin $dir
                Write-Output "Comparison folder: $dir"
            } else {
                & $bin
            }
            if($LASTEXITCODE -ne 0){ throw "$suite failed" }
        }
    } finally {
        foreach($suite in $suites){
            $target=Join-Path $temp "$suite.exe"
            if(Test-Path -LiteralPath $target -PathType Leaf){ Remove-Item -LiteralPath $target }
        }
        [System.IO.Directory]::Delete($temp,$false)
    }
}
} finally { Pop-Location }
