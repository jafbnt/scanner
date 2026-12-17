# Scanner

Programa local que escuta só em `http://127.0.0.1:7227`. O navegador pede a digitalização, a página mostra as folhas e o PDF sai do próprio navegador para a URL da sua API.

No Windows ele lista scanner por WIA, TWAIN e rede (eSCL), pelo NAPS2. O emulador TWAIN entra nessa lista. Deixe **Janela do driver** marcada: o emulador entrega a imagem por essa janela.

## Instalador (Setup.exe)

Gera `dist\GEDConnectorSetup.exe` (self-contained, sem precisar de .NET no PC de destino):

```bat
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
```

Requisito na máquina que **gera** o instalador: [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`).

No PC de destino, rode o `GEDConnectorSetup.exe`. São **3 telas** (Bem-vindo → Licença → Instalar). Atalho na Área de trabalho e início automático no logon já vêm **ativos por padrão** (sessão do usuário — TWAIN não funciona bem como serviço Session 0).

## Instalar via script (dev)

```bat
powershell -ExecutionPolicy Bypass -File scripts\install.ps1
```

Remover:

```bat
powershell -ExecutionPolicy Bypass -File scripts\uninstall.ps1
```
Ou use “Desinstalar Scanner” no menu Iniciar, se instalou pelo Setup.

## Rodar no PC (desenvolvimento)

Com o .NET 8 instalado:

```bat
cd Developer\scanner
dotnet run --project Scanner.Agent
```

Abra `http://127.0.0.1:7227`.

## Gerar o exe (sem instalar)

```bat
dotnet publish Scanner.Agent -c Release -r win-x64 --self-contained -o dist
```

O exe precisa rodar na sessão de quem está logado. Um serviço do Windows fica fora da área de trabalho e o TWAIN não responde.

## Front do Gedocs

Em outra origem, use `Scanner.Agent/wwwroot/scanner.js`:

```js
Scanner.client("http://127.0.0.1:7227")
```

O envio manda o PDF no campo `file`, com o token que você colar. Quando o site do Gedocs for fixo, restrinja quem pode chamar o agente:

```bat
set SCANNER_ORIGINS=https://seu-front
```
