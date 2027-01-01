<?php
declare(strict_types=1);

if (PHP_SAPI !== 'cli') {
    http_response_code(404);
    exit;
}
require_once dirname(__DIR__) . '/lib/banco.php';

function conferir(bool $ok, string $caso): void
{
    if (!$ok) {
        throw new RuntimeException('Falha em ' . $caso);
    }
}

$pasta = sys_get_temp_dir() . '/vigia-banco-' . bin2hex(random_bytes(12));
$arquivo = $pasta . '/teste.sqlite';
$codigo = 0;
try {
    foreach (['relativo.sqlite', dirname(__DIR__) . '/public/teste-' . basename($pasta) . '.sqlite'] as $invalido) {
        putenv('VIGIA_DB=' . $invalido);
        $recusado = false;
        try {
            vigia_db();
        } catch (RuntimeException $ex) {
            $recusado = true;
        }
        conferir($recusado, 'recusar banco relativo ou público');
    }

    putenv('VIGIA_DB=' . $arquivo);
    $db = vigia_db();
    $primeira = vigia_criar($db);
    $segunda = vigia_criar($db);
    conferir($primeira !== $segunda && preg_match('/^VIGIA-[A-F0-9]{8}(-[A-F0-9]{8}){3}$/D', $primeira) === 1,
        'formato e geração');
    conferir(count(vigia_listar($db, false)) === 2 && !vigia_listar($db), 'criar sem registrar uso');
    conferir(!vigia_validar($db, 'inválida') && !vigia_validar($db, 'VIGIA-00000000-00000000-00000000-00000000'),
        'recusar chave malformada ou desconhecida');
    foreach ([['Aceito', 'Nome inválido'], ['X'], [str_repeat('A', 26)], ["Nome\n"], [false],
              [['Outro']], array_fill(0, 65, 'Outro')] as $nomes) {
        $recusado = false;
        try {
            vigia_validar($db, $primeira, $nomes);
        } catch (InvalidArgumentException $ex) {
            $recusado = true;
        }
        conferir($recusado && !vigia_listar($db), 'recusar envio inválido integralmente');
    }
    $db->exec("CREATE TRIGGER falhar BEFORE INSERT ON personagens
        WHEN NEW.nome = 'Falhar' BEGIN SELECT RAISE(ABORT, 'simulação'); END");
    $falhou = false;
    try {
        vigia_validar($db, $primeira, ['Primeiro', 'Falhar']);
    } catch (PDOException $ex) {
        $falhou = true;
    }
    $db->exec('DROP TRIGGER falhar');
    conferir($falhou && !vigia_listar($db) && !(int) $db->query('SELECT COUNT(*) FROM personagens')->fetchColumn(),
        'desfazer datas e nomes quando a transação falhar');

    conferir(vigia_validar($db, ' ' . strtolower($primeira) . ' '), 'uso inicial sem nomes');
    $linha = vigia_listar($db)[0];
    conferir($linha['chave'] === $primeira && $linha['ativa'] === true && $linha['primeiro_uso'] &&
        $linha['primeiro_uso'] === $linha['ultimo_uso'] && $linha['personagens'] === [], 'datas iniciais');
    $id = $linha['id'];
    $db->exec("UPDATE chaves SET primeiro_uso = '2020-01-01 00:00:00' WHERE primeiro_uso IS NOT NULL");
    conferir(vigia_validar($db, $primeira, ['Águia', 'Lobo-5', 'áGUIA']), 'vincular com acentos');
    conferir(vigia_validar($db, $primeira, ['Raposa_1', 'LOBO-5']), 'adicionar sem duplicar');
    $antes = vigia_listar($db)[0];
    conferir($antes['personagens'] === ['Lobo-5', 'Raposa_1', 'Águia'], 'manter grafia e vínculos');
    conferir($antes['primeiro_uso'] === '2020-01-01 00:00:00' && $antes['ultimo_uso'] > $antes['primeiro_uso'],
        'preservar data de primeiro uso');
    conferir(!vigia_alterar($db, -1, false) && vigia_alterar($db, $id, false), 'revogar chave');
    $antes['ativa'] = false;
    conferir(!vigia_validar($db, $primeira, ['Recusado']) && vigia_listar($db)[0] === $antes,
        'revogada não altera histórico');
    conferir(vigia_alterar($db, $id, true) && vigia_validar($db, $primeira), 'reativar chave');
    $db->prepare('UPDATE chaves SET criada_em = ? WHERE chave = ?')
        ->execute(['2001-01-01 00:00:00', $segunda]);
    $antiga = vigia_listar($db, false)[0];
    conferir($antiga['ativa'] && $antiga['primeiro_uso'] === null && $antiga['ultimo_uso'] === null,
        'chave antiga ainda não utilizada');
    conferir(vigia_validar($db, $segunda, ['Águia']), 'primeiro uso de chave antiga sem expiração');
    $db = vigia_db();
    $linhas = vigia_listar($db);
    conferir(count($linhas) === 2 && $linhas[0]['chave'] === $segunda &&
        $linhas[0]['criada_em'] === $antiga['criada_em'] && $linhas[0]['primeiro_uso'] > $antiga['criada_em'] &&
        $linhas[0]['personagens'] === ['Águia'] && $linhas[1]['personagens'] === $antes['personagens'],
        'reabrir SQLite e listar vínculos independentes');
    $segundaId = $linhas[0]['id'];
    $ref = hash('sha256', $segunda);
    conferir(!vigia_administrar($db, $id, $ref, 'excluir') && vigia_listar($db) === $linhas,
        'recusar confirmação de outra chave');
    conferir(vigia_administrar($db, $segundaId, $ref, 'revogar') &&
        vigia_administrar($db, $segundaId, $ref, 'excluir') &&
        !vigia_validar($db, $segunda, ['Outro']) && vigia_listar($db, false) === [$linhas[1]],
        'apagar chave revogada em banco sem tabela de falhas e preservar os demais vínculos');
    conferir(!vigia_administrar($db, $segundaId, $ref, 'excluir'), 'recusar exclusão repetida');
    $nova = vigia_criar($db);
    $novaId = vigia_listar($db, false)[0]['id'];
    foreach (['excluir', 'revogar', 'reativar'] as $acao) {
        conferir(!vigia_administrar($db, $novaId, $ref, $acao), 'ignorar formulário antigo de ' . $acao);
    }
    conferir(vigia_administrar($db, $novaId, hash('sha256', $nova), 'excluir') &&
        !vigia_validar($db, $nova) && vigia_listar($db, false) === [$linhas[1]],
        'apagar chave ainda sem uso');
    echo "Banco de chaves SQLite OK em PHP ", PHP_VERSION, PHP_EOL;
} catch (Throwable $erro) {
    fwrite(STDERR, $erro->getMessage() . PHP_EOL);
    $codigo = 1;
} finally {
    // Exceções podem manter uma referência à conexão no rastreamento da pilha.
    unset($ex, $erro, $db);
    if (is_file($arquivo)) {
        unlink($arquivo);
    }
    if (is_dir($pasta)) {
        rmdir($pasta);
    }
}
exit($codigo);
