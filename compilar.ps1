param([switch]$Testes,[switch]$Preparar)
$ErrorActionPreference = "Stop"
$app=if ($Preparar) { Join-Path $PSScriptRoot 'VigiaPvP-atualizado.exe' } else { Join-Path $PSScriptRoot 'VigiaPvP.exe' }
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$ref = @('System.Drawing','System.Windows.Forms','System.Runtime','System.Runtime.WindowsRuntime',
    'System.Net.Http','System.Security','System.Web.Extensions') |
    ForEach-Object { "/r:$fx\$_.dll" }
$ref += @('Media','Graphics','Storage','Foundation','Globalization') |
    ForEach-Object { "/r:$env:WINDIR\System32\WinMetadata\Windows.$_.winmd" }
$ref += @('UIAutomationClient','UIAutomationTypes','WindowsBase') |
    ForEach-Object { "/r:$fx\WPF\$_.dll" }
# Os caminhos de /resource sao relativos ao projeto. O csc trata a virgula como separador.
$flags = @('/nologo','/langversion:5','/codepage:65001','/optimize+','/platform:x64',
    '/resource:NOTAS.md,Vigia.NOTAS.md',
    '/resource:assets\fonts\PlusJakartaSans-ExtraBold.ttf,Vigia.digits.ttf',
    '/resource:assets\fonts\OFL-PlusJakartaSans.txt,Vigia.OFL-PlusJakartaSans.txt',
    '/resource:assets\vigia.ico,Vigia.vigia.ico',
    '/resource:assets\ligado.ico,Vigia.ligado.ico',
    '/resource:assets\desligado.ico,Vigia.desligado.ico',
    '/resource:assets\aguardando.ico,Vigia.aguardando.ico',
    '/resource:assets\hud.png,hud.png','/resource:assets\panel.png,panel.png',
    '/resource:assets\combat.png,combat.png')
$source = (Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs').FullName
Push-Location -LiteralPath $PSScriptRoot
try {
    & "$fx\csc.exe" @ref @flags /target:winexe '/win32icon:assets\vigia.ico' "/out:$app" @source
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar." }
    Write-Output "Pronto: $app"
    if ($Testes) {
        $dest = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ("VigiaTests-" + [Guid]::NewGuid().ToString("N")))
        foreach ($test in (Get-ChildItem -LiteralPath "$PSScriptRoot\tests" -Filter '*Tests.cs')) {
            $name=$test.BaseName
            $main=if ($name -eq 'OcrTests' -or $name -eq 'CounterTests') { $name } else { "Vigia.$name" }
            $exe=Join-Path $dest.FullName "$name.exe"
            & "$fx\csc.exe" @ref @flags /target:exe "/main:$main" "/out:$exe" @source $test.FullName
            if ($LASTEXITCODE -ne 0) { throw "Compilacao de $name falhou." }
            & $exe "$PSScriptRoot\assets\panel.png" $app
            if ($LASTEXITCODE -ne 0) { throw "Falha em $name." }
        }
    }
} finally { Pop-Location }
