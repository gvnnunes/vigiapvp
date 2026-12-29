<?php
declare(strict_types=1);

if (PHP_SAPI !== 'cli') {
    http_response_code(404);
    exit;
}
require_once dirname(__DIR__) . '/lib/banco.php';
if ($argc !== 1) {
    fwrite(STDERR, "Use php bin/criar.php\n");
    exit(2);
}
try {
    echo vigia_criar(vigia_db()), PHP_EOL;
} catch (Throwable $erro) {
    fwrite(STDERR, 'Não foi possível criar a chave. ' . $erro->getMessage() . PHP_EOL);
    exit(1);
}
