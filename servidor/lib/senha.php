<?php
declare(strict_types=1);

function vigia_hash_admin(): string
{
    return trim((string) @file_get_contents(dirname(__DIR__) . '/dados/admin.hash'));
}

function vigia_confere_senha(string $senha, string $hash): bool
{
    return $senha !== '' && strlen($senha) <= 72 && strpos($senha, "\0") === false
        && password_verify($senha, $hash);
}

function vigia_definir_senha(string $senha, ?string $hashAnterior = null): void
{
    // O mínimo conta caracteres. O limite do bcrypt é em bytes, inclusive para UTF-8.
    if (strlen($senha) > 72 || !mb_check_encoding($senha, 'UTF-8') ||
        mb_strlen($senha, 'UTF-8') < 10 || strpbrk($senha, "\0\r\n") !== false) {
        throw new InvalidArgumentException('Use pelo menos 10 caracteres e no máximo 72 bytes em uma única linha.');
    }
    $hash = password_hash($senha, PASSWORD_DEFAULT);
    if ($hash === false) {
        throw new RuntimeException('Não foi possível gerar o hash da senha.');
    }
    $pasta = dirname(__DIR__) . '/dados';
    $mascara = umask(0077);
    try {
        if (!is_dir($pasta) && !@mkdir($pasta, 0700, true) && !is_dir($pasta)) {
            throw new RuntimeException('Sem permissão para criar a pasta de dados.');
        }
        $trava = @fopen($pasta . '/.admin.lock', 'c');
        if (!$trava || !flock($trava, LOCK_EX)) {
            throw new RuntimeException('Não foi possível iniciar a atualização da senha.');
        }
        // Não sobrescrever uma redefinição concorrente feita pelo painel ou por SSH.
        if ($hashAnterior !== null && !hash_equals($hashAnterior, vigia_hash_admin())) {
            throw new InvalidArgumentException('A senha foi alterada em outra sessão. Entre novamente.');
        }
        $temp = $pasta . '/.admin-' . bin2hex(random_bytes(16));
        $arquivo = @fopen($temp, 'xb');
        if (!$arquivo) {
            throw new RuntimeException('Não foi possível criar o arquivo temporário da senha.');
        }
        if (!chmod($temp, 0600) || fwrite($arquivo, $hash) !== strlen($hash) || !fflush($arquivo)) {
            throw new RuntimeException('Falha ao gravar o hash da senha.');
        }
        fclose($arquivo);
        if (!rename($temp, $pasta . '/admin.hash')) {
            throw new RuntimeException('Não foi possível atualizar a senha.');
        }
    } finally {
        if (isset($arquivo) && $arquivo !== false) {
            if (is_resource($arquivo)) {
                fclose($arquivo);
            }
            if (is_file($temp)) {
                unlink($temp);
            }
        }
        if (isset($trava) && is_resource($trava)) {
            fclose($trava);
        }
        umask($mascara);
    }
}
