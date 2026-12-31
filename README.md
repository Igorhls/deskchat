# DeskChat

<p align="center">
  <img src="assets/deskchat_256.png" alt="DeskChat Icon" width="128" height="128" />
</p>

Wrapper desktop leve, nativo para Windows (C# + WebView2), focado em rodar o WhatsApp Web de forma mais discreta — sem bugs de janela do PWA do Edge, sem Electron e sem exigir instalação de Rust ou Visual Studio para compilar.

## Recursos

- **Visual mais discreto:** ícone SVG/ICO próprio com fundo transparente e título fixo `DeskChat` (ou `DeskChat (N)` quando há mensagens não lidas).
- **Janela nativa do Windows:** barra de título escura (Windows 10/11), suporte a High-DPI (`PerMonitorV2`) e fundo escuro `#111B21` durante o carregamento.
- **Bandeja do sistema (System Tray):** clicar no `X` minimiza para o tray mantendo a sessão conectada e reduzindo o alvo de memória do WebView2 (`MemoryUsageTargetLevel.Low`), além de contar com a opção **Otimizar memória** no menu.
- **Modo privacidade nas notificações:** opção no menu da bandeja (**Ocultar prévia nas notificações**) para exibir apenas aviso genérico sem expor remetente ou conteúdo da mensagem, com controle de rajadas (*throttle*).
- **Atualização automática via GitHub Releases:** verifica novas versões em segundo plano (ou sob demanda pelo menu da bandeja em **Verificar atualizações**), baixa o `.zip` oficial, substitui os binários e reinicia o app preservando o login.
- **Instância única:** abrir o executável novamente restaura e foca a janela já aberta.
- **Persistência de janela e sessão:** lembra posição, tamanho, monitor (`%LOCALAPPDATA%\DeskChat\window-state.txt`) e dados de login (`%LOCALAPPDATA%\DeskChat\WebView2Data`).
- **Links externos no navegador padrão:** links clicados nas conversas abrem diretamente no seu navegador padrão.

## Pré-requisitos

- **Windows 10 ou Windows 11 (x64)**
- **Microsoft Edge WebView2 Runtime** (já vem pré-instalado no Windows 10/11)
- Compilador `csc.exe` do **.NET Framework 4.x** (já nativo no Windows)
- *(Opcional)* **Node.js** apenas se você editar `assets/deskchat.svg` e quiser regerar o `assets/deskchat.ico` automaticamente.

## Como compilar

Clone o repositório e execute o script de build:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

O script baixa automaticamente a versão estável mais recente do pacote oficial `Microsoft.Web.WebView2` no NuGet (em `lib\webview2\`) e gera o executável em `dist\DeskChat.exe` acompanhado das 3 DLLs necessárias do WebView2.

## Instalação local (sem permissão de administrador)

Após compilar (ou baixar e extrair o `.zip` em **Releases**), execute:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

Isso instala o app em `%LOCALAPPDATA%\Programs\DeskChat`, cria atalhos no **Menu Iniciar** e na **Área de Trabalho** e registra o aplicativo em **Configurações → Aplicativos Instalados** (para desinstalar, use o painel do Windows ou execute `uninstall.ps1`).

## Releases automáticas (GitHub Actions)

O workflow `.github/workflows/release.yml` compila e empacota automaticamente o `DeskChat-<tag>-win-x64.zip` sempre que uma tag `v*` é enviada (ex.: `git tag v1.0.0 && git push origin v1.0.0`), criando a Release no GitHub com o `.zip` pronto para download.

## Estrutura do projeto

```text
deskchat/
├── .github/workflows/
│   └── release.yml         # Build e publicação automática em Releases
├── assets/
│   ├── deskchat.svg        # Ícone vetorial fonte
│   ├── deskchat_256.png    # Prévia PNG 256x256
│   ├── deskchat.ico        # Ícone multi-resolução (16 a 256 px)
│   └── build-icon.js       # Conversor SVG -> ICO via Edge headless
├── src/
│   ├── Program.cs          # Código-fonte C# (WinForms + WebView2)
│   ├── Updater.cs          # Verificação e instalação de updates via GitHub Releases
│   └── app.manifest        # Manifesto High-DPI PerMonitorV2
├── build.ps1               # Script de build (baixa SDK + compila)
├── install.ps1             # Instalador local (Menu Iniciar, Desktop, Apps)
└── uninstall.ps1           # Desinstalador local
```
