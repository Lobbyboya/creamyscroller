# Arquitetura

```
Creamyscroller.Core     ScrollAnimator, EasingFunctions, ScrollProfile, Presets  (puro, sem I/O, testado)
├─ Creamyscroller.Windows   hook WH_MOUSE_LL → ScrollController → ScrollEngine → SendInput
└─ Creamyscroller.Linux     evdev grab → MouseBridge → LinuxScrollEngine → uinput (REL_WHEEL_HI_RES)
```

## O animador (`ScrollAnimator`)

- Cada clique de roda vira um **impulso**: `{distância total, início, duração, curva}`.
- A cada quadro, `Step(agora)` calcula o progresso de cada impulso pela curva, soma o que andou desde o quadro
  anterior e acumula num **resto fracionário**. Só sai a parte inteira; o resto vai para o próximo quadro. Assim a
  distância total é sempre exata, mesmo com centenas de quadros de menos de 1 unidade.
- Impulsos sobrepostos se somam: girar a roda durante um deslize o estende.
- **Inverter a direção** zera o eixo na hora, como encostar o dedo num trackpad.
- **Assentamento**: quando faltam menos de 2,5 unidades (cerca de 2 px), o resto é entregue de uma vez. Sem isso,
  as curvas com cauda assintótica pingavam 1 unidade a cada ~100 ms por até 240 ms depois da parada aparente,
  o que fica visível em monitores de 144 Hz ou mais.
- O relógio é injetado (`agora` em ms), então tudo é determinístico e coberto por testes unitários.

### Por que a curva quíntica é a "macOS"

Simulação quadro a quadro a 180 Hz de um clique (passo 95):

| Curva | Chega a 10% | Chega a 90% | Movimento visível |
|---|---|---|---|
| Pulso 4 / 400 ms | 50 ms | 267 ms | 372 ms |
| Expo / 650 ms | 11 ms | 222 ms | 422 ms, com cauda longa |
| **Quíntica / 600 ms** | **17 ms** | **228 ms** | **361 ms** |

A sensação do macOS vem de três coisas: **resposta imediata** (o conteúdo acompanha o dedo), **desaceleração
por atrito** e **aceleração forte em gestos rápidos**. A quíntica tem velocidade proporcional a `(1 − t)⁴`: começa
no máximo e chega a zero no fim, sem a cauda infinita da exponencial.

## Windows

- **Hook**: `WH_MOUSE_LL` numa thread dedicada com loop de mensagens próprio. O Windows remove hooks que demoram,
  então a thread da interface nunca participa. O hook é reinstalado ao voltar do modo de suspensão, ao
  desbloquear e a cada 5 minutos.
- **Decisão** (`ScrollController`):
  - desativado ou Ctrl/Alt/Win pressionado
  - entrada de alta resolução
  - lista negra ou branca
  - tela cheia
  - perfil do app
  - inversão, Shift → horizontal e teclas de velocidade
- **Motor**: thread própria com timer de alta resolução (`CREATE_WAITABLE_TIMER_HIGH_RESOLUTION`) e prazos
  absolutos, sem deriva. A taxa é a do monitor onde está o cursor (`EnumDisplaySettings`). Os eventos injetados
  levam uma marca em `dwExtraInfo` para o próprio hook ignorá-los.
- **Medição** (sonda que recebe `WM_MOUSEWHEEL`): 1 clique virou 47 eventos em cerca de 310 ms, com soma exata.
  O intervalo entre eventos foi de 5,54 ms ± 0,2 ms no monitor de 180 Hz.

## Linux

- **Captura**: `EVIOCGRAB` em cada mouse com roda. Teclados são só lidos, para saber os modificadores.
  Novos dispositivos são detectados a cada 1 s (hot-plug).
- **Espelho**: um dispositivo uinput por mouse, com o mesmo nome, IDs e capacidades, mais os eixos hi-res.
  `phys` = `creamyscroller/…` identifica os espelhos, para o daemon nunca capturar a própria saída.
- **Repasse**: todo evento que não é roda sai no mesmo quadro `SYN_REPORT` em que chegou.
- **Saída**: `REL_WHEEL_HI_RES` por quadro, mais `REL_WHEEL` a cada 120 unidades acumuladas, igual a um mouse
  hi-res real (o libinput usa o hi-res, clientes antigos usam o clique).
- **Ritmo**: `clock_nanosleep(CLOCK_MONOTONIC, TIMER_ABSTIME)` com prazos absolutos.
- **Compensação do libinput**: veja [linux.md](linux.md#compensação-do-libinput). `ScrollAnimator.Prepay`
  registra a entrega adiantada; os quadros seguintes emitem menos, e a direção nunca se inverte.
- **Teste de integração** (no CI, como root): cria um mouse "físico" falso via uinput, sobe o daemon de verdade e
  lê o espelho. Verifica que um clique vira um fluxo suave com soma exata, que movimento e botões passam intactos,
  que a compensação funciona e que o modo desativado não toca no mouse.
