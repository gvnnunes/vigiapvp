## 1.0.15

- Nas desativações, o Vigia registra quando observa o fim da contagem de combate, quando reconhece o botão e quando envia o clique. O intervalo aparece em milissegundos.
- O registro informa se o Vigia estava minimizado ou na bandeja. Se o botão já estava disponível, a medição começa na leitura do botão.
- Consulte os horários em Atividade do bot ou passe o mouse sobre o resultado no histórico de PvP. A opção Copiar registro também inclui os detalhes.

## 1.0.14

- Ao terminar a contagem de combate, o Vigia procura o botão Desativar Modo PvP em vários quadros consecutivos, sem fechar o painel durante a transição.
- Quando reconhece o botão, o Vigia confere o personagem e os avisos de combate ou de pedido pendente antes de clicar.
- O mecanismo de foco continua igual ao da 1.0.13.

## 1.0.13

- O Vigia voltou a usar o método de foco da 1.0.9. Quando o primeiro pedido falha, ele tenta trazer a janela do jogo para a frente pelo UI Automation do Windows.
- A leitura dos botões e o acompanhamento de várias contas em combate seguem como na 1.0.12.

## 1.0.12

- Com o Vigia minimizado, as tentativas de trazer o jogo para a frente são mais curtas. O clique continua exigindo que a janela certa esteja em primeiro plano.
- Se uma conta continua em combate ou demora a responder, o Vigia acompanha as outras e dá prioridade às desativações pendentes.
- O Vigia voltou a aceitar o texto claro de Ativar Modo PvP como na 1.0.9 e aguarda o botão Desativar aparecer no painel após a contagem de combate.

## 1.0.11

- Ao ativar o PvP, o Vigia aguarda o botão ficar legível no painel aberto e confere novamente o personagem antes de clicar.
- O reconhecimento do botão aceita o ícone de energia junto ao texto e palavras que o Windows leu em blocos separados.
- O histórico diferencia uma falha de leitura de um clique bloqueado por mudança de imagem ou de foco.

## 1.0.10

- Em Morte PvP, escolha entre desativar todos os personagens incluídos e desativar só quem morreu. O Vigia salva a escolha neste computador.
- Com a reativação automática individual, cada personagem tem seu próprio contador na coluna Reativar em. Passe o mouse sobre a coluna para ver o horário da última leitura.
- O modo Desativar todos continua usando um único prazo, que começa quando todas as contas estão com o PvP inativo.
- O prazo padrão de reativação passa a ser de 15 minutos. Intervalos já salvos são mantidos.

## 1.0.9

- Abra Histórico para consultar falhas, copiar os detalhes técnicos e ver o log de PvP e a atividade da sessão. A opção Reiniciar continua no menu da bandeja.
- Depois de atualizar, o Vigia reforça a exibição das janelas de abertura quando o Windows mantém o jogo em primeiro plano.
- O Vigia compara a leitura do painel com a do nome isolado para evitar letras extras no início do nome.
- Passe o mouse sobre a coluna Situação para saber o que cada mensagem significa.
- Se o aplicativo fechar inesperadamente, o Vigia salva um relatório técnico e tenta enviá-lo ao painel na próxima abertura, após validar a licença. O relatório não inclui imagens, mensagens do jogo nem nomes de personagens.

## 1.0.8

- Mesmo com várias versões pendentes, o Vigia instala a mais recente com um único download e um único reinício.
- Após a atualização, você vê as novidades de cada versão em uma só janela.
- O Vigia volta ao primeiro plano ao reiniciar após a atualização.

## 1.0.7

- O mapa fica aberto durante o monitoramento. O Vigia só usa M quando precisa ler o painel de um personagem, inclusive para conferir uma possível morte, ou ativar ou desativar o PvP.
- Ao ligar o bot, o Vigia aproveita leituras completas feitas nos últimos 30 segundos na mesma sessão. Se o log mudou ou houver dúvida sobre uma janela, o Vigia confere novamente os painéis afetados.
- A contagem para reativar o PvP continua enquanto o mapa estiver aberto.

## 1.0.6

- Quando o mapa expandido esconde o botão PvP, o Vigia usa a tecla M para voltar ao minimapa e procura o botão novamente.
- A verificação funciona por janela durante a leitura dos personagens, o monitoramento e os comandos de PvP. O Vigia confere a imagem e o foco antes de enviar a tecla.

## 1.0.5

- A reconexão com o servidor de licenças agora é silenciosa.
- O bot mantém o monitoramento, os comandos e o temporizador durante falhas de conexão em uma sessão já validada.

## 1.0.4

- Se o servidor de licenças ficar indisponível, o Vigia mantém a sessão já validada e o bot continua funcionando sem pedir a chave de novo.
- O Vigia tenta reconectar em segundo plano a cada 15 segundos e envia os nomes pendentes quando o servidor volta.
- Ao abrir o aplicativo, se o servidor estiver fora do ar, o Vigia aguarda e tenta validar a chave salva automaticamente.

## 1.0.3

- Ao abrir o Vigia, você também pode escolher se quer ler os personagens.
- Na abertura normal, a leitura identifica os personagens e confere o PvP sem ligar o bot.
- Se escolher “Agora não”, você pode usar “Ler personagens” mais tarde.

## 1.0.2

- O Vigia verifica se há atualizações ao abrir e a cada 5 minutos.
- Ao reiniciar, o Vigia pergunta se você quer ler os personagens antes de alternar as janelas do jogo.
- Se o bot estava ligado, confirme a leitura para retomar a proteção. Se escolher “Agora não”, o bot ficará desligado.

## 1.0.1

- A versão instalada agora aparece em destaque ao lado do nome Vigia PvP.
- Use “Verificar atualizações” quando quiser, inclusive para retomar uma atualização que você adiou.
- Se o servidor de licenças ficar indisponível, use “Tentar a mesma chave” para validar novamente sem precisar digitá-la.

## 1.0.0

- O Vigia avisa quando uma nova versão estiver disponível. Você decide quando instalar.
- A atualização exibe o progresso e reabre o aplicativo com suas preferências.
- As notas da nova versão aparecem na primeira abertura após a atualização.
- A lista de personagens permite ativar ou desativar o PvP de uma conta e manter personagens fora do Vigia pelo nome.
- O painel administrativo mostra o horário de Brasília, tem um atalho para as chaves e permite trocar a senha com pelo menos 10 caracteres.
