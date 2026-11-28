# Creamyscroller no Linux

Daemon leve que deixa a roda de qualquer mouse com rolagem suave no estilo macOS. Funciona no **Wayland e no X11**
(KDE Plasma, GNOME, Hyprland, Sway, Xfce…), porque atua no nível do kernel, abaixo do compositor.

## Como funciona

1. O daemon abre os mouses em `/dev/input/event*` e pega posse exclusiva deles (`EVIOCGRAB`).
2. Para cada mouse ele cria um **gêmeo virtual** via `/dev/uinput`, com o mesmo nome e IDs. Por isso as
   configurações do seu desktop (aceleração do ponteiro, rolagem natural do KDE) continuam valendo.
3. Movimento e botões são repassados **sem alteração e no mesmo quadro**, sem atraso perceptível.
4. Cada clique da roda vira uma animação de eventos `REL_WHEEL_HI_RES`, emitidos na taxa do monitor. O libinput,
   o Firefox, o Chromium, GTK4 e Qt6 desenham esses eventos como rolagem suave. Clientes antigos continuam
   recebendo `REL_WHEEL` a cada 120 unidades, exatamente como faria um mouse de alta resolução de verdade.
5. Se o daemon parar ou travar, o kernel solta o mouse físico na hora. Você nunca fica sem mouse.

Touchpads não são afetados: eles já têm rolagem suave pelo libinput.

## Instalação

### CachyOS / Arch: pacote (recomendado)

```bash
sudo pacman -S --needed base-devel git dotnet-sdk
git clone https://github.com/Lobbyboya/creamyscroller.git
cd creamyscroller/packaging/arch
makepkg -si
systemctl --user enable --now creamyscroller
```

O pacote instala:

| Arquivo | Para quê |
|---|---|
| `/usr/bin/creamyscroller` | o programa (binário único, já inclui o runtime .NET) |
| `/usr/lib/udev/rules.d/60-creamyscroller.rules` | permissão via `uaccess` para o usuário da sessão ativa |
| `/usr/lib/modules-load.d/creamyscroller.conf` | carrega o módulo `uinput` no boot |
| `/usr/lib/systemd/user/creamyscroller.service` | serviço do usuário |

Para atualizar: `git pull` e `makepkg -si` de novo, depois `systemctl --user restart creamyscroller`.

### Qualquer distro: install.sh

```bash
git clone https://github.com/Lobbyboya/creamyscroller.git
cd creamyscroller
./install.sh               # usa o binário da release, ou compila se houver .NET SDK
./install.sh --from-source # força compilar
./install.sh --download    # força baixar a release
```

O script instala em `~/.local/bin`. Ele pede `sudo` só para três coisas: a regra udev, o módulo `uinput` e
recarregar o udev. Para remover: `./uninstall.sh` (ou `./uninstall.sh --purge` para apagar a configuração também).

### Permissões: por que não usar o grupo `input`

A regra udev usa `TAG+="uaccess"`: o systemd-logind concede acesso aos mouses, aos teclados e ao `/dev/uinput`
**somente ao usuário logado na sessão local ativa**, e retira o acesso quando você sai. Não precisa fazer logout
nem reiniciar depois de instalar. É mais seguro que pôr o usuário no grupo `input`, que dá acesso permanente para
qualquer processo.

O daemon lê os teclados **apenas** para saber se Ctrl, Alt, Shift ou Super estão pressionados (Ctrl + roda = zoom
nativo). Ele nunca toma posse do teclado nem registra teclas. Se preferir não dar esse acesso, remova a última
linha da regra udev. Nesse caso o atalho Ctrl + roda passa a ser suavizado como uma rolagem normal.

## Linha de comando

```
creamyscroller run [-v]         daemon (o systemd usa este); -v registra cada decisão
creamyscroller status           estado do serviço e resumo da configuração
creamyscroller devices          lista dispositivos e quais serão suavizados
creamyscroller doctor           verifica uinput, regra udev, permissões, taxa do monitor
creamyscroller preset [nome]    aplica um preset; sem nome, lista os presets
creamyscroller set <chave> <v>  altera uma opção (o daemon recarrega sozinho)
creamyscroller get              mostra a configuração
creamyscroller enable | disable | toggle
```

Exemplos:

```bash
creamyscroller preset macos
creamyscroller set profile.reverseVertical true     # rolagem "natural"
creamyscroller set profile.animationTimeMs 750      # deslize mais longo
creamyscroller set fastKey MouseSide                # segurar o botão lateral = rolar ×3
creamyscroller set excludeDevices '["Logitech MX"]' # deixar um mouse de fora
creamyscroller set frameRate 165                    # fixar a taxa de animação
```

### Atalho para pausar (KDE Plasma)

Configurações do Sistema → Teclado → Atalhos → **Adicionar novo → Comando**, com o comando
`creamyscroller toggle` e a tecla que preferir. Com o `libnotify` instalado, aparece uma notificação.

## Configuração

Arquivo: `~/.config/creamyscroller/config.json`. Ele é recarregado automaticamente ao salvar e aceita
comentários `//`. Referência completa em [configuracao.md](configuracao.md). Valores padrão:

```jsonc
{
  "Enabled": true,
  "Profile": {
    "StepSize": 95,             // unidades por clique (120 = um clique padrão)
    "AnimationTimeMs": 600,
    "AccelerationDeltaMs": 90,  // cliques mais próximos que isso aceleram
    "AccelerationMax": 6,
    "Easing": "EaseOutQuint",   // Pulse, EaseOutCubic, EaseOutQuint, EaseOutExpo, EaseOutCirc, Linear
    "PulseScale": 4,
    "ReverseVertical": false,
    "ReverseHorizontal": false,
    "SmoothHorizontal": true,
    "HorizontalMultiplier": 1,
    "MinChunk": 1
  },
  "PassThroughCtrl": true,
  "PassThroughAlt": false,
  "PassThroughSuper": true,
  "PassThroughHighResolution": true,
  "FastKey": "None", "FastMultiplier": 3,
  "SlowKey": "None", "SlowMultiplier": 0.33,
  "StopOnClick": true,
  "FrameRate": 0,               // 0 = detectar
  "LibinputCompensation": true,
  "LibinputThreshold": 60,
  "IncludeDevices": [],
  "ExcludeDevices": [],
  "Verbose": false
}
```

### Taxa de atualização

Com `FrameRate: 0`, o daemon pergunta ao compositor (`hyprctl`, `kscreen-doctor`, `wlr-randr` ou `xrandr`) e usa
a **maior** taxa entre os monitores conectados. Confira com `creamyscroller doctor`. Se a detecção falhar,
fixe o valor: `creamyscroller set frameRate 180`.

### Compensação do libinput

O libinput segura a entrada de alta resolução da roda até acumular cerca de meio clique (60 unidades), para
ignorar toques acidentais em rodas livres. Sem compensação, isso atrasaria o início de cada animação em cerca de
100 ms. Com `LibinputCompensation: true` (padrão), o primeiro quadro de uma rolagem nova entrega essas 60
unidades de uma vez, e o restante do deslize é encurtado na mesma medida, então a distância total continua exata.
Se usar algo sem libinput, desligue: `creamyscroller set libinputCompensation false`.

## Solução de problemas

| Sintoma | O que fazer |
|---|---|
| Nada muda ao rolar | `creamyscroller doctor`, depois `journalctl --user -u creamyscroller -n 50` |
| "Sem permissão para /dev/input/…" | regra udev ausente ou sessão não ativa: rode o `install.sh` (ou reinstale o pacote) e `sudo udevadm trigger` |
| `/dev/uinput` não existe | `sudo modprobe uinput` |
| Mouse "não é suavizado" | `creamyscroller devices` mostra se ele foi detectado ou se foi filtrado |
| Configuração do mouse no KDE sumiu | o mouse virtual tem o mesmo nome; reabra as configurações de mouse e reaplique |
| Um app rola rápido demais | aumente `profile.minChunk` (ex.: 120) ou exclua o mouse e use o app sem suavização |
| Quero ver cada decisão | `systemctl --user stop creamyscroller && creamyscroller run -v` |

## Desinstalar

- Pacote: `sudo pacman -R creamyscroller` e `systemctl --user disable --now creamyscroller`
- Script: `./uninstall.sh` (`--purge` apaga a configuração)
