# Referência de configuração

O Windows e o Linux compartilham o mesmo **perfil de rolagem** (o núcleo `Creamyscroller.Core`). As opções em
volta dele variam por plataforma.

## Perfil de rolagem

| Opção | Padrão | Faixa | Efeito |
|---|---|---|---|
| `StepSize` | 95 | 20–600 | Distância por clique, em unidades de roda (120 = um clique padrão do sistema). |
| `AnimationTimeMs` | 600 | 50–1500 | Quanto tempo cada clique leva para deslizar até parar. |
| `AccelerationDeltaMs` | 90 | 0–300 | Cliques mais próximos que isso aceleram. 0 desliga. |
| `AccelerationMax` | 6 | 1–10 | Multiplicador máximo da aceleração. |
| `Easing` | `EaseOutQuint` | ver abaixo | Formato da desaceleração. |
| `PulseScale` | 4 | 0,5–10 | Só para `Pulse`: maior = arranque mais forte e deslize mais longo. |
| `ReverseVertical` | false | | Rolagem "natural" (como no Mac). |
| `ReverseHorizontal` | false | | Inverte o eixo horizontal. |
| `SmoothHorizontal` | true | | Suaviza a roda inclinável e o Shift + roda. |
| `HorizontalMultiplier` | 1 | 0,3–4 | Escala a distância horizontal. |
| `MinChunk` | 1 | 1–120 | Menor pedaço enviado de uma vez. Use 120 para programas antigos que tratam qualquer evento como clique inteiro. |

### Curvas

| `Easing` | Sensação |
|---|---|
| `EaseOutQuint` | **macOS**: resposta imediata, freia como atrito e para de forma limpa. |
| `Pulse` | Inércia com arranque suave (curva "fluido viscoso"). |
| `EaseOutCubic` | Suave e curta. |
| `EaseOutExpo` | Arranque muito rápido e cauda longa. |
| `EaseOutCirc` | Intermediária. |
| `Linear` | Velocidade constante (útil para testes). |

### Aceleração

Quando dois cliques chegam com intervalo `Δt` menor que `AccelerationDeltaMs`, a distância é multiplicada por
`(1 + AccelerationDeltaMs / Δt) / 2`, limitado a `AccelerationMax`. Um giro lento rola com precisão, e um giro
rápido (cliques a 10–20 ms) chega ao teto.

### Presets

| Id | Nome | Passo | Duração | Curva | Aceleração |
|---|---|---|---|---|---|
| `macos` | macOS | 95 | 600 ms | Quíntica | 90 ms, ×6 |
| `classic` | Suave clássico | 120 | 400 ms | Pulso | 50 ms, ×3 |
| `responsive` | Responsivo | 120 | 250 ms | Cúbica | 50 ms, ×2,5 |
| `reading` | Leitura longa | 180 | 750 ms | Quíntica | 100 ms, ×7 |

Aplicar um preset muda só a "sensação". Direção e opções horizontais são mantidas.

## Linux (`~/.config/creamyscroller/config.json`)

| Opção | Padrão | Efeito |
|---|---|---|
| `Enabled` | true | Falso devolve os mouses ao sistema imediatamente. |
| `Profile` | macOS | O perfil acima. |
| `PassThroughCtrl` | true | Ctrl + roda segue nativo (zoom). |
| `PassThroughAlt` | false | Alt + roda segue nativo. |
| `PassThroughSuper` | true | Super + roda segue nativo (atalhos do compositor). |
| `PassThroughHighResolution` | true | Não suaviza rodas que já mandam valores fracionários (rodas livres). |
| `FastKey` / `SlowKey` | `None` | `Alt`, `Ctrl`, `Shift`, `Super`, `RightAlt`, `RightCtrl`, `MouseSide`, `MouseExtra`, `MouseMiddle`. |
| `FastMultiplier` / `SlowMultiplier` | 3 / 0,33 | Multiplicadores enquanto a tecla está pressionada. |
| `StopOnClick` | true | Um clique interrompe o deslize. |
| `FrameRate` | 0 | 0 = detectar (maior taxa entre os monitores). |
| `LibinputCompensation` | true | Ver [linux.md](linux.md#compensação-do-libinput). |
| `LibinputThreshold` | 60 | Unidades entregues no primeiro quadro de uma rolagem nova. |
| `IncludeDevices` | `[]` | Trechos de nome (sem diferenciar maiúsculas). Vazio = todos os mouses. |
| `ExcludeDevices` | `[]` | Trechos de nome a ignorar. |
| `Verbose` | false | Registra cada decisão no log (`journalctl --user -u creamyscroller`). |

Pela linha de comando: `creamyscroller set <caminho> <valor>`, com caminho separado por pontos e sem diferenciar
maiúsculas (`profile.stepSize`, `fastKey`…). O valor é lido como JSON quando possível (`true`, `120`, `["a","b"]`).

## Windows (`%APPDATA%\Creamyscroller\settings.json`)

Tudo é editável pela interface. Além do perfil padrão (`Default`), há:

- `AppProfiles`: lista de `{ "ProcessName": "chrome", "Scroll": { …perfil… } }`.
- `FilterMode` (`Blacklist`/`Whitelist`) e `FilterApps`.
- `DisableInFullscreen`, `ShiftHorizontal`, `PassThroughCtrl/Alt/Win/HighResolution/ForeignInjected`.
- `FastKey`/`SlowKey` (inclui `MouseButton4`, `MouseButton5`, `MiddleButton`) e multiplicadores.
- `StopOnClick`, `StopOnWindowChange`.
- `FrameRate`: 0 = monitor sob o cursor, -1 = V-Sync DWM (experimental), ou um valor fixo.
- `ToggleHotkey`, `TrayClick`, `ShowTrayIcon`, `ShowNotifications`, `DebugLog`.
