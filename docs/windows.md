# Creamyscroller no Windows

App de bandeja para Windows 10 e 11 com interface completa de configuração, aplicada ao vivo.

## Instalação

1. Baixe `creamyscroller-windows-x64.zip` na [última release](https://github.com/Lobbyboya/creamyscroller/releases/latest).
2. Extraia num lugar fixo, por exemplo `%LOCALAPPDATA%\Programs\Creamyscroller\`.
3. Abra o `Creamyscroller.exe`. A janela de configurações aparece e o ícone fica na área de notificação.
4. Em **Sistema → Iniciar com o Windows**, ative para abrir junto com o sistema.

O executável da release já inclui o runtime do .NET; não precisa instalar nada.

## Uso

- **Clique no ícone**: ativa ou pausa (configurável).
- **Duplo clique**: abre as configurações.
- **Ctrl + Alt + Shift + S**: atalho global para ativar ou pausar (configurável).
- Abrir o `.exe` de novo traz a janela de configurações da instância que já está rodando.

## Abas de configuração

| Aba | O que tem |
|---|---|
| **Rolagem** | presets, perfil padrão e **perfis por aplicativo**, passo, duração, aceleração, curva com gráfico ao vivo, inversão, eixo horizontal, granularidade mínima |
| **Comportamento** | Shift = horizontal, Ctrl/Alt/Win com rolagem nativa, teclas de velocidade (inclui botões laterais do mouse), parar ao clicar ou ao sair da janela, ignorar touchpad e entrada de outros programas, taxa de quadros |
| **Aplicativos** | lista negra ou branca, captura da janela sob o cursor, desativar em tela cheia |
| **Sistema** | iniciar com o Windows, ícone e notificações, atalho global, exportar, importar e restaurar, log de diagnóstico |
| **Teste** | área de rolagem com contador de eventos por segundo e o motivo de cada decisão, em qualquer programa |

A configuração fica em `%APPDATA%\Creamyscroller\settings.json`. Quem vem da versão anterior (FluidScroll)
tem a configuração importada automaticamente.

## Taxa de atualização

No modo **Automático**, cada rolagem é animada na taxa do monitor onde o cursor está. Com um monitor de 180 Hz e
outro de 144 Hz, cada um recebe o seu ritmo. As medições mostraram intervalos de 5,54 ms ± 0,2 ms a 180 Hz. O
modo V-Sync (DWM) existe como opção experimental: em testes ele foi menos regular.

## Limitações

- Janelas de programas abertos **como administrador** não recebem a rolagem injetada (proteção UIPI do Windows).
  Rode o Creamyscroller como administrador, ou coloque esses apps na lista negra.
- Alguns programas antigos e jogos tratam qualquer evento de roda como um clique inteiro e rolam rápido demais.
  Use a lista negra, ou um perfil de app com **Granularidade mínima = 120**.
