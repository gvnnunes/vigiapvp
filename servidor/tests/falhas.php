<?php
declare(strict_types=1);

if (PHP_SAPI !== 'cli') {
    http_response_code(404);
    exit;
}
require_once dirname(__DIR__) . '/lib/falhas.php';

function conferir_falhas(bool $ok, string $caso): void
{
    if (!$ok) {
        throw new RuntimeException('Falha em ' . $caso);
    }
}

$pasta = sys_get_temp_dir() . '/vigia-falhas-' . bin2hex(random_bytes(12));
$arquivo = $pasta . '/teste.sqlite';
$codigo = 0;
try {
    putenv('VIGIA_DB=' . $arquivo);
    $db = vigia_db();
    $chave = vigia_criar($db);
    $nova = vigia_criar($db);
    $falha = (object) [
        'id' => bin2hex(random_bytes(16)), 'utc' => '2026-12-31T12:34:56Z',
        'versao' => '1.0.9', 'origem' => 'interface', 'tipo' => 'System.InvalidOperationException',
        'codigo' => '0x80131509', 'pilha' => ['Vigia.MainForm.<TickUi>b__1+0xA2', 'System.Windows.Forms.Timer.OnTick+0x1']
    ];
    conferir_falhas(vigia_validar($db, $chave, ['Lince']), 'ativar antes da migração');
    $antes = vigia_listar($db, false);
    $db = vigia_db_falhas();
    conferir_falhas(vigia_receber_falha($db, $nova, $falha) === 403 &&
        vigia_receber_falha($db, 'inexistente', $falha) === 403, 'recusar chaves não usadas ou inválidas');
    foreach ([
        ['id', '123'], ['utc', '2026-02-31T12:34:56Z'], ['utc', null], ['versao', '1.2'],
        ['origem', 'externa'], ['tipo', str_repeat('A', 129)], ['codigo', '1'], ['pilha', ['C:\\pasta\\arquivo']],
        ['pilha', [$chave]], ['pilha', [str_repeat('A', 161)]], ['pilha', array_fill(0, 13, 'X')],
        ['pilha', [true]], ['pilha', (object) []], ['mensagem', 'texto livre']
    ] as $erro) {
        $invalida = clone $falha;
        $invalida->{$erro[0]} = $erro[1];
        $recusada = false;
        try {
            vigia_receber_falha($db, $chave, $invalida);
        } catch (InvalidArgumentException $ex) {
            $recusada = true;
        }
        conferir_falhas($recusada, 'recusar ' . $erro[0]);
    }
    conferir_falhas((int) $db->query('SELECT COUNT(*) FROM falhas')->fetchColumn() === 0, 'sem gravações inválidas');
    conferir_falhas(vigia_receber_falha($db, $chave, $falha) === 200 &&
        vigia_receber_falha($db, $chave, $falha) === 200, 'receber e confirmar reenvio');
    $linhas = $db->query('SELECT * FROM falhas')->fetchAll();
    conferir_falhas(count($linhas) === 1 && $linhas[0]['ocorreu_em'] === '2026-12-31 12:34:56' &&
        $linhas[0]['pilha'] === implode("\n", $falha->pilha) &&
        strpos(json_encode($linhas), $chave) === false, 'dados técnicos sem duplicar ou salvar a chave');
    conferir_falhas(vigia_listar($db, false) === $antes, 'preservar datas, chaves e personagens');
    $id = (int) $linhas[0]['chave_id'];
    vigia_alterar($db, $id, false);
    conferir_falhas(vigia_receber_falha($db, $chave, $falha) === 403, 'recusar reenvio após revogação');
    vigia_alterar($db, $id, true);
    $interrupcao = clone $falha;
    $interrupcao->origem = 'interrupcao';
    $interrupcao->tipo = 'EncerramentoInesperado';
    $interrupcao->codigo = '0x00000000';
    $interrupcao->pilha = [];
    $db->beginTransaction();
    for ($i = 1; $i <= 100; $i++) {
        $interrupcao->id = bin2hex(random_bytes(16));
        conferir_falhas(vigia_receber_falha($db, $chave, $interrupcao) === ($i < 100 ? 200 : 429), 'limite por chave');
    }
    conferir_falhas(vigia_receber_falha($db, $chave, $falha) === 200, 'confirmar duplicata mesmo no limite');
    $db->commit();
    conferir_falhas(vigia_validar($db, $nova) && vigia_receber_falha($db, $nova, $falha) === 200,
        'limites e identificadores independentes entre chaves');
    $db = vigia_db_falhas();
    conferir_falhas((int) $db->query('SELECT COUNT(*) FROM falhas')->fetchColumn() === 101, 'persistência no SQLite');
    $ref = hash('sha256', $chave);
    $db->exec("CREATE TRIGGER impedir BEFORE DELETE ON chaves BEGIN SELECT RAISE(ABORT, 'simulação'); END");
    $falhou = false;
    try {
        vigia_administrar($db, $id, $ref, 'excluir');
    } catch (PDOException $ex) {
        $falhou = true;
    }
    $db->exec('DROP TRIGGER impedir');
    conferir_falhas($falhou && !$db->inTransaction() &&
        (int) $db->query('SELECT COUNT(*) FROM falhas')->fetchColumn() === 101 &&
        vigia_listar($db)[1]['personagens'] === ['Lince'], 'desfazer exclusão incompleta');
    conferir_falhas(vigia_administrar($db, $id, $ref, 'excluir') &&
        !vigia_validar($db, $chave) && vigia_receber_falha($db, $chave, $falha) === 403 &&
        (int) $db->query('SELECT COUNT(*) FROM personagens')->fetchColumn() === 0 &&
        (int) $db->query('SELECT COUNT(*) FROM falhas')->fetchColumn() === 1 &&
        vigia_validar($db, $nova) && !$db->query('PRAGMA foreign_key_check')->fetch(),
        'apagar apenas vínculos e falhas da chave excluída');
    echo "Relatórios de falhas, autorização, limites e reenvio OK em PHP ", PHP_VERSION, PHP_EOL;
} catch (Throwable $erro) {
    fwrite(STDERR, $erro->getMessage() . PHP_EOL);
    $codigo = 1;
} finally {
    unset($erro, $ex, $db);
    if (is_file($arquivo)) {
        unlink($arquivo);
    }
    if (is_dir($pasta)) {
        rmdir($pasta);
    }
}
exit($codigo);
