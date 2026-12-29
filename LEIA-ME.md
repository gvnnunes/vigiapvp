# Vigia PvP para AesirTale

O Vigia permite ativar ou desativar o PvP em todas as janelas monitoradas. Com a proteção ligada, uma morte PvP confirmada inicia o desligamento em **todas as janelas incluídas no Vigia**.

## Ativação

Na primeira abertura, cole a chave completa e clique em **Ativar Vigia**. O aplicativo valida a chave em `https://tito.com.br/apps/alertas/api.php` antes de liberar a janela principal. O Windows protege a cópia local em `%LOCALAPPDATA%\VigiaPvP\licenca.dat` para o usuário atual. Na próxima abertura a consulta é automática. Para trocar de chave, feche o Vigia e remova apenas esse arquivo.

O Vigia exige uma conexão com o servidor. Ao ligar o bot, ele confere a chave novamente. Durante o uso, repete a consulta a cada minuto e ao enviar novos nomes. Se a validação falhar, interrompe o monitoramento e volta à tela de ativação. Após recuperar a conexão, use **Usar chave salva** e ligue o bot novamente.

O servidor recebe a chave e os nomes reconhecidos dos personagens incluídos. Cada nome fica no histórico daquela chave, mesmo que você retire o personagem depois. Os nomes que já estão em **Fora do Vigia** são ignorados na leitura. Imagens, arquivos de log e identificadores de janela ficam no computador.

Para administrar as chaves, consulte o [guia do servidor](servidor/INSTALAR.md).

## Atualização do aplicativo

Ao abrir e a cada quatro horas, o Vigia consulta a versão pública estável mais recente. Se a janela estiver minimizada ou na bandeja, o aviso aguarda você voltar ao aplicativo. **Agora não** adia o aviso daquela versão até a próxima abertura. Falhas ao consultar atualizações não desligam o monitoramento.

Escolha **Atualizar e reiniciar** para instalar. Durante o download, a janela mostra **Atualizando…** e uma barra de progresso. Você pode cancelar com **Esc** ou pelo **X** durante o download. Após a instalação, o Vigia reabre, valida a licença e exibe as novidades uma vez. O reinício segue as mesmas regras do botão **Reiniciar**, inclusive quanto ao temporizador.

## Onde guardar o Vigia

Você pode colocar só o **VigiaPvP.exe** em qualquer pasta em que o Windows permita executar programas. O Vigia encontra o log de cada cliente pela localização do processo `Game_x64.exe` aberto. As imagens, os ícones e a fonte usada para ler o contador de mortes já estão no executável.

O Vigia salva as configurações e o histórico em **`%LOCALAPPDATA%\VigiaPvP`**. Cole esse caminho na barra de endereços do Explorador de Arquivos para abrir a pasta. Mover ou atualizar o executável mantém os dados do mesmo usuário neste computador. Outro usuário ou computador tem uma pasta própria.

Ao abrir, o Vigia importa `preferencias.ini`, `bandeja.ini` e `historico-pvp.txt` de versões anteriores que estejam ao lado do executável. Ele mantém os arquivos originais e só copia os que faltam na pasta de dados. A partir daí, as alterações ficam na pasta de dados.

## Tela principal

- **Turquesa** indica o monitoramento de mortes ligado. **Âmbar** indica proteção desligada, iniciando ou parando. **Roxo** indica que o bot continua ligado e conta o tempo para reativar o PvP de todas as contas incluídas. A faixa da janela e a coruja da barra de tarefas ou da bandeja acompanham esses estados.
- **Personagens** lista cada jogo aberto, seu identificador no Windows (PID), o modo PvP, a situação e o horário da última leitura válida. Vermelho significa **Ativo**, azul significa **Inativo** e amarelo significa **Incerto**. O número de identificados conta os nomes lidos.
- **Ler personagens** alterna as janelas e abre os painéis para atualizar os nomes e o PvP, sem alterar o modo. Use também após trocar de personagem. Evite mexer no mouse durante a leitura.
- **Diagnóstico sem cliques** fica na aba **Atividade do bot**. Com o bot parado, use esse teste para conferir o foco e a captura sem abrir painéis. Ele lê o nome se o painel já estiver aberto.

Ao abrir o Vigia, a primeira leitura usa os ícones das espadas sem clicar. Se o painel não estiver aberto, o nome fica pendente até você escolher **Ler personagens** ou **Ligar bot**. Com o bot desligado e a janela do Vigia visível, os ícones são conferidos a cada cinco segundos em segundo plano. Nenhum pedido automático é enviado nesse estado.

## Controle por personagem

- Na linha do personagem, **Ativar** aparece com o PvP inativo e **Desativar** com o PvP ativo. O comando vale só para a janela selecionada e confere o nome antes de enviar o pedido. A conta continua no grupo e participa da reativação automática.
- Se o nome ou o estado ainda estiver pendente, **Ler nomes** ou **Conferir** atualiza a leitura sem mudar o PvP. Passe o mouse sobre o botão de PvP ou de retirada para ver como a ação afeta o personagem.
- **Retirar** salva o nome em `%LOCALAPPDATA%\VigiaPvP\janelas.ini`. O personagem continua fora do monitoramento, dos comandos em grupo e da reativação automática mesmo ao reabrir o jogo ou o Vigia. Pedidos já enviados ao servidor continuam válidos.
- **Fora do Vigia** mostra os nomes salvos, inclusive com o jogo fechado. Use **Reincluir** para tirar o nome da lista. O Vigia também aproveita os nomes que já estavam salvos na versão anterior.
- Se a linha mostrar **Nome pendente**, use **Ler nomes** antes de **Retirar** para salvar a exclusão. **Só janela** ignora essa janela até fechar o jogo.

O Vigia reconhece o nome ao ler o painel de PvP, sem diferenciar maiúsculas de minúsculas. Durante a identificação, uma janela pode aparecer por alguns instantes na lista. Com nomes salvos em **Fora do Vigia**, o programa só altera o PvP quando consegue ler o nome e verificar que ele está incluído. Se trocar de personagem na mesma janela, clique em **Ler personagens** para atualizar a identificação.

## Reiniciar o aplicativo

Use **Reiniciar** no topo da janela ou **Reiniciar Vigia** no menu da coruja na bandeja. Passe o mouse sobre **Reiniciar** para ver o que acontece com o bot e a contagem. O aplicativo encerra o trabalho em andamento e abre uma nova instância. O bot volta ligado se estava monitorando e permanece desligado se estava parado. As configurações, o histórico e a lista **Fora do Vigia** são preservados.

O Vigia faz uma nova leitura. Se a reativação automática estava em contagem, o prazo completo começa de novo após confirmar todas as contas incluídas com PvP inativo. Comandos manuais interrompidos não são repetidos. Pedidos já enviados ao jogo continuam válidos. Ao fechar pelo **X** ou por **Sair do Vigia** e abrir depois, o bot começa desligado e respeita a lista **Fora do Vigia**.

## Bandeja do Windows

Em **Bandeja**, use **Ocultar agora** ou marque **Ocultar ao minimizar**. Essa preferência fica salva em `bandeja.ini` e vem desligada. Ocultar mantém o bot e a contagem no estado atual. Passe o mouse sobre a coruja para ver o estado e o tempo restante. Se necessário, abra a seta junto ao relógio do Windows.

Clique na coruja para restaurar a janela. Com o botão direito, escolha **Abrir Vigia**, **Reiniciar Vigia** ou **Sair do Vigia**. Abrir o executável de novo também recupera a janela. O **X** fecha o programa.

## Reativação automática

1. Na faixa **Reativação automática do PvP**, clique na chave até aparecer **Ligada**. A opção começa desligada, com **30 minutos**. Use **−** e **+** para ajustar um minuto por vez ou digite de 1 a 1440 minutos. **Enter** ou sair do campo confirma o valor. **Esc** cancela a edição. Enquanto houver uma edição pendente, o Vigia aguarda para reativar. A preferência e o tempo ficam em `preferencias.ini`, na pasta de dados.
2. Clique em **Ligar bot**. A contagem começa quando o Vigia identifica os personagens e confirma o PvP inativo em todas as janelas incluídas. Isso inclui o desligamento manual e o automático. Se todas já estiverem inativas, o tempo conta a partir dessa primeira confirmação.
3. Acompanhe o tempo restante na própria faixa da opção. Ao fim do prazo, o Vigia alterna as janelas e confere o nome e o botão de ativação em cada uma. O histórico identifica os pedidos pela origem **Temporizador**. Após a reativação, outros jogadores com o modo ligado podem atacar os personagens.

Se uma leitura estiver incerta, a ativação aguarda a confirmação. Mantenha os clientes visíveis ou maximizados, com as espadas disponíveis. Mudanças nas contas abertas, no tempo escolhido ou uma nova desativação reiniciam o prazo. Se uma conta voltar ao PvP ativo antes do prazo, a contagem recomeça quando todas estiverem inativas outra vez.

Para cancelar só a reativação, clique na chave até aparecer **Desligada**. **Parar bot** ou **F8** também encerram a contagem. O tempo restante não é salvo ao fechar o programa. A cada ciclo há uma rodada de ativação. Se alguma janela não confirmar o pedido, confira o histórico e use **Ativar PvP em todas** quando o jogo estiver disponível.

## Histórico de PvP

A aba **Histórico de PvP** mostra até 300 registros recentes, com data, hora, personagem, ação, origem e resultado. O botão **Abrir arquivo de log** abre o histórico completo em `historico-pvp.txt`, armazenado na pasta de dados. Os registros são preservados ao fechar o programa. Quando o nome estiver indisponível, a lista mostra o PID.

**Manual** indica uma ação solicitada pelos botões. **Automática** identifica uma resposta a uma morte PvP. **Temporizador** identifica a reativação após o prazo configurado. **Observada** indica uma mudança percebida em duas leituras consecutivas das espadas, sem atribuir sua causa. Falhas, interrupções e pedidos pendentes aparecem separados das confirmações. Uma janela que já estava no estado solicitado não gera uma alteração duplicada.

A aba **Atividade do bot** mostra o diagnóstico e as tentativas de leitura da execução atual.

## Comandos manuais

Os dois botões funcionam com a proteção ligada ou desligada. Cada clique inicia uma rodada, sem esperar por uma morte. O programa alterna as janelas e usa o mouse. Aguarde o resumo na área **Atividade** antes de mover o cursor.

- **Ativar PvP em todas** solicita a ativação nas janelas inativas. Preserva as que já estão com PvP ativo. Outros jogadores em modo PvP poderão atacar seus personagens.
- **Desativar PvP em todas** solicita o desligamento nas janelas ativas e preserva as inativas. Se houver contagem de combate, o Vigia aguarda a liberação em cada janela.

O Vigia só confirma a pergunta que corresponde ao comando escolhido. A área **Atividade** mostra cada resultado e o total de janelas alteradas, já no estado pedido ou sem confirmação. Se uma janela não pôde ser lida, confira o painel no jogo e repita o comando quando estiver visível. **F8** interrompe a operação e a proteção, sem desfazer pedidos já enviados.

Os comandos manuais mantêm o estado da proteção automática. Se uma morte PvP for confirmada enquanto um comando manual estiver na fila, o desligamento automático tem prioridade. Uma ativação manual substitui as próximas tentativas locais de desligamento, mas não cancela pedidos que o servidor já recebeu.

## Durante a contagem de combate

Quando você solicita a desativação ou o Vigia confirma uma morte PvP, ele mantém aberto o painel que mostra **Em combate PvP** e **Desativar em 8 s**, por exemplo. Enquanto isso, continua atendendo as outras janelas. Ativar o modo ou entrar em combate por si só não inicia um pedido de desligamento.

O Vigia consulta as imagens das janelas em espera e, quando **Desativar Modo PvP** reaparece, volta à janela e verifica o botão outra vez antes do clique. Se a contagem reiniciar, a espera continua, mesmo que já tenham passado dez segundos. Pedidos já aceitos pelo servidor não recebem outro clique.

Deixe os painéis visíveis no jogo e evite mover o mouse durante a operação. As janelas liberadas ao mesmo tempo são atendidas uma por vez. Pressione **F8** para cancelar a espera.

## Como usar a proteção automática

1. Entre no jogo com os personagens desejados. Mantenha as janelas em modo janela ou maximizadas, com as espadas visíveis. Deixe os avisos de PvP habilitados.
2. Abra **VigiaPvP.exe**. O diagnóstico inicial só lê as imagens e verifica o acesso ao log. O botão **Diagnóstico sem cliques** testa também se cada jogo pode receber o foco.
3. Clique em **Ligar bot**. O programa alterna as janelas, clica no ícone das espadas, lê o nome e o contador **Mortes** e tenta fechar os painéis que abriu. Aguarde a contagem de janelas identificadas. Evite mover o mouse durante a troca.
4. Deixe o Vigia aberto. Pode minimizar a janela do Vigia. Novos clientes são procurados a cada três segundos. O contador de referência vale apenas para esta execução.
5. Pressione **F8** ou **Parar bot** para interromper. Parar não cancela pedidos já enviados ao servidor. Uma janela aberta durante a interrupção pode continuar aberta.

## Como decide

- Cada pasta de jogo fornece um arquivo `Logs\premium_client.txt`. O programa começa no fim do arquivo e acompanha as linhas novas de `[sempre:passive_chamada]` com `vida=0`. Uma linha isolada não informa quem atacou.
- A comparação usa o mesmo processo, janela e nome de personagem. O sinal principal é vida zero com aumento de uma unidade em **Mortes**. Se o contador estiver ilegível, exige vida zero e um aviso novo no formato “Jogador derrotou Personagem”, com o personagem como vítima.
- Se o log ficar em silêncio, um aviso visual novo precisa ser confirmado pelo aumento de uma unidade no contador. A leitura em segundo plano depende de o cliente fornecer imagem. Uma janela minimizada pode não fornecer avisos visuais.
- A leitura usa o OCR local do Windows e as três capturas de referência da pasta `assets`, incorporadas ao executável. O Vigia não grava a tela nem modifica os arquivos do jogo. O envio de dados para a licença está descrito em **Ativação**.

## Resultado por jogo

- **PvP inativo** ou **desativação confirmada** indica que o Vigia reconheceu o estado desligado. O botão para desligar só recebe um clique se o texto **Desativar Modo PvP** corresponder à referência. Um diálogo exige a pergunta de desativação e botões reconhecíveis de confirmação e cancelamento.
- **Pedido pendente** indica que o servidor ainda decide quando encerrar o modo. **Sem confirmação** significa que o estado solicitado não pôde ser verificado. No desligamento automático, o programa faz mais duas rodadas de verificação, após cerca de 6 e 28 segundos adicionais. Não repete um pedido cujo envio já pode ter ocorrido.
- **Janela indisponível**, **sem foco** ou **botão não reconhecido** pode significar jogo minimizado, tela de retorno bloqueando o painel, mudança de interface ou outra janela sobre o jogo. Para essas falhas anteriores ao envio há tentativas limitadas. Consulte a atividade e verifique no jogo as pendências.
- Na desativação, quando o modelo visual do botão falha, o Vigia exige duas leituras de **Desativar Modo PvP** sem comando contrário. Ele verifica o botão de novo antes do clique. O histórico distingue falhas de foco, captura de imagem, localização das espadas, abertura do painel e leitura do botão.
- Se uma leitura inicial falhar com o bot ligado, ele tenta de novo nas janelas incompletas após 2, 5, 12 e depois 30 segundos entre tentativas. Com o bot desligado, **Ler personagens** confere os nomes e repete a tentativa só nas janelas incompletas.

## Limites e testes

O programa pressupõe que **Mortes** no painel seja o contador de mortes PvP. O arquivo observado depende de um efeito passivo. Se o cliente deixar de registrar vida zero e nenhum aviso da derrota aparecer, a morte pode passar despercebida. Não há garantia de desativação imediata em combate.

A leitura dos painéis e dos ícones foi conferida em quatro janelas reais. Os testes de mudança de estado e de combate usam imagens de referência e janelas simuladas. A atualização da interface foi verificada sem alterar o PvP dos personagens.

O código-fonte está em `src`. Para recompilar e executar os testes, execute `.\compilar.ps1 -Testes` na raiz do projeto. A compilação incorpora a fonte Plus Jakarta Sans ExtraBold e a licença OFL da pasta `assets\fonts`. O executável exige Windows x64 com .NET Framework e OCR do Windows.
