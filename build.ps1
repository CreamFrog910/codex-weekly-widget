param([switch]$Test, [switch]$Live, [switch]$WindowTest)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$csc='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$common=@('/nologo','/noconfig','/nostdlib+','/optimize+','/debug-','/codepage:65001','/langversion:latest','/platform:x64','/utf8output','/deterministic+','/warnaserror+')
foreach($name in @('mscorlib','System','System.Core','System.Web.Extensions','System.Drawing','System.Windows.Forms')){
  $common+="/reference:$fx\$name.dll"
}
foreach($file in @('Panel','Full','Bar','Percent','Duration','Unavailable')){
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
if(-not ($Test -or $Live -or $WindowTest)){
    Invoke-WidgetCompilation -Entry Program -OutputFile 'CodexWeeklyWidget.exe' -Type 'winexe'
    Write-Output 'Built CodexWeeklyWidget.exe'
}
if($Test -or $Live -or $WindowTest){
    $temp=Join-Path ([System.IO.Path]::GetTempPath()) ('CodexWeeklyWidget-Tests-'+[Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temp | Out-Null
    try {
        foreach($suite in @('Tests','ReadLive','WindowTest')){
            if(($suite -eq 'Tests' -and $Test) -or ($suite -eq 'ReadLive' -and $Live) -or ($suite -eq 'WindowTest' -and $WindowTest)){
                $bin=Join-Path $temp "$suite.exe"
                Invoke-WidgetCompilation -Entry $suite -OutputFile $bin -Type 'exe' -ExtraSources @("tests\$suite.cs")
                & $bin
                if($LASTEXITCODE -ne 0){ throw "$suite failed" }
            }
        }
    } finally {
        foreach($file in @('Tests.exe','ReadLive.exe','WindowTest.exe')){
            $target=Join-Path $temp $file
            if(Test-Path -LiteralPath $target -PathType Leaf){ Remove-Item -LiteralPath $target }
        }
        [System.IO.Directory]::Delete($temp,$false)
    }
}
} finally { Pop-Location }
