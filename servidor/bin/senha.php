<?php
declare(strict_types=1);

if (PHP_SAPI !== 'cli') {
    http_response_code(404);
    exit;
}
if ($argc !== 1) {
    fwrite(STDERR, "Use php bin/senha.php e informe a nova senha pela entrada padrão.\n");
    exit(2);
}
require_once dirname(__DIR__) . '/lib/senha.php';

function vigia_ler_senha(): string
{
    $terminal = stream_isatty(STDIN);
    if ($terminal) {
        $ajuda = 'Para evitar exibir a senha, use no Bash' . PHP_EOL .
            'read -rs senha && printf "%s\n" "$senha" | php bin/senha.php' . PHP_EOL . 'unset senha';
        if (DIRECTORY_SEPARATOR !== '/' || !is_callable('exec')) {
            throw new RuntimeException($ajuda);
        }
        exec('stty -g 2>/dev/null', $estado, $codigo);
        if ($codigo !== 0 || empty($estado[0])) {
            throw new RuntimeException($ajuda);
        }
        exec('stty -echo 2>/dev/null', $saida, $codigo);
        if ($codigo !== 0) {
            throw new RuntimeException($ajuda);
        }
        fwrite(STDERR, 'Nova senha do painel (mínimo de 10 caracteres, máximo de 72 bytes) ');
    }
    try {
        $linha = fgets(STDIN, 76);
    } finally {
        if ($terminal) {
            exec('stty ' . escapeshellarg($estado[0]));
            fwrite(STDERR, PHP_EOL);
        }
    }
    return rtrim((string) $linha, "\r\n");
}

try {
    vigia_definir_senha(vigia_ler_senha());
    echo 'Senha do painel atualizada.', PHP_EOL;
} catch (Throwable $erro) {
    fwrite(STDERR, $erro->getMessage() . PHP_EOL);
    exit(1);
}
