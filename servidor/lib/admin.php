<?php
declare(strict_types=1);

ini_set('display_errors', '0');
header('Content-Type: text/html; charset=UTF-8');
header('Cache-Control: no-store, private');
header("Content-Security-Policy: default-src 'none'; style-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'");
header('X-Content-Type-Options: nosniff');
header('X-Frame-Options: DENY');
header('Referrer-Policy: no-referrer');

function painel_erro(int $status, string $texto): void
{
    http_response_code($status);
    header('Content-Type: text/plain; charset=UTF-8');
    exit($texto);
}

function painel_ir(string $destino): void
{
    header('Location: ' . $destino, true, 303);
    exit;
}

function painel_html(string $texto): string
{
    return htmlspecialchars($texto, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8');
}

set_exception_handler(function (Throwable $erro): void {
    error_log('Vigia: falha no painel (' . get_class($erro) . ').');
    painel_erro(500, 'Não foi possível concluir a operação. Verifique o servidor e a pasta de dados.');
});

$https = in_array(strtolower($_SERVER['HTTPS'] ?? ''), ['1', 'on', 'true'], true);
$local = PHP_SAPI === 'cli-server' && in_array($_SERVER['REMOTE_ADDR'] ?? '', ['127.0.0.1', '::1'], true);
if (!$https && !$local) {
    painel_erro(403, 'Abra o painel usando HTTPS.');
}
require_once __DIR__ . '/senha.php';
$hashAdmin = vigia_hash_admin();
if (password_get_info($hashAdmin)['algoName'] === 'unknown') {
    painel_erro(503, 'O administrador ainda precisa configurar a senha do painel.');
}

session_name('VIGIAADMIN');
session_cache_limiter('');
$pasta = rtrim(str_replace('\\', '/', dirname($_SERVER['SCRIPT_NAME'])), '/') . '/';
session_set_cookie_params([
    'lifetime' => 0, 'path' => $pasta, 'secure' => $https,
    'httponly' => true, 'samesite' => 'Strict'
]);
if (!session_start(['use_strict_mode' => 1, 'use_only_cookies' => 1])) {
    painel_erro(503, 'Não foi possível iniciar a sessão.');
}
$marcaAdmin = hash('sha256', $hashAdmin);
if (isset($_SESSION['admin']) && (!hash_equals($marcaAdmin, $_SESSION['admin'])
        || (int) ($_SESSION['atividade'] ?? 0) < time() - 1800)) {
    $_SESSION = [];
}
$autenticado = isset($_SESSION['admin']);
if ($autenticado) {
    $_SESSION['atividade'] = time();
}

function painel_exigir_login(): void
{
    if (!isset($_SESSION['admin'])) {
        painel_ir('index.php');
    }
}

if (!isset($_SESSION['csrf'])) {
    $_SESSION['csrf'] = bin2hex(random_bytes(32));
}
$post = $_SERVER['REQUEST_METHOD'] === 'POST';
if ($post && (!is_string($_POST['csrf'] ?? null) || !hash_equals($_SESSION['csrf'], $_POST['csrf']))) {
    painel_erro(403, 'Sessão inválida ou expirada. Reabra o painel e tente novamente.');
}
if (!$post && $_SERVER['REQUEST_METHOD'] !== 'GET') {
    header('Allow: GET, POST');
    painel_erro(405, 'Método indisponível.');
}

function painel_csrf(): void
{
    echo '<input type="hidden" name="csrf" value="' . painel_html($_SESSION['csrf']) . '">';
}

function painel_chave(string $chave): void
{
    ?>
    <label class="segredo">Selecione para copiar
        <input readonly type="text" spellcheck="false" value="<?= painel_html($chave) ?>">
    </label>
    <?php
}

function painel_topo(string $titulo, bool $logado = true): void
{
    ?>
<!doctype html>
<html lang="pt-BR">
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <title><?= painel_html($titulo) ?> · Vigia PvP</title>
    <link rel="stylesheet" href="painel.css">
</head>
<body>
<header>
    <div class="limite barra">
        <a class="marca" href="chaves.php" aria-label="Vigia PvP, administração de chaves">
            <svg viewBox="0 0 48 48" width="42" height="42" aria-hidden="true" fill="none">
                <path d="M24 3 43 10V23Q42 37 24 45 6 37 5 23V10Z" fill="#143d3c" stroke="#5fe2c3" stroke-width="2"/>
                <path d="M11 13 24 19 37 13 34 25 24 35 14 25Z" fill="#5fe2c3"/>
                <path d="M14 18 23 22Q18 31 14 18M34 18 25 22Q30 31 34 18" fill="#0d1520"/>
                <path d="M21 27H27L24 32Z" fill="#0d1520"/>
            </svg>
            <div>Vigia PvP<small>Administração</small></div>
        </a>
        <?php if ($logado): ?>
        <form class="linha" action="index.php" method="post">
            <?php painel_csrf(); ?>
            <a href="falhas.php">Falhas</a>
            <a href="senha.php">Alterar senha</a>
            <button class="discreto" name="acao" value="sair">Sair</button>
        </form>
        <?php endif; ?>
    </div>
</header>
<main class="limite">
    <?php
}

function painel_fim(): void
{
    echo '</main></body></html>';
}
