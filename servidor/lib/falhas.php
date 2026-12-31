<?php
declare(strict_types=1);

require_once __DIR__ . '/banco.php';

// O caminho normal de validação de licenças não depende da tabela de falhas.
function vigia_db_falhas(): PDO
{
    $db = vigia_db();
    $db->exec('CREATE TABLE IF NOT EXISTS falhas (
        id INTEGER PRIMARY KEY,
        chave_id INTEGER NOT NULL REFERENCES chaves(id),
        evento TEXT NOT NULL,
        ocorreu_em TEXT NOT NULL,
        recebida_em TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
        versao TEXT NOT NULL,
        origem TEXT NOT NULL,
        tipo TEXT NOT NULL,
        codigo TEXT NOT NULL,
        pilha TEXT NOT NULL,
        UNIQUE (chave_id, evento)
    )');
    $db->exec('CREATE INDEX IF NOT EXISTS falhas_por_chave_hora ON falhas (chave_id, recebida_em)');
    return $db;
}

function vigia_verificar_falha(stdClass $falha): string
{
    if (count(get_object_vars($falha)) !== 7 ||
        !isset($falha->id, $falha->utc, $falha->versao, $falha->origem, $falha->tipo, $falha->codigo, $falha->pilha) ||
        !is_string($falha->id) || !preg_match('/\A[a-f0-9]{32}\z/', $falha->id) ||
        !is_string($falha->utc) || !preg_match('/\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z\z/', $falha->utc) ||
        !is_string($falha->versao) || !preg_match('/\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z/', $falha->versao) ||
        !in_array($falha->origem, ['interface', 'processo', 'interrupcao'], true) ||
        !is_string($falha->tipo) || !preg_match('/\A[A-Za-z0-9._+]{1,128}\z/', $falha->tipo) ||
        !is_string($falha->codigo) || !preg_match('/\A0x[0-9A-Fa-f]{8}\z/', $falha->codigo) ||
        !is_array($falha->pilha) || count($falha->pilha) > 12) {
        throw new InvalidArgumentException('Relatório inválido.');
    }
    $formato = 'Y-m-d\TH:i:s\Z';
    $hora = DateTimeImmutable::createFromFormat($formato, $falha->utc, new DateTimeZone('UTC'));
    if (!$hora || $hora->format($formato) !== $falha->utc) {
        throw new InvalidArgumentException('Data de falha inválida.');
    }
    // Apenas símbolos e deslocamentos. Não aceitar a mensagem livre, nomes de arquivos ou chaves.
    foreach ($falha->pilha as $metodo) {
        if (!is_string($metodo) || !preg_match('/\A[A-Za-z0-9._+<>\x60-]{1,160}\z/', $metodo) ||
            preg_match('/VIGIA-[a-f0-9]{8}(?:-[a-f0-9]{8}){3}/i', $metodo)) {
            throw new InvalidArgumentException('Método inválido.');
        }
    }
    return $hora->format('Y-m-d H:i:s');
}

function vigia_receber_falha(PDO $db, string $chave, stdClass $falha): int
{
    $hora = vigia_verificar_falha($falha);
    $chave = strtoupper(trim($chave));
    if (!preg_match('/\AVIGIA-[A-F0-9]{8}(?:-[A-F0-9]{8}){3}\z/', $chave)) {
        return 403;
    }
    // A mesma instrução verifica a licença e grava o evento, sem ativar uma
    // chave nova nem alterar o último uso. Limite por hora de recebimento na VPS.
    $registrar = $db->prepare("INSERT OR IGNORE INTO falhas
        (chave_id, evento, ocorreu_em, versao, origem, tipo, codigo, pilha)
        SELECT c.id, ?, ?, ?, ?, ?, ?, ? FROM chaves c
        WHERE c.chave = ? AND c.ativa = 1 AND c.primeiro_uso IS NOT NULL
        AND (SELECT COUNT(*) FROM falhas f WHERE f.chave_id = c.id
            AND f.recebida_em >= datetime('now', '-1 hour')) < 100");
    $registrar->execute([$falha->id, $hora, $falha->versao, $falha->origem, $falha->tipo,
        $falha->codigo, implode("\n", $falha->pilha), $chave]);
    if ($registrar->rowCount() === 1) {
        return 200;
    }
    // Um reenvio após queda da conexão deve receber a confirmação original,
    // mesmo que essa chave já tenha atingido o limite nesta hora.
    $consulta = $db->prepare('SELECT f.id FROM chaves c
        LEFT JOIN falhas f ON f.chave_id = c.id AND f.evento = ?
        WHERE c.chave = ? AND c.ativa = 1 AND c.primeiro_uso IS NOT NULL');
    $consulta->execute([$falha->id, $chave]);
    $linha = $consulta->fetch();
    if (!$linha) {
        return 403;
    }
    return $linha['id'] === null ? 429 : 200;
}
