param([string]$Output = (Join-Path $PSScriptRoot 'align.exe'))
$ErrorActionPreference = 'Stop'
$appDirectory = $PSScriptRoot
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $appDirectory 'src') -Filter '*.cs' | ForEach-Object FullName)
if ($Output -eq (Join-Path $appDirectory 'align.exe') -and (Test-Path -LiteralPath $Output)) {
    $backupDir = Join-Path $appDirectory 'archive\work\builds'
    New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
    Copy-Item -LiteralPath $Output -Destination (Join-Path $backupDir ('align-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.exe'))
}
& $compilerPath /nologo /target:winexe /platform:x64 /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "/win32manifest:$appDirectory\src\align.manifest" "/win32icon:$appDirectory\align.ico" "/out:$Output" $sources
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
