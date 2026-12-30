# Segurança

**Português** · [English](#english)

## O que o trainer faz

- Lê e muda alguns valores do jogo na memória, com as funções comuns do Windows para isso, e só enquanto você joga.
- Escreve apenas em valores que já existem e confere cada um antes.
- Roda como usuário normal, sem pedir administrador.
- Abre uma segunda cópia de si mesmo, sem janela. Se o trainer for encerrado à força, ela devolve os valores originais ao jogo e termina. Por isso aparecem dois processos no Gerenciador de Tarefas.
- Leva dentro dele uma pequena DLL própria, `Trainer.Native.dll`, que é gravada na pasta do trainer e conferida antes de cada uso.

## O que ele não faz

- Não usa a internet, não envia dados e não tem login, anúncios nem rastreamento.
- Não altera arquivos do jogo e não abre o save.
- Não instala driver, não injeta código e não inicia com o Windows.
- Não contorna DRM, anticheat, licença ou conta Xbox. Se o Windows negar o acesso, ele avisa e para.

## Arquivos que ele cria

Tudo fica em `%LOCALAPPDATA%\Blood Dungeon Trainer`:

| Caminho | Conteúdo |
|---|---|
| `settings.json` | Idioma |
| `games\` | Posição da janela e, com mods ligados, os valores originais do jogo |
| `logs\` | Registro de uso: conexão, mods e falhas. Fica só no seu computador |
| `bin\` | A DLL do trainer |
| `licenses\` | Licenças do trainer e das fontes |

## Alertas do Windows e do antivírus

O executável **não é assinado** e é pouco conhecido. O SmartScreen, o Smart App Control ou um antivírus pode avisar ou bloquear, e não há garantia de que será aceito. Não desligue a proteção e não crie exceções: se ele for bloqueado, não o use nesse computador.

Baixe só pela página **Releases** deste repositório e confira o SHA-256, como explica o [README](README.md#conferir-o-arquivo).

## Relatar um problema de segurança

Use **Security > Report a vulnerability** neste repositório, para que o relato fique privado. Se essa opção não aparecer, abra uma issue pedindo um contato, sem contar os detalhes. Diga a versão do trainer e a do jogo.

Só a versão mais nova recebe correções.

---

## English

**What it does.** It reads and changes some of the game's values in memory while you play, using ordinary Windows functions and without administrator rights. A second, windowless copy of the trainer puts the original values back if the trainer is killed, so Task Manager shows two processes. A small DLL of its own, `Trainer.Native.dll`, travels inside the file, is written to the trainer's folder and is checked before every use.

**What it does not do.** It does not use the internet, send data, change game files, open your save, install drivers, inject code or start with Windows. It does not work around DRM, anti-cheat, licensing or Xbox accounts.

**Files.** Everything is in `%LOCALAPPDATA%\Blood Dungeon Trainer`: settings, window position, a local log, the DLL and the licenses. Delete that folder to remove them.

**Warnings.** The file is **not signed** and not widely known, so SmartScreen, Smart App Control or your antivirus may warn about it or block it. Do not turn your protection off or add exceptions. Download it only from the **Releases** page of this repository and check its SHA-256.

**Reporting a vulnerability.** Use **Security > Report a vulnerability** in this repository. If that is not available, open an issue asking for a contact, without the details. Only the latest version gets fixes.
