<?php
declare(strict_types=1);

if (PHP_SAPI !== 'cli') {
    http_response_code(404);
    exit;
}
require_once dirname(__DIR__) . '/lib/banco.php';
if ($argc > 2 || ($argc === 2 && $argv[1] !== '--todas')) {
    fwrite(STDERR, "Use php bin/listar.php [--todas]\n");
    exit(2);
}
try {
    $chaves = vigia_listar(vigia_db(), $argc === 1);
    if (!$chaves) {
        echo $argc === 1 ? "Nenhuma chave utilizada.\n" : "Nenhuma chave criada.\n";
    }
    foreach ($chaves as $item) {
        printf("#%d  %s  (%s)\n", $item['id'], $item['chave'], $item['ativa'] ? 'ativa' : 'revogada');
        printf("  Criação (UTC)       %s\n", $item['criada_em']);
        printf("  Primeiro uso (UTC)  %s\n", $item['primeiro_uso'] ?? '—');
        printf("  Último uso (UTC)    %s\n", $item['ultimo_uso'] ?? '—');
        printf("  Personagens         %s\n\n", $item['personagens'] ? implode(', ', $item['personagens']) : '—');
    }
} catch (Throwable $erro) {
    fwrite(STDERR, 'Não foi possível listar as chaves. ' . $erro->getMessage() . PHP_EOL);
    exit(1);
}
