<p align="center">
  <img src="docs/assets/logo.svg" width="112" alt="Creamyscroller">
</p>

<h1 align="center">Creamyscroller</h1>

<p align="center">
  Rolagem suave, com inércia e aceleração no estilo macOS, para <b>Windows</b> e <b>Linux</b>.<br>
  Feito para monitores de alta taxa de atualização: anima no ritmo de cada monitor (144, 165, 180, 240 Hz…).
</p>

<p align="center">
  <a href="https://github.com/Lobbyboya/creamyscroller/actions/workflows/ci.yml"><img src="https://github.com/Lobbyboya/creamyscroller/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/Lobbyboya/creamyscroller/releases/latest"><img src="https://img.shields.io/github/v/release/Lobbyboya/creamyscroller?label=release" alt="Release"></a>
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET 10">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licen%C3%A7a-GPL--3.0--or--later-blue" alt="GPL-3.0-or-later"></a>
</p>

---

Uma roda de mouse comum rola em "degraus": cada clique pula ~100 px de uma vez. O Creamyscroller intercepta
esses cliques e transforma cada um em dezenas de passos pequenos, distribuídos no tempo com uma curva de
desaceleração. O resultado é a sensação de um trackpad de MacBook com qualquer mouse:

- **Resposta imediata**: o conteúdo começa a mover em ~17 ms.
- **Desaceleração por atrito**: a curva quíntica freia como no macOS e para de forma limpa, sem "rastejo" no final.
- **Aceleração forte em giros rápidos**: um giro rápido arremessa a página (até ×6), e um giro lento mantém a precisão.
- **Distância exata**: a soma dos passos é sempre igual à distância configurada, coberta por testes.

## Recursos

| | Windows | Linux |
|---|:---:|:---:|
| Presets (macOS, Suave clássico, Responsivo, Leitura longa) | ✅ | ✅ |
| 6 curvas de easing, passo, duração e aceleração ajustáveis | ✅ | ✅ |
| Rolagem "natural" (invertida) vertical e horizontal, cada uma separada | ✅ | ✅ |
| Animação na taxa do monitor (auto-detectada) | ✅ por monitor | ✅ maior taxa conectada |
| Ctrl + roda = zoom nativo; Alt/Win(Super) configuráveis | ✅ | ✅ |
| Teclas ou botões laterais para rolar mais rápido ou mais preciso | ✅ | ✅ |
| Parar a animação ao clicar | ✅ | ✅ |
| Não suavizar touchpads e rodas de alta resolução (já são suaves) | ✅ | ✅ |
| Perfis por aplicativo, lista negra ou branca, desativar em tela cheia | ✅ | — ¹ |
| Interface gráfica com área de teste e diagnóstico ao vivo | ✅ | CLI + JSON com recarga ao vivo |
| Atalho global para pausar e retomar | ✅ | via `creamyscroller toggle` |
| Funciona em Wayland e X11 (KDE, GNOME, Hyprland, Sway…) | — | ✅ |

¹ No Wayland não existe uma forma universal de saber qual janela está sob o cursor.

## Instalação

### Linux (CachyOS / Arch e outras com systemd)

**Opção 1: pacote Arch (recomendado no CachyOS)**

```bash
git clone https://github.com/Lobbyboya/creamyscroller.git
cd creamyscroller/packaging/arch
makepkg -si
systemctl --user enable --now creamyscroller
```

**Opção 2: script de instalação** (baixa o binário pronto, ou compila se o .NET SDK estiver instalado)

```bash
git clone https://github.com/Lobbyboya/creamyscroller.git
cd creamyscroller
./install.sh
```

**Opção 3: release pronta**: baixe `creamyscroller-linux-x64.tar.gz` em
[Releases](https://github.com/Lobbyboya/creamyscroller/releases/latest), extraia e rode `./install.sh`.

Depois:

```bash
creamyscroller doctor        # confere permissões e dispositivos
creamyscroller status
creamyscroller preset macos  # ou: classic, responsive, reading
```

Detalhes, configuração e solução de problemas estão em **[docs/linux.md](docs/linux.md)**.

### Windows 10/11

Baixe `creamyscroller-windows-x64.zip` em [Releases](https://github.com/Lobbyboya/creamyscroller/releases/latest),
extraia e abra o `Creamyscroller.exe`. O ícone fica na área de notificação. Veja **[docs/windows.md](docs/windows.md)**.

## Configuração rápida

| Quero… | Windows | Linux |
|---|---|---|
| Sensação de MacBook | aba Rolagem → preset **macOS** | `creamyscroller preset macos` |
| Rolagem "natural" | ☑ Inverter rolagem vertical | `creamyscroller set profile.reverseVertical true` |
| Deslize mais longo | Duração da animação ↑ | `creamyscroller set profile.animationTimeMs 750` |
| Mais precisão | Tamanho do passo ↓ | `creamyscroller set profile.stepSize 80` |
| Rolar rápido segurando o botão lateral | Comportamento → Tecla de rolagem rápida | `creamyscroller set fastKey MouseSide` |
| Pausar | Ctrl+Alt+Shift+S ou clique no ícone | `creamyscroller toggle` |

Referência completa de opções: **[docs/configuracao.md](docs/configuracao.md)**.

## Como funciona

```mermaid
flowchart LR
    W[Roda do mouse<br/>1 clique = 120] --> I{Interceptação}
    I -->|Windows: hook WH_MOUSE_LL| A
    I -->|Linux: evdev grab| A
    A[ScrollAnimator<br/>impulso + aceleração<br/>+ curva de easing] --> E[Motor na taxa<br/>do monitor]
    E -->|Windows: SendInput<br/>deltas pequenos| App[Aplicativos]
    E -->|Linux: uinput<br/>REL_WHEEL_HI_RES| L[libinput → Wayland/X11] --> App
```

Um clique vira ~50 eventos ao longo de ~300 ms, um por quadro do monitor. A arquitetura, a matemática das
curvas e as medições estão em **[docs/arquitetura.md](docs/arquitetura.md)**.

## Compilar a partir do código

Requer o [.NET 10 SDK](https://dotnet.microsoft.com/download) (no Arch/CachyOS: `sudo pacman -S dotnet-sdk`).

```bash
dotnet test                                   # testes unitários
dotnet publish src/Creamyscroller.Linux -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -o out
dotnet publish src/Creamyscroller.Windows -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o out   # no Windows
```

```
src/Creamyscroller.Core      núcleo compartilhado: animação, curvas, perfis, presets
src/Creamyscroller.Windows   app de bandeja (WinForms)
src/Creamyscroller.Linux     daemon + CLI (evdev/uinput)
tests/                       testes unitários + integração com o kernel Linux (no CI)
packaging/                   PKGBUILD, regra udev, serviço systemd
```

## Licença

Copyright © 2026 Renan Leitão.

O Creamyscroller é **software livre**: você pode redistribuí-lo e/ou modificá-lo sob os termos da
[GNU General Public License](LICENSE), versão 3 ou (a seu critério) qualquer versão posterior.
Qualquer versão modificada que for distribuída também precisa ter o código-fonte aberto sob a GPL,
para que a rolagem suave continue livre para todos.

Projeto independente, escrito do zero, sem relação com outros produtos de rolagem suave.
