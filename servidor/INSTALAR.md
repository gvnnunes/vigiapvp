# Licenças do Vigia PvP

O executável consulta **https://tito.com.br/apps/alertas/api.php**. Instale o servidor e crie a primeira chave antes de distribuir o novo executável. A chave salva no Windows precisa de validação online.

## Atualizar o painel existente para receber falhas

Em uma instalação já configurada, preserve a pasta `dados/`, a senha, o banco, a configuração do Apache e o link simbólico. Não é preciso criar outra chave. Faça uma cópia de segurança privada do banco e da senha antes da atualização.

Envie o ZIP para a pasta pessoal do usuário que executa os comandos. Por padrão, o exemplo usa o arquivo `Servidor-Vigia-PHP73.zip`. Ajuste o nome se tiver recebido um pacote incremental. Estes comandos localizam a instalação pelo link da pasta pública, inclusive quando o Vigia está na pasta pessoal do usuário da VPS.

```bash
(
    set -eu
    arquivo="$HOME/Servidor-Vigia-PHP73.zip"
    publico=$(readlink -f /var/www/html/apps/alertas)
    test "$(basename "$publico")" = public
    destino=$(dirname "$publico")
    test -f "$destino/lib/banco.php"
    test -f "$destino/public/api.php"
    sudo unzip -o "$arquivo" lib/falhas.php public/crash.php public/falhas.php \
        public/painel.css lib/admin.php tests/falhas.php INSTALAR.md -d "$destino"
    php "$destino/tests/falhas.php"
)
```

O teste usa um SQLite temporário. A primeira visita à página **Falhas** ou o primeiro envio cria a tabela `falhas` no banco da instalação. Entre no [painel de falhas](https://tito.com.br/apps/alertas/falhas.php) e abra **Detalhes técnicos** para ver o código e os métodos registrados. Os horários exibidos são de Brasília (UTC−3).

O aplicativo envia um relatório pelo endereço `/apps/alertas/crash.php` ao reabrir, após a validação da licença. A rota aceita apenas POST com JSON via HTTPS e uma chave ativa já utilizada. A chave serve para autenticação. A tabela de falhas guarda apenas o ID da licença, o identificador do evento, os horários, a versão, a origem, o tipo de exceção, o código e até 12 métodos da pilha de chamadas. Não inclui mensagens livres, nomes de personagens, capturas de tela ou caminhos locais.

Uma interrupção indica que a sessão anterior terminou sem registrar a causa. Isso também pode acontecer após um desligamento do computador ou encerramento forçado. Nesse caso, o painel mostra a hora da última atividade registrada. A chave exibida é a usada no envio após a reabertura. Cada relatório tem limite de 16 KiB. A rota aceita até 100 eventos novos por chave por hora e confirma novamente um evento já recebido sem duplicá-lo. A validação em `api.php` continua independente desse envio.

## 1. Prepare a VPS

O servidor usa PHP 7.3 com PDO SQLite, mbstring, JSON e sessões. Confira as extensões no PHP que atende o site e no terminal. O pacote foi testado com PHP 7.3.33. A [lista oficial de versões do PHP](https://www.php.net/eol.php) registra o fim do suporte ao 7.3 em dezembro de 2021. Planeje a atualização da VPS.

**`/srv/vigia` é uma sugestão de pasta de destino na VPS.** O ZIP começa diretamente com `bin/`, `lib/`, `public/`, `tests/` e este guia. Crie a pasta de destino fora da raiz pública do site e extraia o conteúdo nela.

Para uma primeira instalação por SSH no Linux, envie `Servidor-Vigia-PHP73.zip` para a pasta pessoal do seu usuário na VPS. Depois execute os comandos abaixo.

```bash
sudo mkdir -p /srv/vigia
sudo unzip -n "$HOME/Servidor-Vigia-PHP73.zip" -d /srv/vigia
ls -l /srv/vigia/bin/senha.php /srv/vigia/public/api.php
```

O último comando deve listar os dois arquivos. A opção `-n` mantém os arquivos existentes. Se preferir o gerenciador de arquivos do painel, crie uma pasta privada `vigia` fora de `public_html` e extraia o ZIP diretamente nela. Se o destino for diferente, substitua `/srv/vigia` pelo caminho escolhido nos passos seguintes.

Mapeie apenas a subpasta `public/` para o endereço `https://tito.com.br/apps/alertas/`. Mantenha as demais pastas fora do acesso público.

| Caminho | Função |
| --- | --- |
| `public/` | API, painel e folha de estilos |
| `lib/` | Código PHP compartilhado, privado |
| `bin/` | Comandos para uso no terminal |
| `dados/` | Banco SQLite e hash da senha administrativa |
| `tests/` | Testes isolados do banco, da senha e do recebimento de falhas |

Os comandos abaixo usam Linux com PHP executado por `www-data`. Ajuste esse usuário e o grupo ao PHP-FPM ou Apache da VPS. O usuário do PHP precisa ler o código e gravar em `dados`.

```bash
cd /srv/vigia
php -v
php -m
sudo install -d -m 700 -o www-data -g www-data /srv/vigia/dados
sudo -u www-data php tests/banco.php
sudo -u www-data php tests/senha.php
sudo -u www-data php tests/falhas.php
sudo -u www-data php bin/senha.php
sudo -u www-data php bin/criar.php
```

Escolha uma senha com **pelo menos 10 caracteres e no máximo 72 bytes**. Cada letra acentuada ou emoji pode ocupar vários bytes em UTF-8. O terminal oculta a digitação.

O comando de criação mostra uma chave nova, pronta para entregar ao titular. Guarde-a em local privado. O banco é criado automaticamente em `dados/vigia.sqlite`. Para usar outro caminho, defina `VIGIA_DB` com um caminho absoluto privado tanto no PHP do site quanto no terminal. O arquivo `dados/admin.hash` permanece no diretório original.

### Alterar ou recuperar a senha

No painel, clique em **Alterar senha** ao lado de **Sair**. Digite a senha atual, informe a nova duas vezes e salve. A mudança encerra o acesso das sessões anteriores. Entre novamente com a nova senha. As chaves e os personagens vinculados continuam intactos.

Se esqueceu a senha, use o terminal da VPS. O caminho `./bin/senha.php` é relativo à pasta da instalação, que contém `bin`, `lib` e `public`. Substitua `/srv/vigia` pelo caminho real dessa pasta no seu servidor. Se já estiver nela, basta o segundo comando.

```bash
cd /srv/vigia
sudo -u www-data php ./bin/senha.php
```

Se o terminal não suportar entrada oculta pelo PHP, rode o seguinte na mesma pasta em Bash.

```bash
sudo -v
read -rs -p 'Senha do painel ' senha
printf '\n'
printf '%s\n' "$senha" | sudo -u www-data php bin/senha.php
unset senha
```

## 2. Publique o endereço

Mapeie `/apps/alertas/` do site HTTPS `tito.com.br` para `/srv/vigia/public/`, com PHP habilitado e `index.php` como página inicial. Por exemplo, se o site já executa PHP e aceita links simbólicos, ajuste a raiz abaixo e crie o link onde ainda não existe a pasta `alertas`.

```bash
site=/var/www/tito.com.br/public_html
sudo mkdir -p "$site/apps"
sudo ln -sT /srv/vigia/public "$site/apps/alertas"
```

Se o endereço já existir, preserve o conteúdo e configure um mapeamento no servidor web. Confirme que `open_basedir`, se usado, permite os arquivos privados do Vigia. Em uma instalação com proxy HTTPS, configure o servidor para informar `HTTPS=on` ao PHP nas conexões seguras. A API e o painel recusam HTTP comum. A exceção de desenvolvimento é o servidor embutido do PHP em loopback.

Configure um limite de tentativas de autenticação em `index.php` e `senha.php`. Restrinja o painel por IP ou VPN quando possível, mantendo as rotas `api.php` e `crash.php` acessíveis ao aplicativo. Mantenha cópias de segurança privadas de `dados`. O administrador pode consultar as chaves completas no SQLite e no painel.

## 3. Confira e use

1. Abra [o painel](https://tito.com.br/apps/alertas/index.php) e entre com a senha definida no terminal.
2. Em **Todas**, confira a chave criada ou use **Nova chave**. **Chaves ainda não utilizadas não expiram.** Uma chave aparece em **Utilizadas** depois da primeira validação bem-sucedida. Clique na marca **Vigia PvP** para voltar à lista.
3. Abra o Vigia e cole a chave. Use **Ler personagens** ou **Ligar bot**. Em **Utilizadas**, confira os nomes, o primeiro uso e o último uso. O painel exibe todas as datas no horário de Brasília (UTC−3). O SQLite e os comandos do terminal mantêm os horários em UTC.
4. Para impedir novos usos, clique em **Revogar** e confirme. A sessão aberta é interrompida na próxima consulta. **Reativar** libera novamente a mesma chave. O aplicativo verifica ao abrir, ao ligar o bot, ao registrar nomes e aproximadamente a cada minuto durante a sessão.

Também é possível administrar pelo terminal.

```bash
cd /srv/vigia
sudo -u www-data php bin/criar.php
sudo -u www-data php bin/listar.php
sudo -u www-data php bin/listar.php --todas
```

O banco conserva a criação, o primeiro uso e o uso mais recente de cada chave. Cada novo nome reconhecido e incluído no Vigia ganha um vínculo histórico com a chave e uma data de vínculo. O mesmo nome com letras maiúsculas ou minúsculas conta uma vez por chave. Uma retirada posterior no aplicativo preserva esse histórico. A licença aceita mais de um personagem e não tem prazo de expiração ou limite por computador.

## API

O aplicativo faz `POST` com `Content-Type: application/json`. Exemplo de estrutura com chave fictícia.

```json
{"chave":"VIGIA-00000000-00000000-00000000-00000000","personagens":["Lince","Aurora"]}
```

O campo `personagens` é opcional, com até 64 nomes por envio. Um GET direto pelo navegador recebe HTTP 405. Para conferir a rota sem enviar uma chave real, use o teste abaixo. A resposta esperada é HTTP 403 com `chave_invalida`.

```bash
curl -i -H 'Content-Type: application/json' \
  --data '{"chave":"invalida"}' https://tito.com.br/apps/alertas/api.php
```

| HTTP | Significado |
| --- | --- |
| 200 com `{"valida":true}` | Chave ativa e dados gravados |
| 400, 413 ou 415 | JSON, tamanho, nomes ou tipo de conteúdo inválido |
| 403 | Chave inválida, revogada ou conexão sem HTTPS |
| 405 | Método diferente de POST |
| 503 | Falha no servidor. Confira permissões e extensões PHP |

Na atualização, preserve `dados` e substitua os arquivos de código. Distribua aos jogadores apenas o `VigiaPvP.exe` atualizado.
