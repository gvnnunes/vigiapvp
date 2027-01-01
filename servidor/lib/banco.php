<?php
declare(strict_types=1);

// Biblioteca compartilhada pela API, pelo painel e pelos comandos da VPS.
function vigia_db(): PDO
{
    $arquivo = getenv('VIGIA_DB');
    if ($arquivo === false || $arquivo === '') {
        $arquivo = dirname(__DIR__) . '/dados/vigia.sqlite';
    }
    $absoluto = DIRECTORY_SEPARATOR === '\\'
        ? preg_match('~^[A-Za-z]:[\\\\/]~', $arquivo)
        : $arquivo[0] === '/';
    if (!$absoluto) {
        throw new RuntimeException('VIGIA_DB precisa ser um caminho absoluto.');
    }

    $mascara = umask(0077);
    try {
        $diretorio = dirname($arquivo);
        if (!is_dir($diretorio) && !@mkdir($diretorio, 0700, true) && !is_dir($diretorio)) {
            throw new RuntimeException('Não foi possível criar a pasta do banco.');
        }
        $destino = realpath(file_exists($arquivo) ? $arquivo : $diretorio);
        if ($destino === false || is_link($arquivo)) {
            throw new RuntimeException('Caminho de banco inválido.');
        }
        $publicos = [dirname(__DIR__) . '/public'];
        if (PHP_SAPI !== 'cli' && !empty($_SERVER['DOCUMENT_ROOT'])) {
            $publicos[] = $_SERVER['DOCUMENT_ROOT'];
        }
        foreach ($publicos as $publico) {
            $raiz = realpath($publico);
            if ($raiz === false) {
                continue;
            }
            $raiz = rtrim($raiz, DIRECTORY_SEPARATOR) . DIRECTORY_SEPARATOR;
            $caminho = $destino . DIRECTORY_SEPARATOR;
            $posicao = DIRECTORY_SEPARATOR === '\\' ? stripos($caminho, $raiz) : strpos($caminho, $raiz);
            if ($posicao === 0) {
                throw new RuntimeException('O banco deve ficar fora da raiz pública.');
            }
        }
        $db = new PDO('sqlite:' . $arquivo, null, null, [
            PDO::ATTR_ERRMODE => PDO::ERRMODE_EXCEPTION,
            PDO::ATTR_DEFAULT_FETCH_MODE => PDO::FETCH_ASSOC
        ]);
        $db->exec('PRAGMA busy_timeout = 5000');
        $db->exec('PRAGMA foreign_keys = ON');
        $db->exec('CREATE TABLE IF NOT EXISTS chaves (
            id INTEGER PRIMARY KEY,
            chave TEXT NOT NULL UNIQUE,
            ativa INTEGER NOT NULL DEFAULT 1 CHECK (ativa IN (0, 1)),
            criada_em TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
            primeiro_uso TEXT,
            ultimo_uso TEXT
        )');
        $db->exec('CREATE TABLE IF NOT EXISTS personagens (
            chave_id INTEGER NOT NULL REFERENCES chaves(id),
            nome TEXT NOT NULL,
            nome_normalizado TEXT NOT NULL,
            vinculado_em TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
            PRIMARY KEY (chave_id, nome_normalizado)
        )');
        return $db;
    } finally {
        umask($mascara);
    }
}

function vigia_criar(PDO $db): string
{
    $chave = 'VIGIA-' . implode('-', str_split(strtoupper(bin2hex(random_bytes(16))), 8));
    $db->prepare('INSERT INTO chaves (chave) VALUES (?)')->execute([$chave]);
    return $chave;
}

function vigia_alterar(PDO $db, int $id, bool $ativa): bool
{
    $alterar = $db->prepare('UPDATE chaves SET ativa = ? WHERE id = ?');
    $alterar->execute([$ativa ? 1 : 0, $id]);
    return $alterar->rowCount() === 1;
}

function vigia_administrar(PDO $db, int $id, string $referencia, string $acao): bool
{
    if (!in_array($acao, ['revogar', 'reativar', 'excluir'], true)) {
        throw new InvalidArgumentException('Ação inválida.');
    }
    $db->beginTransaction();
    try {
        // O SQLite pode reutilizar um ID excluído. Conferir a chave exibida no
        // formulário para que uma aba antiga não altere uma licença diferente.
        $consulta = $db->prepare('SELECT chave FROM chaves WHERE id = ?');
        $consulta->execute([$id]);
        $chave = $consulta->fetchColumn();
        $consulta->closeCursor();
        if ($chave === false || !hash_equals(hash('sha256', $chave), $referencia)) {
            $db->rollBack();
            return false;
        }
        if ($acao === 'excluir') {
            // Em algumas instalações a tabela só é criada no primeiro relatório.
            if ($db->query("SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'falhas'")->fetchColumn()) {
                $db->prepare('DELETE FROM falhas WHERE chave_id = ?')->execute([$id]);
            }
            $db->prepare('DELETE FROM personagens WHERE chave_id = ?')->execute([$id]);
            $excluir = $db->prepare('DELETE FROM chaves WHERE id = ? AND chave = ?');
            $excluir->execute([$id, $chave]);
            $alterou = $excluir->rowCount() === 1;
        } else {
            $alterou = vigia_alterar($db, $id, $acao === 'reativar');
        }
        if (!$alterou) {
            $db->rollBack();
            return false;
        }
        $db->commit();
        return true;
    } catch (Throwable $erro) {
        if ($db->inTransaction()) {
            $db->rollBack();
        }
        throw $erro;
    }
}

function vigia_validar(PDO $db, string $chave, array $personagens = []): bool
{
    if (count($personagens) > 64) {
        throw new InvalidArgumentException('Limite de 64 nomes por envio.');
    }
    foreach ($personagens as $nome) {
        if (!is_string($nome) || !preg_match('/\A[\p{L}\p{N}_-]{2,25}\z/u', $nome)) {
            throw new InvalidArgumentException('Nome de personagem inválido.');
        }
    }
    $chave = strtoupper(trim($chave));
    if (!preg_match('/\AVIGIA-[A-F0-9]{8}(?:-[A-F0-9]{8}){3}\z/', $chave)) {
        return false;
    }

    // O UPDATE obtém a trava de escrita antes da consulta. Uma revogação concorrente
    // não pode se intercalar entre a validação e a inclusão dos nomes.
    $db->beginTransaction();
    try {
        $uso = $db->prepare('UPDATE chaves
            SET primeiro_uso = COALESCE(primeiro_uso, CURRENT_TIMESTAMP), ultimo_uso = CURRENT_TIMESTAMP
            WHERE chave = ? AND ativa = 1');
        $uso->execute([$chave]);
        if ($uso->rowCount() !== 1) {
            $db->rollBack();
            return false;
        }
        if ($personagens) {
            $inserir = $db->prepare('INSERT OR IGNORE INTO personagens (chave_id, nome, nome_normalizado)
                SELECT id, ?, ? FROM chaves WHERE chave = ?');
            foreach ($personagens as $nome) {
                $inserir->execute([$nome, mb_strtolower($nome, 'UTF-8'), $chave]);
            }
        }
        $db->commit();
        return true;
    } catch (Throwable $erro) {
        if ($db->inTransaction()) {
            $db->rollBack();
        }
        throw $erro;
    }
}

function vigia_listar(PDO $db, bool $somenteUsadas = true): array
{
    $sql = 'SELECT c.id, c.chave, c.ativa, c.criada_em, c.primeiro_uso, c.ultimo_uso, p.nome
            FROM chaves c LEFT JOIN personagens p ON p.chave_id = c.id';
    if ($somenteUsadas) {
        $sql .= ' WHERE c.primeiro_uso IS NOT NULL';
    }
    $sql .= ' ORDER BY c.id DESC, p.nome_normalizado';
    $chaves = [];
    foreach ($db->query($sql) as $linha) {
        $id = (int) $linha['id'];
        if (!isset($chaves[$id])) {
            $chaves[$id] = [
                'id' => $id,
                'chave' => $linha['chave'],
                'ativa' => (bool) $linha['ativa'],
                'criada_em' => $linha['criada_em'],
                'primeiro_uso' => $linha['primeiro_uso'],
                'ultimo_uso' => $linha['ultimo_uso'],
                'personagens' => []
            ];
        }
        if ($linha['nome'] !== null) {
            $chaves[$id]['personagens'][] = $linha['nome'];
        }
    }
    return array_values($chaves);
}
