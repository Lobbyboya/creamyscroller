#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-or-later
# Remove o Creamyscroller instalado pelo install.sh. A configuração em ~/.config/creamyscroller é mantida
# (apague-a à mão se quiser) — passe --purge para removê-la também.
set -euo pipefail

BIN_DIR="${BIN_DIR:-$HOME/.local/bin}"
UNIT_DIR="${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user"
CONF_DIR="${XDG_CONFIG_HOME:-$HOME/.config}/creamyscroller"

systemctl --user disable --now creamyscroller 2>/dev/null || true
rm -f "$UNIT_DIR/creamyscroller.service" "$BIN_DIR/creamyscroller"
systemctl --user daemon-reload || true

sudo rm -f /etc/udev/rules.d/{60,70}-creamyscroller.rules /etc/modules-load.d/creamyscroller.conf
sudo udevadm control --reload-rules
sudo udevadm trigger --subsystem-match=input --action=change

if [[ "${1:-}" == "--purge" ]]; then
  rm -rf "$CONF_DIR"
  echo "Configuração removida."
fi
echo "Creamyscroller removido."
