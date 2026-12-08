# Changelog

## [1.0.2] - 2026-12-08

### Linux
- Corrige a permissão de leitura de mouses e teclados: a regra udev rodava antes de o udev identificar os
  dispositivos. Ela agora se chama `70-creamyscroller.rules`.

## [1.0.1] - 2026-11-28

### Licença
- O projeto passa a ser distribuído sob a **GNU GPL v3 ou posterior** (antes: MIT), para garantir que o
  Creamyscroller e qualquer derivado continuem software livre.
- Avisos legais da GPL na interface do Windows (aba Sistema) e no `creamyscroller --help`/`version` do Linux.
- Cabeçalhos SPDX em todos os arquivos de código.

## [1.0.0] - 2026-11-28

Primeira versão pública.

### Windows
- App de bandeja com hook global de mouse e injeção de rolagem suave.
- Interface com 5 abas, aplicada ao vivo: presets, perfis por aplicativo, 6 curvas com gráfico, aceleração,
  inversão, eixo horizontal, teclas de velocidade, lista negra ou branca, tela cheia, atalho global,
  exportar e importar, área de teste e diagnóstico.
- Animação na taxa do monitor sob o cursor, com timer de alta resolução (testado a 180 Hz e 144 Hz).
- Importa automaticamente a configuração da versão anterior (FluidScroll).

### Linux
- Daemon `creamyscroller` (evdev + uinput) para Wayland e X11, com espelho de cada mouse e rolagem
  `REL_WHEEL_HI_RES`.
- CLI: `run`, `status`, `devices`, `doctor`, `preset`, `set`, `get`, `enable`, `disable`, `toggle`.
- Configuração JSON recarregada ao vivo, detecção da taxa de atualização (hyprctl, kscreen-doctor, wlr-randr,
  xrandr), compensação do acúmulo do libinput.
- Permissões via `uaccess` (sem grupo `input`), serviço systemd do usuário, `install.sh` e PKGBUILD para
  CachyOS e Arch.

### Núcleo
- Preset padrão **macOS**: curva quíntica de 600 ms, passo 95, aceleração até ×6.
- Assentamento no fim do deslize (sem "rastejo" de 1 px em monitores de alta taxa).
