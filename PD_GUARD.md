# G-Helper PD Guard (Fork Independente)

Fork minimalista baseado em [`seerge/g-helper`](https://github.com/seerge/g-helper) (`upstream-base`) com proteção nativa integrada para notebooks ASUS TUF / ROG alimentados via **carregadores USB-C PD com adaptador para o Power Jack padrão (Barrel)**.

Calibrado ao vivo em **ASUS TUF Gaming A16 Advantage Edition (`FA617NT`)** — Ryzen 7 7735HS + Radeon 680M + RX 7700S.

## Funcionalidades adicionadas ao G-Helper

1. **Ícone dinâmico de Escudo com Raio na bandeja (`app/UI/ShieldIconFactory.cs`):**
   - **Silencioso:** Verde esmeralda (`#22C55E`)
   - **Equilibrado:** Azul (`#3B82F6`)
   - **Turbo / FullSpeed:** Vermelho-laranja (`#EF4444`)
   - **Modos customizados:** Roxo (`#8B5CF6`)
   - **Probe de inicialização / pós-suspensão (`30s`):** Azul celeste (`#0EA5E9`)
   - **PD Passthrough ativo:** Âmbar (`#F59E0B`)
   - **Bateria ≤ 20%:** Vermelho carmesim (`#DC2626`)
   - Compatível com o modo monocromático (*B&W tray icon*) nativo do G-Helper.

2. **Privilégios Administrativos Nativos (`app/app.manifest`):**
   - Requer `requireAdministrator` para aplicar limites ACPI/WMI, plano de energia e modo GPU imediatamente sem prompts extras (integrado às tarefas agendadas `/RL HIGHEST` do G-Helper).

3. **Monitoramento de Ciclo de Quedas na Inicialização (`30s`):**
   - Nos primeiros `30s` após iniciar ou retornar da suspensão (*polling* de `500 ms`), detecta ciclos `Online ↔ Offline` no Power Jack durante o boot e ativa a proteção automaticamente.

4. **Passthrough Contínuo + Desativação Automática da dGPU (`app/Battery/PdAdapterGuard.cs`):**
   - Ao detectar cortes no Power Jack (`ChargerMode = 1` ou `3`), reduz `BatteryLimit` (`0x00120057`) para um múltiplo de `5%` abaixo da carga atual (acompanhando descidas graduais até o piso de firmware `40%`), alterna para o modo `Silencioso` com *step-down* adaptativo (`40 → 35 → 25 → 20 W` plataforma / `20 W` CPU) e **desativa a GPU dedicada (`GPU Eco = 1`, `gpu_mode = 0`)** com notificação de aviso ao usuário.
   - Restaura automaticamente o limite padrão (`80%`) ao conectar **USB-C PD nativa (`ChargerMode = 2`)** ou permanecer em bateria por `>= 6s`.

5. **Alerta de Bateria Baixa (`<= 20%`):**
   - Quando a carga atinge `<= 20%` fora da porta USB-C PD nativa, emite alerta sonoro + balão de aviso + cor vermelha no escudo instruindo carregar pela **porta USB-C** ou com a **fonte original no Power Jack**.

6. **Menu Minimalista no Clique Direito (`PD Adapter Guard`):**
   - Mantém todos os modos e configurações originais do G-Helper intactos e adiciona o submenu `PD Adapter Guard` (*Proteção Automática*, *Ativar Passthrough Agora*, *Restaurar Limite Padrão*).

## Chaves opcionais no `%AppData%\GHelper\config.json`

| Chave | Padrão | Descrição |
| :--- | :---: | :--- |
| `pd_guard` | `1` | Habilita (`1`) ou desabilita (`0`) o monitor automático. |
| `pd_default_limit` | `80` | Limite restaurado ao sair do modo protegido. |
| `pd_min_limit` | `40` | Piso mínimo aceito pelo firmware ASUS. |
| `pd_margin_percent` | `5` | Margem abaixo da bateria atual para *passthrough*. |
| `pd_low_bat_pct` | `20` | Percentual que dispara alerta de recarga USB-C / fonte original. |
| `pd_low_bat_repeat_min` | `5` | Intervalo em minutos para repetição do alerta de bateria baixa. |
| `pd_startup_probe_sec` | `30` | Janela ativa na inicialização / retorno de suspensão. |
| `pd_disable_dgpu` | `1` | Desativa dGPU (`GPU Eco`) e alerta ao detectar queda no carregador PD. |
| `pd_restore_gpu` | `0` | Se `1`, religa a dGPU ao sair do modo protegido (`0` mantém Eco). |
| `pd_cpu_limit_watts` | `20` | Limite `PPT_CPUB0` para preservar folga da iGPU no Power Jack. |

## Build e Publicação

```powershell
dotnet publish app\GHelper.csproj -c Release -r win-x64 --no-self-contained -p:Platform=x64 -p:PublishSingleFile=true -o dist
```
