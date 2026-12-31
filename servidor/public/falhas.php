<?php
declare(strict_types=1);
require_once __DIR__ . '/../lib/admin.php';
painel_exigir_login();
require_once __DIR__ . '/../lib/falhas.php';

function painel_hora_falha(string $utc): string
{
    return (new DateTimeImmutable($utc, new DateTimeZone('UTC')))
        ->setTimezone(new DateTimeZone('-03:00'))->format('d/m/Y H:i:s');
}

$origens = [
    'interface' => 'Interface',
    'processo' => 'Processo',
    'interrupcao' => 'Interrupção'
];
$db = vigia_db_falhas();
$total = (int) $db->query('SELECT COUNT(*) FROM falhas')->fetchColumn();
$porPagina = 25;
$paginas = max(1, (int) ceil($total / $porPagina));
$pagina = filter_var($_GET['pagina'] ?? 1, FILTER_VALIDATE_INT, ['options' => ['min_range' => 1]]);
$pagina = min($paginas, $pagina ?: 1);
$consulta = $db->prepare('SELECT * FROM falhas ORDER BY id DESC LIMIT ? OFFSET ?');
$consulta->bindValue(1, $porPagina, PDO::PARAM_INT);
$consulta->bindValue(2, ($pagina - 1) * $porPagina, PDO::PARAM_INT);
$consulta->execute();
$falhas = $consulta->fetchAll();
painel_topo('Falhas do aplicativo');
?>
<div class="titulo">
    <h1>Falhas do aplicativo</h1>
    <a href="chaves.php">Voltar às chaves</a>
</div>
<p>O Vigia envia os relatórios ao reabrir. Os mais recentes por ordem de recebimento aparecem primeiro.</p>
<nav aria-label="Páginas de falhas">
    <?php if ($pagina > 1): ?><a href="falhas.php?pagina=<?= $pagina - 1 ?>">← Mais recentes</a><?php endif; ?>
    <?php if ($pagina < $paginas): ?><a href="falhas.php?pagina=<?= $pagina + 1 ?>">Mais antigas →</a><?php endif; ?>
    <span><?= $total ?> <?= $total === 1 ? 'relatório' : 'relatórios' ?> · Página <?= $pagina ?> de <?= $paginas ?> · Horário de Brasília (UTC−3)</span>
</nav>
<?php if (!$falhas): ?>
    <div class="caixa vazio">
        <h2>Nenhuma falha recebida</h2>
        <p>Os relatórios aparecerão aqui após o envio pelo aplicativo.</p>
    </div>
<?php endif; ?>
<?php foreach ($falhas as $f): ?>
<article class="caixa registro falha">
    <div class="linha">
        <h2><?= $f['origem'] === 'interrupcao' ? 'Encerramento inesperado' : painel_html($f['tipo']) ?></h2>
        <span class="estado revogada"><?= painel_html($origens[$f['origem']] ?? 'Desconhecida') ?></span>
    </div>
    <dl>
        <div><dt>Versão do Vigia</dt><dd><?= painel_html($f['versao']) ?></dd></div>
        <div><dt>Chave do envio</dt><dd>#<?= (int) $f['chave_id'] ?></dd></div>
        <div><dt><?= $f['origem'] === 'interrupcao' ? 'Última atividade registrada' : 'Ocorrência no computador' ?></dt>
            <dd><?= painel_hora_falha($f['ocorreu_em']) ?></dd></div>
        <div><dt>Recebimento no servidor</dt><dd><?= painel_hora_falha($f['recebida_em']) ?></dd></div>
    </dl>
    <?php if ($f['origem'] === 'interrupcao'): ?>
        <p>A sessão terminou sem registrar a causa. Isso também pode ocorrer se o computador desligar ou o processo for encerrado à força.</p>
    <?php endif; ?>
    <div class="acoes">
        <details>
            <summary>Detalhes técnicos</summary>
            <p>Identificador <code><?= painel_html($f['evento']) ?></code></p>
            <?php if ($f['origem'] !== 'interrupcao'): ?>
                <p>Código <code><?= painel_html($f['codigo']) ?></code></p>
            <?php endif; ?>
            <?php if ($f['pilha'] !== ''): ?>
                <pre aria-label="Pilha de chamadas"><?= painel_html($f['pilha']) ?></pre>
            <?php else: ?>
                <p>O aplicativo não registrou a pilha de chamadas.</p>
            <?php endif; ?>
        </details>
    </div>
</article>
<?php endforeach; ?>
<?php painel_fim(); ?>
