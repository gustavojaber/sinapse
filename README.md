# Sinapse para Mac e Windows

O Sinapse é um app de tasks para macOS e Windows. A interface fica no `sinapse.html`, a mesma nos dois sistemas, e roda numa janela nativa (WKWebView no Mac, WebView2 no Windows), com ícone próprio e notificações do sistema.

## Apresentação



https://github.com/user-attachments/assets/0c6f6312-bdb9-4831-826f-6da8f48139b8





## Windows

### Requisitos

- Windows 10 (1809) ou 11, 64 bits
- Microsoft Edge WebView2, que já vem no Windows 11 e na maioria dos Windows 10. Se faltar, o Sinapse abre a página de download

### Instalar

Abra a última execução concluída em [Actions › Windows](https://github.com/gustavojaber/sinapse/actions/workflows/windows.yml) (é preciso estar conectado ao GitHub) e baixe **Sinapse-Windows**. Dentro do zip há duas opções:

- `Sinapse-Instalador.exe`: instala só para o seu usuário, com atalho no menu Iniciar
- `Sinapse.exe`: abre direto, sem instalar

O programa não tem assinatura digital, então o Windows pode mostrar "O Windows protegeu o computador". Clique em **Mais informações › Executar assim mesmo**.

### Compilar

Num Windows com o [SDK do .NET 10](https://dotnet.microsoft.com/download):

```powershell
dotnet publish windows/Sinapse.csproj -c Release -o windows/saida
```

### Usar

Os comandos que no Mac ficam no menu **Sinapse** estão no menu **⋯** e no botão direito da barra de título. Os atalhos com ⌘ usam Ctrl, F5 recarrega e F11 alterna a tela cheia.

### Onde ficam os dados

- Tasks: `%APPDATA%\Sinapse\dados.json`
- Backups diários (últimos 60 dias): `%APPDATA%\Sinapse\Backups`

Desinstalar não apaga as tasks. Para trazer as do Mac, use **⋯ › Exportar backup** no Mac e **⋯ › Importar backup** no Windows. Os dois não sincronizam sozinhos.

## Mac

### Requisitos

- macOS 11 ou mais recente
- Ferramentas de Linha de Comando do Xcode (o instalador pede para instalar, se faltar)

### Instalar

```bash
bash instalar.sh
```

O script compila o `main.swift` e instala o Sinapse na pasta Aplicativos.

### Atualizar

Quando houver um `sinapse.html` novo, abra o app e use o menu **Sinapse › Atualizar o Sinapse com um novo arquivo…**. Não é preciso compilar de novo.

### Onde ficam os dados

- Tasks: `~/Library/Application Support/Sinapse/dados.json`
- Backups diários (últimos 60 dias): `~/Library/Application Support/Sinapse/Backups`

O menu **Sinapse › Mostrar a pasta de dados** abre essa pasta. Para levar as tasks de uma versão antiga, use **⋯ › Exportar backup** nela e **⋯ › Importar backup** no app novo.

## Estrutura

| Arquivo | O que é |
| --- | --- |
| `main.swift` | App nativo do Mac: janela, armazenamento dos dados e notificações |
| `sinapse.html` | Interface completa do app (Mac e Windows) |
| `windows/` | App nativo do Windows (C#), instalador e testes |
| `instalar.sh` | Compila e instala o app no Mac |
| `Info.plist` | Metadados do bundle |
| `AppIcon.icon`, `AppIcon.icns`, `Assets.car` | Ícone do app |
| `docs/apresentacao.mp4` | Vídeo de apresentação |
