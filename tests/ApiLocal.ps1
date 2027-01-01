# Teste de integração para PowerShell 7. Usa uma cópia descartável da aplicação PHP.
param([string]$Php = 'php', [string[]]$PhpArgs = @(), [string]$ClienteTeste)
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('VigiaApi-' + [guid]::NewGuid().ToString('N'))
$app = Join-Path $root 'servidor'
$base = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\servidor')).Path
$null = [IO.Directory]::CreateDirectory($app)
$server = $null
$oldDb = $env:VIGIA_DB
try {
    foreach ($dir in 'bin','lib','public') {
        Copy-Item -LiteralPath (Join-Path $base $dir) -Destination $app -Recurse
    }
    $env:VIGIA_DB = Join-Path $app 'dados\teste.sqlite'
    $password = [guid]::NewGuid().ToString('N')
    $password | & $Php @PhpArgs (Join-Path $app 'bin\senha.php')
    if ($LASTEXITCODE) { throw 'Falha ao definir senha temporária.' }
    $unused = & $Php @PhpArgs (Join-Path $app 'bin\criar.php')
    if ($LASTEXITCODE -or $unused -notmatch '^VIGIA-') { throw 'Falha ao criar chave por CLI.' }
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    $listener.Start()
    $port = $listener.LocalEndpoint.Port
    $listener.Stop()
    $url = "http://127.0.0.1:$port"
    $server = Start-Process -FilePath $Php -ArgumentList ($PhpArgs + @('-S',"127.0.0.1:$port",'-t','public')) -PassThru -WindowStyle Hidden -WorkingDirectory $app -RedirectStandardError (Join-Path $root 'server.log')
    $session = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    function Request-VigiaPage([string]$Page, $Form=$null,[int]$Expected=200) {
        $p = @{Uri="$url/$Page"; WebSession=$session; SkipHttpErrorCheck=$true; NoProxy=$true; TimeoutSec=10}
        if ($null -ne $Form) { $p.Method='POST'; $p.Body=$Form }
        $r = Invoke-WebRequest @p
        if ($r.StatusCode -ne $Expected) { throw "$Page HTTP $($r.StatusCode), esperado $Expected." }
        return $r.Content
    }
    function Get-VigiaToken([string]$Page) {
        if ($Page -notmatch 'name="csrf" value="([a-f0-9]+)"') { throw 'Token CSRF não encontrado.' }
        return $Matches[1]
    }
    function Test-VigiaKey([string]$Key,[int]$Expected,[string[]]$Names=@()) {
        $json = @{chave=$Key;personagens=$Names} | ConvertTo-Json -Compress
        $r = Invoke-WebRequest -Method Post -Uri "$url/api.php" -NoProxy -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json)) -SkipHttpErrorCheck
        if ($r.StatusCode -ne $Expected -or ($r.Content | ConvertFrom-Json).valida -ne ($Expected -eq 200)) {
            throw "API HTTP $($r.StatusCode), esperado $Expected."
        }
    }
    Start-Sleep -Milliseconds 420
    $login = Request-VigiaPage 'chaves.php'
    if ($login -notmatch 'name="senha"') { throw 'Consulta liberada sem login.' }
    $token = Get-VigiaToken $login
    $null = Request-VigiaPage 'index.php' @{csrf=$token;senha='teste-incorreto'} 401
    $null = Request-VigiaPage 'index.php' @{csrf=$token;senha=$password}
    $token = Get-VigiaToken (Request-VigiaPage 'criar.php')
    $null = Request-VigiaPage 'criar.php' @{csrf='invalido'} 403
    $created = Request-VigiaPage 'criar.php' @{csrf=$token}
    if ($created -notmatch 'value="(VIGIA-(?:[A-F0-9]{8}-){3}[A-F0-9]{8})"') { throw 'Chave não gerada pelo painel.' }
    $key = $Matches[1]
    if ((Request-VigiaPage 'chaves.php').Contains($key)) { throw 'Chave nova já aparece em usadas.' }
    Test-VigiaKey 'VIGIA-00000000-00000000-00000000-00000000' 403
    Test-VigiaKey $key 400 @('nome inválido')
    if ($ClienteTeste) {
        $key | & $ClienteTeste --local "$url/api.php"
        if ($LASTEXITCODE) { throw 'Falha no cliente de teste C#.' }
        $failures=Request-VigiaPage 'falhas.php'
        if (!$failures.Contains('System.InvalidOperationException') -or !$failures.Contains('1 relatório ·') -or
            !$failures.Contains('Vigia.LicenseSessionTests') -or $failures.Contains($key) -or
            $failures.Contains('Mensagem privada de teste')) { throw 'Falha ao conferir o relatório recebido.' }
        Write-Output 'Cliente C#, API de falhas e painel com apenas um registro por evento OK.'
    } else { Test-VigiaKey $key 200 @('Águia','Segundo') }
    Test-VigiaKey $key 200 @('áGUIA','Terceiro')
    $list = Request-VigiaPage 'chaves.php'
    if (!$list.Contains('class="marca" href="chaves.php"') -or !$list.Contains('Horário de Brasília')) {
        throw 'A marca ou o fuso do painel estão incorretos.'
    }
    if ($list -notmatch '<dt>Último uso</dt><dd>([0-9/ :]+)</dd>') { throw 'Último uso não encontrado.' }
    $time = [datetime]::ParseExact($Matches[1],'dd/MM/yyyy HH:mm:ss',[Globalization.CultureInfo]::InvariantCulture)
    if ([math]::Abs(([datetime]::UtcNow.AddHours(-3)-$time).TotalSeconds) -gt 60) { throw 'Horário diferente de UTC-3.' }
    if (!$list.Contains($key) -or $list.Contains($unused) -or !$list.Contains('Segundo') -or !$list.Contains('Terceiro') -or
        ([regex]::Matches($list,'(?i)águia')).Count -ne 1) { throw 'Erro nos personagens vinculados ou no filtro de usadas.' }
    if (!(Request-VigiaPage 'chaves.php?filtro=todas').Contains($unused)) { throw 'Chave não usada ausente.' }
    if ($list -notmatch 'name="referencia" value="([a-f0-9]{64})"' -or !$list.Contains('Excluir definitivamente')) {
        throw 'Confirmação de exclusão ausente.'
    }
    $refChave = $Matches[1]
    $null = Request-VigiaPage 'chaves.php' @{csrf=$token;id=2;acao='revogar';referencia=$refChave}
    Test-VigiaKey $key 403 @('Ignorado')
    $null = Request-VigiaPage 'chaves.php' @{csrf=$token;id=2;acao='reativar';referencia=$refChave}
    Test-VigiaKey $key 200
    $listing = (& $Php @PhpArgs (Join-Path $app 'bin\listar.php')) -join ' '
    if ($LASTEXITCODE -or $listing -notmatch 'Segundo' -or $listing -match 'Ignorado') { throw 'Consulta por CLI incorreta.' }
    $next = [guid]::NewGuid().ToString('N').Substring(0,10)
    $short = $next.Substring(0,9)
    $null = Request-VigiaPage 'senha.php' @{csrf=$token;atual='incorreta';nova=$next;confirmacao=$next} 400
    $null = Request-VigiaPage 'senha.php' @{csrf=$token;atual=$password;nova=$short;confirmacao=$short} 400
    $changed = Request-VigiaPage 'senha.php' @{csrf=$token;atual=$password;nova=$next;confirmacao=$next}
    if ($changed -notmatch 'name="senha"') { throw 'Troca de senha deve exigir novo login.' }
    $token = Get-VigiaToken $changed
    $null = Request-VigiaPage 'index.php' @{csrf=$token;senha=$password} 401
    $logged = Request-VigiaPage 'index.php' @{csrf=$token;senha=$next}
    if (!$logged.Contains($key)) { throw 'A senha de 10 caracteres não funcionou.' }
    $token = Get-VigiaToken $logged
    Write-Output 'Brasília UTC-3, navegação, alteração de senha com 10 caracteres e invalidação da senha antiga OK.'
    $null = Request-VigiaPage 'chaves.php' @{csrf='incorreto';id=2;acao='excluir';referencia=$refChave} 403
    $null = Request-VigiaPage 'chaves.php' @{csrf=$token;id=2;acao='excluir'} 400
    $null = Request-VigiaPage 'chaves.php' @{csrf=$token;id=1;acao='excluir';referencia=$refChave} 404
    $null = Request-VigiaPage 'chaves.php?acao=excluir&id=2'
    Test-VigiaKey $key 200
    $delete = @{csrf=$token;id=2;acao='excluir';referencia=$refChave;filtro='todas'}
    $after = Request-VigiaPage 'chaves.php' $delete
    if ($after.Contains($key) -or !$after.Contains($unused) -or !$after.Contains('Chave #2 excluída.')) {
        throw 'Exclusão não preservou as demais chaves ou o filtro.'
    }
    Test-VigiaKey $key 403
    $replacement = & $Php @PhpArgs (Join-Path $app 'bin\criar.php')
    if ($LASTEXITCODE) { throw 'Falha ao recriar chave por CLI.' }
    $null = Request-VigiaPage 'chaves.php' $delete 404
    Test-VigiaKey $replacement 200
    Write-Output 'Exclusão com confirmação, CSRF, invalidação pela API e prevenção de envio antigo OK.'
    $null = Request-VigiaPage 'index.php' @{csrf=$token;acao='sair'}
    if ((Request-VigiaPage 'chaves.php').Contains($replacement)) { throw 'Consulta liberada após logout.' }
    if ((Request-VigiaPage 'falhas.php') -notmatch 'name="senha"') { throw 'Acesso às falhas após logout.' }
    Write-Output 'Login, CSRF, geração pelo painel e CLI, API, vínculos, filtros, revogação e reativação OK.'
} finally {
    $env:VIGIA_DB = $oldDb
    if ($server -and !$server.HasExited) { $server.Kill(); $server.WaitForExit() }
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($root)) -eq $temp -and
        [IO.Path]::GetFileName($root) -match '^VigiaApi-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
