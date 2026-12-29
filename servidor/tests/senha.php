<?php
declare(strict_types=1);

if (PHP_SAPI !== 'cli') {
    http_response_code(404);
    exit;
}

// A cópia privada faz com que o teste nunca grave no diretório de dados do painel.
$raiz = sys_get_temp_dir() . '/vigia-senha-' . bin2hex(random_bytes(12));
$biblioteca = $raiz . '/lib/senha.php';
$codigo = 0;
try {
    if (!mkdir($raiz . '/lib', 0700, true) || !copy(dirname(__DIR__) . '/lib/senha.php', $biblioteca)) {
        throw new RuntimeException('Não foi possível criar a pasta de teste.');
    }
    require $biblioteca;
    $primeira = bin2hex(random_bytes(5));
    vigia_definir_senha($primeira);
    $hash = vigia_hash_admin();
    if (!vigia_confere_senha($primeira, $hash) || vigia_confere_senha($primeira . 'x', $hash)) {
        throw new RuntimeException('Falha na verificação da senha de 10 caracteres.');
    }
    foreach ([str_repeat('á', 9), str_repeat('x', 73), str_repeat('ç', 37), $primeira . "\0", $primeira . "\xFF"] as $invalida) {
        try {
            vigia_definir_senha($invalida, $hash);
            throw new RuntimeException('A senha inválida foi aceita.');
        } catch (InvalidArgumentException $ex) {
            if ($hash !== vigia_hash_admin()) {
                throw new RuntimeException('A senha anterior mudou após tentativa inválida.');
            }
        }
    }
    $nova = str_repeat('á', 10);
    vigia_definir_senha($nova, $hash);
    $atual = vigia_hash_admin();
    if (!vigia_confere_senha($nova, $atual) || vigia_confere_senha($primeira, $atual)) {
        throw new RuntimeException('Falha ao atualizar a senha com acentos.');
    }
    try {
        vigia_definir_senha($primeira, $hash);
        throw new RuntimeException('Uma sessão antiga conseguiu sobrescrever a nova senha.');
    } catch (InvalidArgumentException $ex) {
        if (vigia_hash_admin() !== $atual) {
            throw new RuntimeException('Falha ao preservar a senha mais recente.');
        }
    }
    $limite = str_repeat('ç', 36);
    vigia_definir_senha($limite, $atual);
    if (!vigia_confere_senha($limite, vigia_hash_admin()) || vigia_confere_senha($limite . 'x', vigia_hash_admin())) {
        throw new RuntimeException('Falha no limite de 72 bytes.');
    }
    echo 'Senha do painel OK em PHP ', PHP_VERSION, PHP_EOL;
} catch (Throwable $erro) {
    fwrite(STDERR, $erro->getMessage() . PHP_EOL);
    $codigo = 1;
} finally {
    foreach ([$biblioteca, $raiz . '/dados/admin.hash', $raiz . '/dados/.admin.lock'] as $arquivo) {
        if (is_file($arquivo)) {
            unlink($arquivo);
        }
    }
    foreach ([$raiz . '/lib', $raiz . '/dados', $raiz] as $pasta) {
        if (is_dir($pasta)) {
            rmdir($pasta);
        }
    }
}
exit($codigo);
