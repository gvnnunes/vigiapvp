# Vigia PvP

Aplicativo para Windows x64 que acompanha o modo PvP dos personagens no AesirTale. Ele usa as imagens dos painéis, o OCR local do Windows e o log do jogo para identificar mortes e coordenar as janelas incluídas.

**[Baixar o Vigia PvP](https://github.com/gvnnunes/vigiapvp/releases/latest/download/VigiaPvP.exe)** · [Versões e novidades](https://github.com/gvnnunes/vigiapvp/releases) · [Manual](LEIA-ME.md)

## Comece por aqui

1. Salve o executável em uma pasta onde seu usuário possa atualizar arquivos.
2. Abra o Vigia e informe uma chave ativa. O servidor de licenças recebe a chave e os nomes dos personagens incluídos. O processamento das imagens e do log ocorre no computador.
3. Entre no jogo e clique em **Ligar bot** para identificar os personagens e monitorar mortes. **F8** interrompe a operação.

Use **Fora do Vigia** para excluir ou reincluir personagens. O aplicativo também tem comandos individuais e em grupo, reativação temporizada, histórico e opção de minimizar para a bandeja. O reconhecimento depende das imagens e dos registros que o cliente do jogo disponibiliza. Confira os resultados no jogo.

## Atualizações

Ao detectar uma versão estável mais recente, o Vigia oferece **Atualizar e reiniciar** e **Agora não**. Durante a instalação aparece uma barra de progresso. O aplicativo confere tamanho, SHA-256, produto e versão antes de substituir o executável. Na primeira abertura após a troca, ele exibe as novidades.

## Compilação

No Windows x64 com .NET Framework 4.8 e OCR em português, abra o PowerShell na raiz do repositório.

```powershell
.\compilar.ps1 -Testes
```

O comando produz `VigiaPvP.exe`. Para testar sem substituir um executável em uso, acrescente `-Preparar`. As imagens de referência ficam em `assets/`, junto da fonte [Plus Jakarta Sans e sua licença](assets/fonts/OFL-PlusJakartaSans.txt).

## Publicar uma versão

1. Ajuste `AssemblyVersion` e `AssemblyFileVersion` em `src/Version.cs`. Para publicar `v1.0.1`, por exemplo, use `1.0.1.0` nos dois campos.
2. Escreva as novidades em `NOTAS.md`, com um item por linha. Execute os testes e envie o commit para `main`.
3. Crie e envie a tag correspondente.

```bash
git tag v1.0.1
git push origin v1.0.1
```

O [fluxo de publicação](.github/workflows/release.yml) compila no Windows, confere a versão e anexa o executável à publicação. O Vigia consulta apenas versões estáveis desse repositório.

## Servidor de licenças

O [guia de instalação](servidor/INSTALAR.md) descreve o painel PHP e o banco SQLite. O servidor é atualizado separadamente. Somente o conteúdo de `servidor/public` deve ficar acessível pela web. Mantenha o banco, os dados de acesso e os arquivos de configuração locais fora do Git.
