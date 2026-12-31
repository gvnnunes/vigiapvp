<?php
declare(strict_types=1);

ini_set('display_errors', '0');
header('Content-Type: application/json; charset=utf-8');
header('Cache-Control: no-store');
header('X-Content-Type-Options: nosniff');

function resposta_falha(int $status, string $id = ''): void
{
    http_response_code($status);
    echo json_encode($status === 200 ? ['recebida' => true, 'id' => $id] : ['recebida' => false]);
    exit;
}

$https = in_array(strtolower($_SERVER['HTTPS'] ?? ''), ['1', 'on', 'true'], true);
$local = PHP_SAPI === 'cli-server' && in_array($_SERVER['REMOTE_ADDR'] ?? '', ['127.0.0.1', '::1'], true);
if (!$https && !$local) {
    resposta_falha(403);
}
if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST');
    resposta_falha(405);
}
$tipo = explode(';', $_SERVER['CONTENT_TYPE'] ?? '', 2)[0];
if (strtolower(trim($tipo)) !== 'application/json') {
    resposta_falha(415);
}
try {
    require_once dirname(__DIR__) . '/lib/falhas.php';
    $corpo = file_get_contents('php://input', false, null, 0, 16385);
    if ($corpo === false || strlen($corpo) > 16384) {
        resposta_falha(413);
    }
    $entrada = json_decode($corpo, false, 6, JSON_THROW_ON_ERROR);
    if (!is_object($entrada) || count(get_object_vars($entrada)) !== 2 ||
        !isset($entrada->chave, $entrada->falha) || !is_string($entrada->chave) || !is_object($entrada->falha)) {
        resposta_falha(400);
    }
    $status = vigia_receber_falha(vigia_db_falhas(), $entrada->chave, $entrada->falha);
    resposta_falha($status, $entrada->falha->id);
} catch (JsonException | InvalidArgumentException $erro) {
    resposta_falha(400);
} catch (Throwable $erro) {
    error_log('Vigia PvP - registro de falha indisponível (' . get_class($erro) . ')');
    resposta_falha(503);
}
