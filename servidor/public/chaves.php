<?php
declare(strict_types=1);
require_once __DIR__ . '/../lib/admin.php';
painel_exigir_login();
require_once __DIR__ . '/../lib/banco.php';

$todas = ($post ? ($_POST['filtro'] ?? '') : ($_GET['filtro'] ?? '')) === 'todas';
$db = vigia_db();
if ($post) {
    $acao = $_POST['acao'] ?? '';
    $id = filter_var($_POST['id'] ?? null, FILTER_VALIDATE_INT, ['options' => ['min_range' => 1]]);
    $referencia = $_POST['referencia'] ?? null;
    $resultados = ['revogar' => 'revogada', 'reativar' => 'reativada', 'excluir' => 'excluída'];
    if (!$id || !is_string($acao) || !isset($resultados[$acao]) ||
        !is_string($referencia) || !preg_match('/\A[a-f0-9]{64}\z/', $referencia)) {
        painel_erro(400, 'Ação ou chave inválida.');
    }
    if (!vigia_administrar($db, $id, $referencia, $acao)) {
        painel_erro(404, 'A chave não foi encontrada. Atualize a lista e tente novamente.');
    }
    $_SESSION['aviso'] = 'Chave #' . $id . ' ' . $resultados[$acao] . '.';
    painel_ir($todas ? 'chaves.php?filtro=todas' : 'chaves.php');
}

function campos_acao(array $chave, bool $todas): void
{
    painel_csrf();
    ?>
    <input type="hidden" name="id" value="<?= $chave['id'] ?>">
    <input type="hidden" name="referencia" value="<?= hash('sha256', $chave['chave']) ?>">
    <input type="hidden" name="filtro" value="<?= $todas ? 'todas' : 'utilizadas' ?>">
    <?php
}

function data_brasilia(?string $data): string
{
    if ($data === null) {
        return '—';
    }
    return (new DateTimeImmutable($data, new DateTimeZone('UTC')))
        ->setTimezone(new DateTimeZone('-03:00'))->format('d/m/Y H:i:s');
}

$chaves = vigia_listar($db, !$todas);
painel_topo('Chaves de ativação');
?>
<div class="titulo">
    <h1>Chaves de ativação</h1>
    <a href="criar.php" class="botao">＋ Nova chave</a>
</div>
<nav aria-label="Filtrar chaves">
    <a href="chaves.php" <?= $todas ? '' : 'aria-current="page"' ?>>Utilizadas</a>
    <a href="chaves.php?filtro=todas" <?= $todas ? 'aria-current="page"' : '' ?>>Todas</a>
    <span><?= count($chaves) ?> <?= count($chaves) === 1 ? 'chave' : 'chaves' ?> · Horário de Brasília (UTC−3)</span>
</nav>
<?php if (isset($_SESSION['aviso'])): ?>
    <p role="status"><?= painel_html($_SESSION['aviso']) ?></p>
    <?php unset($_SESSION['aviso']); ?>
<?php endif; ?>
<?php if (!$chaves): ?>
    <div class="caixa vazio">
        <h2><?= $todas ? 'Nenhuma chave criada' : 'Nenhuma chave utilizada' ?></h2>
        <p><?= $todas ? 'Gere a primeira chave para liberar o Vigia.' :
            'As chaves aparecem aqui assim que o Vigia registra o primeiro uso.' ?></p>
        <a href="<?= $todas ? 'criar.php' : 'chaves.php?filtro=todas' ?>"><?= $todas ? 'Criar chave' : 'Ver todas as chaves' ?> →</a>
    </div>
<?php endif; ?>
<?php foreach ($chaves as $c): ?>
<article class="caixa registro">
    <div class="linha">
        <h2>#<?= $c['id'] ?> <code>VIGIA-••••-<?= painel_html(substr($c['chave'], -8)) ?></code></h2>
        <span class="estado <?= $c['ativa'] ? 'ativa' : 'revogada' ?>"><?= $c['ativa'] ? 'Ativa' : 'Revogada' ?></span>
    </div>
    <dl>
        <div><dt>Criação</dt><dd><?= data_brasilia($c['criada_em']) ?></dd></div>
        <div><dt>Primeiro uso</dt><dd><?= data_brasilia($c['primeiro_uso']) ?></dd></div>
        <div><dt>Último uso</dt><dd><?= data_brasilia($c['ultimo_uso']) ?></dd></div>
        <div><dt>Personagens vinculados</dt>
            <dd class="nomes">
                <?php if (!$c['personagens']): ?>Nenhum<?php endif; ?>
                <?php foreach ($c['personagens'] as $nome): ?>
                    <span><?= painel_html($nome) ?></span>
                <?php endforeach; ?>
            </dd>
        </div>
    </dl>
    <div class="acoes">
        <details>
            <summary>Ver chave completa</summary>
            <?php painel_chave($c['chave']); ?>
        </details>
        <details class="alterar">
            <summary class="<?= $c['ativa'] ? 'alerta' : '' ?>"><?= $c['ativa'] ? 'Revogar' : 'Reativar' ?></summary>
            <form action="chaves.php" method="post">
                <?php campos_acao($c, $todas); ?>
                <p><?= $c['ativa'] ? 'Bloquear as próximas validações desta chave?' : 'Liberar novamente esta chave?' ?></p>
                <button name="acao" value="<?= $c['ativa'] ? 'revogar' : 'reativar' ?>" class="<?= $c['ativa'] ? 'perigo' : '' ?>">
                    <?= $c['ativa'] ? 'Confirmar revogação' : 'Confirmar reativação' ?>
                </button>
            </form>
        </details>
        <details class="alterar">
            <summary class="alerta">Excluir</summary>
            <form action="chaves.php" method="post">
                <?php campos_acao($c, $todas); ?>
                <p>Excluir a chave <strong>#<?= $c['id'] ?></strong> com final
                    <strong><?= painel_html(substr($c['chave'], -8)) ?></strong>?</p>
                <p>Ela perderá a validade. Os vínculos de personagens e os relatórios de falhas desta chave
                    serão apagados. Essa ação é irreversível.</p>
                <button class="perigo" name="acao" value="excluir">Excluir definitivamente</button>
            </form>
        </details>
    </div>
</article>
<?php endforeach; ?>
<?php painel_fim(); ?>
