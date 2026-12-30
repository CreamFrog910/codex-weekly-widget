param([switch]$Test,[switch]$SettingsTest,[switch]$Visual,[switch]$LaunchTest,[switch]$Icon)
$ErrorActionPreference='Stop'
$old=@{}
foreach($key in 'TEMP','TMP','WIDGET_SETTINGS_PROOF','WIDGET_TEST_FRAME','WIDGET_FOLD_INPUT','WIDGET_TEST_PERIOD'){
  $old[$key]=[Environment]::GetEnvironmentVariable($key)
}
Push-Location -LiteralPath $PSScriptRoot
try {
$dir=Join-Path $PSScriptRoot 'tmp'
New-Item -ItemType Directory -Path $dir -Force | Out-Null
if($SettingsTest -or $Visual -or $LaunchTest){New-Item -ItemType Directory -Path proof -Force | Out-Null}
foreach($key in $old.Keys){[Environment]::SetEnvironmentVariable($key,$null)}
$env:TEMP=$dir
$env:TMP=$dir
$csc='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$common=@('/nologo','/noconfig','/nostdlib+','/optimize+','/debug-','/codepage:65001','/langversion:latest','/platform:x64','/utf8output','/deterministic+','/warnaserror+')
foreach($name in @('mscorlib','System','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Drawing','System.Windows.Forms')){
  $common+="/reference:$fx\$name.dll"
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
if($Icon){
    $tool=Join-Path $dir 'WidgetIcon.exe'
    $new=Join-Path $dir ('Multi-'+[guid]::NewGuid().ToString('N')+'.ico')
    & $csc /nologo /target:exe /optimize+ /r:System.Drawing.dll "/out:$tool" assets\WidgetIcon.cs
    if($LASTEXITCODE){throw 'Icon compiler failed'}
    & $tool $new
    if($LASTEXITCODE){throw 'Icon generation failed'}
    Copy-Item -LiteralPath $new -Destination assets\Widget.ico
}
$tasks=@()
if($Test){$tasks+='Tests'}
if($Visual){$tasks+='Visual'}
if($SettingsTest){$tasks+='SettingsTest'}
if($LaunchTest){$tasks+='LaunchTest'}
if(!$tasks.Count){
    Invoke-WidgetCompilation Program 'ToolboxUsageMulti.exe' winexe @()
    Write-Output 'Built ToolboxUsageMulti.exe'
}else{
    $common+='/define:WIDGET_OFFLINE_TEST'
    foreach($suite in $tasks){
        $extra=@("tests\$suite.cs")
        if($suite -eq 'Tests'){$extra+=@('tests\ProviderTests.cs','tests\GoogleTests.cs')}
        $bin=Join-Path $dir "$suite.exe"
        Invoke-WidgetCompilation $suite $bin exe $extra
        & $bin
        if($LASTEXITCODE -ne 0){throw "$suite failed"}
    }
}
}finally{
    foreach($key in $old.Keys){[Environment]::SetEnvironmentVariable($key,$old[$key])}
    Pop-Location
}




