<?php
declare(strict_types=1);
require_once __DIR__ . '/../lib/admin.php';

$falhou = false;
if ($post && ($_POST['acao'] ?? '') === 'sair') {
    $_SESSION = [];
    session_destroy();
    setcookie(session_name(), '', time() - 3600, $pasta, '', $https, true);
    painel_ir('index.php');
}
if ($autenticado) {
    painel_ir('chaves.php');
}
if ($post) {
    $senha = $_POST['senha'] ?? '';
    if (is_string($senha) && vigia_confere_senha($senha, $hashAdmin)) {
        if (!session_regenerate_id(true)) {
            painel_erro(503, 'Não foi possível renovar a sessão.');
        }
        $_SESSION = ['admin' => $marcaAdmin, 'atividade' => time()];
        painel_ir('chaves.php');
    }
    $falhou = true;
    http_response_code(401);
}
painel_topo('Acesso ao painel', false);
?>
<section class="caixa entrada">
    <h1>Acesso ao painel</h1>
    <?php if (isset($_SESSION['senha_alterada'])): ?>
        <p role="status">Senha alterada. Entre com a nova senha.</p>
        <?php unset($_SESSION['senha_alterada']); ?>
    <?php else: ?>
        <p>Entre para gerenciar as chaves e consultar os personagens vinculados.</p>
    <?php endif; ?>
    <form action="index.php" method="post">
        <?php painel_csrf(); ?>
        <label>Senha do administrador
            <input type="password" name="senha" required autocomplete="current-password" autofocus>
        </label>
        <?php if ($falhou): ?><p class="alerta" role="alert">Senha incorreta. Tente novamente.</p><?php endif; ?>
        <button>Entrar</button>
    </form>
</section>
<?php painel_fim(); ?>
