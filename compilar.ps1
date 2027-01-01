param([switch]$Testes)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
$oldTemp=$env:TEMP
$oldTmp=$env:TMP
try {
    $env:TEMP=$env:TMP=Join-Path $PSScriptRoot 'laboratorio\tmp'
    [void][IO.Directory]::CreateDirectory($env:TEMP)
    [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'bin'))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    $common = @('/nologo','/codepage:65001','/optimize+','/platform:x86','/r:System.Runtime.Serialization.dll','/r:System.IO.Compression.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Microsoft.VisualBasic.dll','/resource:src\tabelas.tsv,tabelas.tsv')
    $resources = Get-ChildItem -LiteralPath .\src\arte -File | Sort-Object Name | ForEach-Object { "/resource:src\arte\$($_.Name),$($_.Name)" }
    if ($resources.Count -ne 119){throw 'Recursos incompletos'}
    $sources = (Get-ChildItem .\src\*.cs -File | Sort-Object Name).FullName
    if($Testes){
        & $compiler @common @resources '/target:exe' '/main:AdvanceText.Provas' '/out:laboratorio\Provas.exe' @sources 'laboratorio\Provas.cs'
        if($LASTEXITCODE -ne 0){throw 'Falha ao compilar as provas'}
    }else{
        & $compiler @common @resources '/target:winexe' '/win32icon:src\arte\app.ico' '/out:bin\Advance-Text.exe' @sources
        if($LASTEXITCODE -ne 0){throw 'Falha ao compilar o programa'}
        Get-FileHash -LiteralPath '.\bin\Advance-Text.exe' -Algorithm SHA256 | Format-List
        (Get-Item -LiteralPath '.\bin\Advance-Text.exe').VersionInfo.FileVersion
    }
}finally{
    Pop-Location
    $env:TEMP=$oldTemp
    $env:TMP=$oldTmp
}
