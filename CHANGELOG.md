# Histórico de alterações

## 3.2.1 em desenvolvimento · ainda sem release

### Configuração e idiomas

- O botão **Tools** passou a se chamar **Config**. O menu mantém a atualização e a inserção de scripts de diálogo.
- **Config → Idioma** alterna entre português do Brasil e inglês dos Estados Unidos sem reabrir o editor. A escolha fica em `language.cfg` ao lado do executável. Os catálogos ficam na pasta `Lang`.
- A troca preserva o texto em edição, as entradas da ROM e os nomes dos índices INI.

### Gravação na ROM

- A expansão de texto e a busca de espaço para realocar textos e inserir scripts aceitam exclusivamente blocos contínuos de `FF`, inclusive em Emerald. A área liberada pela realocação também recebe `FF`.
- Um byte `00` interrompe o bloco. Ele continua a representar espaços e campos de comandos nos dados do jogo. Se faltar espaço seguro, a operação é recusada sem alterar a ROM ou o índice.
- O início da busca continua definido por `FreeSpaceOffset` em `ini/settings.ini`.

### Atualização e abertura

- Mediante confirmação, o Live-Update verifica o pacote da versão estável mais recente, instala o executável e reinicia o editor. Mantém os INIs e os arquivos de idioma, guarda uma cópia do executável anterior e prevê reversão em caso de falha na inicialização.
- A janela principal é centralizada e preparada antes da primeira exibição para evitar o deslocamento e o redesenho visível na abertura.

## 3.2.0

- Primeiro [release público](https://github.com/evferreirajunior-lang/A-Text-Renew-Unofficial/releases/tag/v3.2.0) baseado na reconstrução do Advance-Text 3.1.1.
- Correções de busca, codificação, referências e gravação de textos. Consulta manual de versões e download do pacote pelo GitHub.
