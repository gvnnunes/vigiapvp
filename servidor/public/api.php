<?php
declare(strict_types=1);

ini_set('display_errors', '0');
header('Content-Type: application/json; charset=utf-8');
header('Cache-Control: no-store');
header('X-Content-Type-Options: nosniff');

function vigia_resposta(int $status, string $erro = ''): void
{
    http_response_code($status);
    $resposta = ['valida' => $status === 200];
    if ($erro !== '') {
        $resposta['erro'] = $erro;
    }
    echo json_encode($resposta);
    exit;
}

$https = in_array(strtolower($_SERVER['HTTPS'] ?? ''), ['1', 'on', 'true'], true);
$local = PHP_SAPI === 'cli-server' && in_array($_SERVER['REMOTE_ADDR'] ?? '', ['127.0.0.1', '::1'], true);
if (!$https && !$local) {
    vigia_resposta(403, 'https_obrigatorio');
}
if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST');
    vigia_resposta(405, 'metodo_invalido');
}
$tipo = explode(';', $_SERVER['CONTENT_TYPE'] ?? '', 2)[0];
if (strtolower(trim($tipo)) !== 'application/json') {
    vigia_resposta(415, 'tipo_invalido');
}
try {
    require_once dirname(__DIR__) . '/lib/banco.php';
    $corpo = file_get_contents('php://input', false, null, 0, 32769);
    if ($corpo === false || strlen($corpo) > 32768) {
        vigia_resposta(413, 'requisicao_grande');
    }
    $entrada = json_decode($corpo, false, 8, JSON_THROW_ON_ERROR);
    if (!is_object($entrada) || !isset($entrada->chave) || !is_string($entrada->chave) ||
        (property_exists($entrada, 'personagens') && !is_array($entrada->personagens))) {
        vigia_resposta(400, 'dados_invalidos');
    }
    if (!vigia_validar(vigia_db(), $entrada->chave, $entrada->personagens ?? [])) {
        vigia_resposta(403, 'chave_invalida');
    }
    vigia_resposta(200);
} catch (JsonException | InvalidArgumentException $erro) {
    vigia_resposta(400, 'dados_invalidos');
} catch (Throwable $erro) {
    // Nunca enviar caminhos do servidor, detalhes de SQL ou credenciais ao cliente.
    error_log('Vigia PvP - falha na API (' . get_class($erro) . ')');
    vigia_resposta(503, 'indisponivel');
}
