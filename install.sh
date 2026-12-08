#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-or-later
# Creamyscroller — instalador para Linux (CachyOS/Arch em primeiro lugar; funciona em distros com systemd).
#
#   ./install.sh                 instala (usa o binário ao lado, compila do código ou baixa a última release)
#   ./install.sh --from-source   força compilar com o .NET SDK
#   ./install.sh --download      força baixar o binário da última release
#   ./install.sh --no-service    não ativa o serviço systemd
#
# Nada aqui roda como root além das 3 etapas de sistema (regra udev, módulo uinput, recarregar udev).
set -euo pipefail

REPO="Lobbyboya/creamyscroller"
BIN_DIR="${BIN_DIR:-$HOME/.local/bin}"
UNIT_DIR="${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
MODE="auto"
SERVICE=1

for arg in "$@"; do
  case "$arg" in
    --from-source) MODE="source" ;;
    --download) MODE="download" ;;
    --no-service) SERVICE=0 ;;
    -h|--help) sed -n '2,9p' "$0"; exit 0 ;;
    *) echo "opção desconhecida: $arg" >&2; exit 2 ;;
  esac
done

say()  { printf '\033[1;35m==>\033[0m %s\n' "$*"; }
warn() { printf '\033[1;33m!!\033[0m %s\n' "$*"; }
die()  { printf '\033[1;31mxx\033[0m %s\n' "$*" >&2; exit 1; }

[[ "$(uname -s)" == "Linux" ]] || die "este instalador é para Linux."
[[ $EUID -ne 0 ]] || die "rode como seu usuário normal (o script pede sudo só quando precisa)."
command -v systemctl >/dev/null || die "systemd não encontrado."

case "$(uname -m)" in
  x86_64) RID="linux-x64" ;;
  aarch64|arm64) RID="linux-arm64" ;;
  *) die "arquitetura não suportada: $(uname -m)" ;;
esac

find_asset() { # arquivo de empacotamento: ao lado do script (release) ou em packaging/linux (repositório)
  for p in "$HERE/$1" "$HERE/packaging/linux/$1"; do [[ -f "$p" ]] && { echo "$p"; return; }; done
  die "arquivo $1 não encontrado"
}

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

obtain_binary() {
  if [[ "$MODE" == "auto" && -x "$HERE/creamyscroller" ]]; then
    say "Usando o binário da release ao lado do instalador."
    cp "$HERE/creamyscroller" "$TMP/creamyscroller"
    return
  fi

  if [[ "$MODE" != "download" && -f "$HERE/src/Creamyscroller.Linux/Creamyscroller.Linux.csproj" ]]; then
    if command -v dotnet >/dev/null; then
      say "Compilando a partir do código-fonte ($RID)..."
      dotnet publish "$HERE/src/Creamyscroller.Linux" -c Release -r "$RID" --self-contained true \
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none \
        -o "$TMP/out" >/dev/null
      cp "$TMP/out/creamyscroller" "$TMP/creamyscroller"
      return
    fi
    [[ "$MODE" == "source" ]] && die ".NET SDK não encontrado. No CachyOS/Arch: sudo pacman -S dotnet-sdk"
    warn ".NET SDK não encontrado; baixando o binário pronto da última release."
  fi

  command -v curl >/dev/null || die "curl não encontrado."
  local url="https://github.com/$REPO/releases/latest/download/creamyscroller-$RID.tar.gz"
  say "Baixando $url"
  curl -fsSL "$url" -o "$TMP/release.tar.gz" || die "falha no download. Compile com: ./install.sh --from-source"
  tar -xzf "$TMP/release.tar.gz" -C "$TMP"
  cp "$(find "$TMP" -type f -name creamyscroller -perm -u+x | head -n1)" "$TMP/creamyscroller"
}

obtain_binary
chmod +x "$TMP/creamyscroller"

if systemctl --user is-active --quiet creamyscroller 2>/dev/null; then
  say "Parando a versão em execução..."
  systemctl --user stop creamyscroller
fi

say "Instalando em $BIN_DIR/creamyscroller"
install -Dm755 "$TMP/creamyscroller" "$BIN_DIR/creamyscroller"

say "Configurando o sistema (pede sudo): regra udev + módulo uinput"
# até a 1.0.1 a regra se chamava 60-* e rodava antes de o udev identificar mouses e teclados
sudo rm -f /etc/udev/rules.d/60-creamyscroller.rules
sudo install -Dm644 "$(find_asset 70-creamyscroller.rules)" /etc/udev/rules.d/70-creamyscroller.rules
sudo install -Dm644 "$(find_asset creamyscroller-modules.conf)" /etc/modules-load.d/creamyscroller.conf
sudo modprobe uinput
sudo udevadm control --reload-rules
sudo udevadm trigger --subsystem-match=input --action=change
sudo udevadm trigger --subsystem-match=misc --sysname-match=uinput --action=change
sleep 1

say "Instalando o serviço do usuário"
install -Dm644 "$(find_asset creamyscroller.service)" "$UNIT_DIR/creamyscroller.service"
systemctl --user daemon-reload

if [[ ":$PATH:" != *":$BIN_DIR:"* ]]; then
  warn "$BIN_DIR não está no PATH. Adicione ao seu shell: export PATH=\"$BIN_DIR:\$PATH\""
fi

echo
"$BIN_DIR/creamyscroller" doctor || warn "o doctor apontou problemas acima."
echo

if [[ $SERVICE -eq 1 ]]; then
  systemctl --user enable --now creamyscroller
  sleep 1
  if systemctl --user is-active --quiet creamyscroller; then
    say "Pronto! Creamyscroller está rodando. Gire a roda do mouse :)"
  else
    warn "o serviço não subiu. Veja: journalctl --user -u creamyscroller -n 50"
  fi
else
  say "Pronto. Inicie com: systemctl --user enable --now creamyscroller"
fi

cat <<EOF

  Comandos úteis:
    creamyscroller status            estado atual
    creamyscroller preset            lista os presets (macos, classic, responsive, reading)
    creamyscroller set profile.reverseVertical true   rolagem "natural"
    creamyscroller toggle            pausa/retoma (dá para ligar num atalho do KDE)
    journalctl --user -u creamyscroller -f            log ao vivo
EOF
