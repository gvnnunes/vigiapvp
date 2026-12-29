<?php
declare(strict_types=1);
require_once __DIR__ . '/../lib/admin.php';
painel_exigir_login();
require_once __DIR__ . '/../lib/banco.php';

if ($post) {
    $_SESSION['nova'] = vigia_criar(vigia_db());
    painel_ir('criar.php');
}
$chave = $_SESSION['nova'] ?? null;
unset($_SESSION['nova']);
painel_topo('Nova chave');
?>
<section class="caixa criacao">
    <a href="chaves.php?filtro=todas">← Todas as chaves</a>
    <?php if ($chave !== null): ?>
        <h1>Chave criada</h1>
        <p>Envie a chave apenas ao titular. Ela já está pronta para uso no Vigia.</p>
        <?php painel_chave($chave); ?>
    <?php else: ?>
        <h1>Nova chave</h1>
        <p>A chave não expira enquanto aguarda o primeiro uso. O Vigia registra a data ao validá-la pela primeira vez.</p>
    <?php endif; ?>
    <form action="criar.php" method="post">
        <?php painel_csrf(); ?>
        <button><?= $chave !== null ? 'Gerar outra chave' : 'Gerar chave' ?></button>
    </form>
</section>
<?php painel_fim(); ?>
