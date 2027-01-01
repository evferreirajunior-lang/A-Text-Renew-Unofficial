# A-Text Renew Unofficial

Projeto independente e não oficial baseado no Advance-Text. Versão 3.2.0 para Windows.

Editor de textos de ROMs de Game Boy Advance, desenvolvido em C# com Windows Forms. A versão 3.2.0 parte da reconstrução independente da 3.1.1 e corrige falhas de busca, codificação e gravação.

## O que está incluído

Os dez arquivos C# do editor, a tabela de caracteres e o script de compilação correspondem à compilação local `DBE955C5`. O arquivo `SHA256SUMS` identifica cada um desses 12 arquivos. A referência do executável usado nos testes é `dbe955c5046a48d3986eb9d84956b040ed8b33d1c5a6bdda27f70d7ca92bba7c`. Uma recompilação pode gerar outro hash.

Esta distribuição contém o código. Os gráficos, as configurações de uso, as ROMs, o programa original e a bancada privada de testes ficam de fora.

## Compilação no Windows

1. Use o Windows com PowerShell e o compilador C# x86 do .NET Framework 4 no diretório `%WINDIR%\Microsoft.NET\Framework\v4.0.30319`.
2. Coloque os 119 recursos gráficos de uma cópia local compatível em `src\arte`. A lista `recursos-locais.sha256` contém os nomes e hashes esperados, inclusive o ícone. O script exige esses arquivos para compilar.
3. Na raiz do projeto, execute no PowerShell

   ```powershell
   .\compilar.ps1
   ```

4. O executável será criado em `bin\Advance-Text.exe`. Para usar o programa, copie a pasta `ini` de uma instalação compatível para `bin\ini`. Confira se o índice corresponde à ROM que será editada.

O parâmetro `-Testes` do script original depende da bancada de desenvolvimento e não faz parte da compilação descrita aqui.

## Uso e limites

Trabalhe com cópias de segurança da ROM e do índice INI. A identificação de tabelas de ponteiros depende de padrões nos dados. Verifique os endereços antes de editar, sobretudo em ROMs modificadas.

Uma quebra digitada na busca encontra FA ou FE. Duas quebras podem encontrar FB ou duas quebras simples. Para exigir bytes específicos, use `[&HFA]`, `[&HFE]` e `[&HFB]`.

Na validação local da compilação de referência, passaram 323 casos do motor e 85 da interface em cópias isoladas. A validação não incluiu execução do jogo em emulador.
