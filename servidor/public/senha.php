<?php
declare(strict_types=1);
require_once __DIR__ . '/../lib/admin.php';
painel_exigir_login();

$erro = '';
if ($post) {
    $atual = $_POST['atual'] ?? '';
    $nova = $_POST['nova'] ?? '';
    $confirmacao = $_POST['confirmacao'] ?? '';
    if (!is_string($atual) || !vigia_confere_senha($atual, $hashAdmin)) {
        $erro = 'A senha atual está incorreta.';
    } elseif (!is_string($nova) || !is_string($confirmacao) || $nova !== $confirmacao) {
        $erro = 'A confirmação precisa ser igual à nova senha.';
    } elseif ($nova === $atual) {
        $erro = 'Escolha uma senha diferente da atual.';
    } else {
        try {
            vigia_definir_senha($nova, $hashAdmin);
            $_SESSION = [];
            if (!session_regenerate_id(true)) {
                session_destroy();
                painel_ir('index.php');
            }
            $_SESSION['senha_alterada'] = true;
            painel_ir('index.php');
        } catch (InvalidArgumentException $ex) {
            $erro = $ex->getMessage();
        }
    }
    http_response_code(400);
}
painel_topo('Alterar senha');
?>
<section class="caixa criacao">
    <a href="chaves.php">← Chaves de ativação</a>
    <h1>Alterar senha</h1>
    <p id="requisitos">Use pelo menos 10 caracteres e no máximo 72 bytes. Acentos e emojis ocupam mais de um byte.</p>
    <?php if ($erro !== ''): ?><p class="alerta" role="alert"><?= painel_html($erro) ?></p><?php endif; ?>
    <form action="senha.php" method="post">
        <?php painel_csrf(); ?>
        <label>Senha atual
            <input type="password" name="atual" required autocomplete="current-password" autofocus>
        </label>
        <label>Nova senha
            <input type="password" name="nova" required minlength="10" autocomplete="new-password" aria-describedby="requisitos">
        </label>
        <label>Confirme a nova senha
            <input type="password" name="confirmacao" required minlength="10" autocomplete="new-password">
        </label>
        <p>Depois de salvar, você precisará entrar novamente em todas as sessões do painel.</p>
        <button>Salvar nova senha</button>
    </form>
</section>
<?php painel_fim(); ?>
