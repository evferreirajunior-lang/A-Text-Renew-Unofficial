# A-Text Renew Unofficial

Editor de textos de ROMs de Game Boy Advance para Windows. Esta versão independente parte da reconstrução do Advance-Text 3.1.1. Mantém a interface clássica e inclui correções de busca e gravação.

## Versão em desenvolvimento

A branch `main` contém a **3.2.1 em desenvolvimento**. Consulte o [histórico de alterações](CHANGELOG.md). Para obter o código da versão publicada, use a [tag v3.2.0](https://github.com/evferreirajunior-lang/A-Text-Renew-Unofficial/tree/v3.2.0).

### Config → Idioma

Mantenha `Lang` e `ini` ao lado de `Advance-Text.exe`. A primeira abertura usa português do Brasil. Escolha **English (US)** ou **Português (Brasil)** no menu para mudar a interface. O editor salva a seleção em `language.cfg` na mesma pasta do executável. É preciso ter permissão de escrita nessa pasta.

Os catálogos UTF-8 `Lang/pt-BR.lang` e `Lang/en-US.lang` usam uma entrada por linha. Edite apenas o texto depois do primeiro sinal de igualdade e mantenha os marcadores de formatação. Se a tradução estiver ausente ou inválida, a interface tem uma reserva em inglês. O idioma da interface é independente da tabela de caracteres da ROM.

### Espaço livre

O editor só aceita sequências contíguas de `FF` para expandir ou realocar texto e inserir scripts. A busca usa `FreeSpaceOffset` em `ini/settings.ini`, em decimal, com a primeira posição do arquivo numerada como 1. O editor continua protegendo os intervalos conhecidos e as referências identificadas. Mesmo uma área preenchida com `FF` pode pertencer a dados sem referências conhecidas. Trabalhe com cópias e confira o endereço inicial antes de gravar.

### Live-Update na 3.2.1

Salve as edições antes de iniciar a atualização em **Config → Atualização** (em inglês, **Config → Live-Update**). A instalação depende de confirmação e de uma versão estável superior. O editor verifica o tamanho e o SHA-256 do pacote, substitui apenas o executável e reinicia. A cópia anterior fica em um arquivo `.bak`. Os INIs, a pasta `Lang` e a preferência de idioma permanecem no lugar. Reabra a ROM após o reinício.

## Baixar e abrir a versão 3.2.0

1. Baixe [A-Text-Renew-Unofficial-3.2.0-win-x86.zip](https://github.com/evferreirajunior-lang/A-Text-Renew-Unofficial/releases/download/v3.2.0/A-Text-Renew-Unofficial-3.2.0-win-x86.zip).
2. Extraia o ZIP inteiro em uma pasta nova com permissão de gravação. O pacote inclui `Advance-Text.exe` e a pasta `ini` com 17 arquivos. Mantenha os dois juntos.
3. No Windows com .NET Framework 4.8, abra `Advance-Text.exe`. O editor é x86 e também funciona no Windows de 64 bits.

Se já usa uma versão anterior, faça uma cópia de seus INIs antes de trocar de pasta. Eles podem conter os endereços dos seus textos. A distribuição não inclui ROMs.

## Atualizações na 3.2.0

Em **Tools → Live-Update**, clique em **Check**. O editor consulta a [última versão estável publicada no GitHub](https://github.com/evferreirajunior-lang/A-Text-Renew-Unofficial/releases/latest). A consulta é manual. Se houver uma versão mais recente, o editor pede confirmação e permite escolher onde salvar o ZIP. Ele verifica o tamanho e o SHA-256 informados pelo GitHub. A instalação é manual. O programa não substitui arquivos existentes nem envia sua ROM ou os INIs na consulta.

Para futuras publicações, use uma tag estável `vX.Y.Z`, faça a versão do executável corresponder a ela e anexe `A-Text-Renew-Unofficial-X.Y.Z-win-x86.zip` antes de publicar. O atualizador ignora rascunhos e pré-lançamentos.

## Código-fonte e verificação

O repositório inclui os 13 arquivos C#, os dois catálogos de idioma, a tabela de caracteres e os 119 recursos gráficos. Os manifestos `SHA256SUMS`, `recursos-locais.sha256` e `configuracoes.sha256` permitem verificar as entradas da compilação e os INIs. O executável do primeiro release tem SHA-256 `1cd2509ebb97fade3f59f9fe42cb4c188b51678e0ae6f72518c9faee30af4979`. O hash do ZIP é `b2597cf56d06524302638c6fd57e8c7148bc6456cfac317be2e83aa00ef9b80e`. Recompilações podem produzir outro hash devido aos metadados do compilador.

## Compilação no Windows

1. Baixe o repositório completo e extraia o ZIP, ou clone a branch `main`. Use uma pasta separada das suas edições.
2. Confira se o compilador do .NET Framework 4 está em `%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe`.
3. Abra o PowerShell 7 na raiz do projeto e execute

   ```powershell
   .\compilar.ps1
   ```

4. O editor estará em `bin\Advance-Text.exe`, ao lado das pastas `ini` e `Lang`. Mantenha os três juntos. Confira se o índice corresponde à ROM antes de salvar.

O parâmetro `-Testes` do script original depende da bancada de desenvolvimento e não faz parte da compilação descrita aqui.

## Uso e limites

Trabalhe com cópias de segurança da ROM e do índice INI. A identificação de tabelas de ponteiros depende de padrões nos dados. Verifique os endereços antes de editar, sobretudo em ROMs modificadas.

Uma quebra digitada na busca encontra FA ou FE. Duas quebras podem encontrar FB ou duas quebras simples. Para exigir bytes específicos, use `[&HFA]`, `[&HFE]` e `[&HFB]`.
