# G-Helper PD Guard (`g-helper-pdguard`)

Fork independente e minimalista do [**G-Helper**](https://github.com/seerge/g-helper) (`upstream-base`), com proteção nativa contra cortes de energia em notebooks **ASUS TUF / ROG** alimentados via **carregadores USB-C PD conectados ao Power Jack padrão (Barrel)** com adaptadores `20 V`.

Calibrado e validado ao vivo em um **ASUS TUF Gaming A16 Advantage Edition (`FA617NT`)** — Ryzen 7 7735HS + Radeon 680M (iGPU) + Radeon RX 7700S (dGPU).

---

## Por que este fork existe? (Diagnóstico de hardware)

Ao utilizar um carregador USB-C PD de `100 W` via adaptador no **Power Jack (Barrel)**, o Embedded Controller (EC) identifica a entrada como fonte original de `240 W`:

1. **Inrush de carga rápida na bateria:** diferente da porta USB-C PD nativa (`UCM-UCSI DPM`), no Power Jack o carregador entra em corte cíclico (**OCP**, `Offline ↔ Online`) sempre que tenta recarregar a bateria acima do limite do carregador PD. Apenas em **passthrough** (`BatteryLimit` abaixo da carga atual) a energia estabiliza.
2. **Trava de VBIOS/SmartShift na RX 7700S:** leituras diretas via `atiadlxx.dll` (`ADL2_Overdrive_Caps = -8` e `ADL2_New_QueryPMLogData_Get`) confirmaram que o Power Jack mantém piso mínimo de `99 W` total / `68 W` dGPU independentemente dos limites ACPI. Cargas 3D na dGPU desarmam imediatamente fontes PD de `100 W`.
3. **Picos de Turbo Boost na APU:** com **GPU Eco** (`0x00090020 = 1`), **Boost desligado** (`PERFBOOSTMODE = 0`), **`40 W` plataforma / `20 W` CPU** e plano `Eco (Adaptador)`, a APU + **Radeon 680M (iGPU)** sustenta carga combinada com **0 cortes**.

---

## Funcionalidades integradas ao G-Helper

- **Painel minimalista `PD Guard` na janela principal (`G-Helper PD Guard`):** botões nativos **Automático**, **Manual**, **Desativar** e **Restaurar** (espelhados no submenu da bandeja), substituindo o botão *Doar*.
  - **Automático:** monitora um ciclo de **5 cortes de energia** no Power Jack (`pd_flap_threshold = 5` em `20 s`, incluindo janela ativa de `30 s` / `500 ms` logo após boot e suspensão) e aciona *passthrough* + **desativação da dGPU (`GPU Eco`)** com alerta ao usuário.
  - **Manual:** ativa e trava *passthrough* + modo Silencioso + **desativação da GPU dedicada (`GPU Eco`)** imediatamente.
  - **Desativar:** interrompe o monitoramento sem alterar o limite atual da bateria (evitando disparo acidental de recarga no Power Jack).
  - **Restaurar:** restaura o limite padrão (`80%`) para uso com USB-C PD nativa ou fonte original de `240 W`.
- **Passthrough contínuo + Desativação da dGPU:** em quedas no carregador PD, reduz `BatteryLimit` (`0x00120057`) abaixo da bateria atual (acompanhando descidas graduais até o piso de `40%`), aplica degraus `40 → 35 → 25 → 20 W` (`20 W` CPU) e **desativa a dGPU via G-Helper (`GPU Eco`, `gpu_mode = 0`)** emitindo alerta ao usuário.
- **Restauração automática (`Modo Automático`):** ao detectar **USB-C PD nativa (`ChargerMode = 2`)** ou permanecer em bateria por `>= 6 s`, restaura o limite padrão (`80%`).
- **Alerta de bateria baixa (`<= 20%`):** emite alerta sonoro + balão de aviso + escudo vermelho solicitando recarga pela porta **USB-C** ou pela **fonte original no Power Jack**.
- **Ícone dinâmico de escudo com raio na bandeja (`app/UI/ShieldIconFactory.cs`):**
  - 🟢 **Verde:** Modo *Silencioso*
  - 🔵 **Azul:** Modo *Equilibrado*
  - 🔴 **Vermelho-laranja:** Modo *Turbo / FullSpeed*
  - 🟣 **Roxo:** Modo customizado
  - 🩵 **Azul celeste:** *Probe* ativo na inicialização / pós-suspensão (`30 s`)
  - 🟠 **Âmbar:** *PD Passthrough* ativo
  - 🚨 **Vermelho carmesim:** Alerta de bateria `<= 20%`
- **Privilégios Administrativos nativos (`requireAdministrator`):** gravado no manifesto e integrado às tarefas agendadas (`RunLevel=Highest`) do G-Helper.

---

## Chaves opcionais no `%AppData%\GHelper\config.json`

| Chave | Padrão | Descrição |
| :--- | :---: | :--- |
| `pd_guard_mode` | `1` | `0` = Desativado, `1` = Automático, `2` = Manual. |
| `pd_flap_threshold` | `5` | Quantidade de cortes na janela para acionar o modo Automático. |
| `pd_window_sec` | `20` | Janela em segundos para contagem do ciclo de cortes. |
| `pd_debounce_ms` | `500` | Intervalo mínimo em ms entre dois cortes consecutivos. |
| `pd_default_limit` | `80` | Limite restaurado ao sair do modo protegido. |
| `pd_min_limit` | `40` | Piso mínimo aceito pelo firmware ASUS. |
| `pd_margin_percent` | `5` | Margem abaixo da bateria atual para *passthrough*. |
| `pd_low_bat_pct` | `20` | Percentual que dispara alerta de recarga USB-C / fonte original. |
| `pd_low_bat_repeat_min` | `5` | Intervalo (minutos) para repetição do alerta de bateria baixa. |
| `pd_startup_probe_sec` | `30` | Janela ativa na inicialização / retorno de suspensão. |
| `pd_disable_dgpu` | `1` | Desativa a dGPU (`GPU Eco`) e alerta ao ocorrer corte de energia. |
| `pd_restore_gpu` | `0` | Se `1`, religa a dGPU ao sair do modo protegido (`0` mantém Eco). |
| `pd_cpu_limit_watts` | `20` | Limite `PPT_CPUB0` reservando margem energética para a iGPU. |

---

## Compilação (.NET 10 SDK / Win-x64)

```powershell
dotnet build app\GHelper.csproj -c Release -p:Platform=x64
dotnet publish app\GHelper.csproj -c Release -r win-x64 --no-self-contained -p:Platform=x64 -p:PublishSingleFile=true -o dist
```

O binário final é gerado em `dist\GHelper.exe`.
