# Blood Dungeon Trainer

**Português** · [English](#english)

Trainer gratuito para jogar **Blood Dungeon** sozinho e offline, na versão da Microsoft Store e do PC Game Pass. São 17 mods em um único arquivo, sem instalação e sem pedir administrador.

![Janela do trainer com os 17 mods](interface.png)

**[Abrir o guia com a versão interativa](https://vinicius-96.github.io/Blood-Dungeon-Trainer/)**: experimente a janela no navegador e veja o que cada mod faz. Para abrir em outra guia, use Ctrl + clique ou o link do quadro **About**.

> **Projeto independente.** Não é um produto oficial e não tem vínculo com a Messhof nem com a Microsoft. Blood Dungeon pertence aos seus donos.

## Versões e requisitos

| | |
|---|---|
| Trainer | 1.0.0 |
| Jogo | 1.0.20.0, a única versão aceita |
| Loja | Compatível com Microsoft Store e PC Game Pass |
| Windows | Windows 11 |
| Idiomas | Português e inglês |
| Linguagens de programação | C#, C++, XAML e PowerShell |

Em qualquer outra versão do jogo, os mods ficam desligados de propósito. A versão da Steam não é compatível.

## Como usar

1. Baixe `BloodDungeon_Trainer_v1.0.0.exe` na página **Releases** deste repositório.
2. Abra o trainer e o jogo, em qualquer ordem. A conexão é automática.
3. Entre em uma partida normal.
4. Ligue os mods pela janela ou pelos atalhos.

"Num" é o teclado numérico, com o Num Lock ligado. "Ctrl" funciona com os números de cima e com os do teclado numérico. **Redefinir tudo** desliga todos os mods, e fechar o trainer também.

Para remover, apague o arquivo e a pasta `%LOCALAPPDATA%\Blood Dungeon Trainer`.

## Mods

Os multiplicadores vão de 1 a 10.

| Atalho | Mod | O que faz |
|---|---|---|
| Num 1 | Vida infinita / Infinite Health | Recupera todos os corações |
| Num 2 | Invencibilidade / God Mode | Os inimigos não causam dano |
| Num 3 | Oxigênio infinito / Infinite Oxygen | Respire sem limite debaixo d'água |
| Num 4 | Multiplicador de dano / Damage Multiplier | Multiplica todo o dano que você causa |
| Num 5 | Velocidade de ataque / Attack Speed | As armas recarregam mais rápido |
| Num 6 | Sem tempo de recarga / No Cooldown | As armas recarregam quase na hora |
| Num 7 | Morte com 1 golpe / One-Hit Kill | Multiplica o seu dano por 10.000 |
| Num 8 | Velocidade de movimento / Move Speed | Você se move mais rápido |
| Num 9 | Pulos infinitos / Infinite Jumps | Pule de novo no ar quantas vezes quiser |
| Ctrl 1 | Dinheiro infinito / Infinite Money | Mantém pelo menos $900 na partida |
| Ctrl 2 | Supersorte / Super Luck | Multiplica a sorte por 5 |
| Ctrl 3 | Multiplicador de XP / EXP Multiplier | Multiplica o sangue coletado |
| Ctrl 4 | Trocas infinitas / Infinite Rerolls | Mantém pelo menos 9 trocas grátis |
| Ctrl 5 | Banimentos infinitos / Infinite Banishes | Mantém pelo menos 9 banimentos |
| Ctrl 6 | Velocidade do jogo / Game Speed | Acelera o jogo inteiro |
| Ctrl 7 | Multiplicador de dinheiro / Money Multiplier | Multiplica o dinheiro que cai na partida |
| Ctrl 8 | Multiplicador de ossos / Bone Multiplier | Multiplica os ossos ganhos, que ficam no seu save |

## Antes de usar, saiba

- **Só para um jogador e offline.** Os mods ficam desligados na Partida Diária.
- **Ranking:** o trainer usa a marca de trapaça do próprio jogo, e a pontuação da partida não é enviada. A tela final não mostra o aviso "TRUQUES DETECTADOS".
- **Os ossos ganhos ficam no save**, mesmo depois de desligar o mod.

## Segurança

O trainer não usa a internet, não coleta dados, não altera arquivos do jogo e não pede administrador. Ele lê e muda valores do jogo na memória do computador, e por isso um antivírus pode desconfiar dele.

**O arquivo não tem assinatura digital.** O Windows pode avisar ou bloquear. Não desligue suas proteções: se o arquivo for bloqueado, não o use nesse computador. Detalhes em [SECURITY.md](SECURITY.md).

### Conferir o arquivo

No PowerShell, na pasta do download:

```powershell
Get-FileHash .\BloodDungeon_Trainer_v1.0.0.exe
```

O resultado deve ser igual a este SHA-256, sem diferença entre maiúsculas e minúsculas:

```text
48f3ad6cc88f94a241509051dccdd17641d2d133449b0f384afda4dcf924910c
```

Isso prova que o arquivo é o mesmo que foi publicado, não que ele é livre de riscos. Ainda não há análise no VirusTotal.

## Problemas conhecidos

- Velocidade do jogo e de movimento em valores altos deixam o jogo difícil de controlar e exigem mais do computador.
- "Sem tempo de recarga" e "Velocidade de ataque" mexem no mesmo valor, e os efeitos se acumulam.
- Se um atalho não funcionar, outro programa pode estar usando a mesma tecla. Use a janela.
- Quando o jogo for atualizado, o trainer vai mostrar "Versão do jogo não suportada" até sair uma versão nova dele.

## Código-fonte

O código está neste repositório: C#, C++, XAML e PowerShell. Para compilar, veja [docs/BUILD.md](docs/BUILD.md).

## Licença

Licença [MIT](LICENSE): você pode baixar, usar, modificar e repassar o trainer, desde que **dê crédito a Vinicius**, mantendo o aviso de direitos autorais e o texto da licença. As fontes e o runtime da Microsoft têm [licenças próprias](THIRD-PARTY-NOTICES.md). Mudanças de cada versão: [CHANGELOG.md](CHANGELOG.md).

---

## English

Free trainer for playing **Blood Dungeon** solo and offline, for the Microsoft Store and PC Game Pass version. It has 17 mods in a single file, with no installation and no administrator rights. The table above has the English name of each mod.

**[Open the guide with the interactive version](https://vinicius-96.github.io/Blood-Dungeon-Trainer/)**: try the window in your browser and see what each mod does. To open it in a new tab, use Ctrl + click or the link in the **About** box.

> **Independent project.** Not an official product and not affiliated with Messhof or Microsoft. Blood Dungeon belongs to its owners.

| | |
|---|---|
| Trainer | 1.0.0 |
| Game | 1.0.20.0, the only version accepted |
| Store | Compatible with Microsoft Store and PC Game Pass |
| Windows | Windows 11 |
| Programming languages | C#, C++, XAML and PowerShell |

**How to use**

1. Download `BloodDungeon_Trainer_v1.0.0.exe` from the **Releases** page of this repository.
2. Open the trainer and the game in any order. It connects by itself.
3. Start a normal run.
4. Turn mods on in the window or with the hotkeys. Num is the numeric keypad, with Num Lock on.

**Good to know**

- Single-player and offline only. Mods stay off in the Daily Run, and the Steam version is not supported.
- The trainer sets the game's own cheat flag, so the score of the run is not uploaded. The final screen does not show the game's cheat warning.
- Bones earned stay in your save.
- It does not use the internet, collect data, change game files or ask for administrator rights.
- The file is **not signed**, so Windows or your antivirus may warn about it or block it. Keep your protection on. See [SECURITY.md](SECURITY.md#english).
- To remove it, delete the file and the folder `%LOCALAPPDATA%\Blood Dungeon Trainer`.

**Source code:** it is in this repository. To build it, see [docs/BUILD.md](docs/BUILD.md#english).

[MIT](LICENSE) license: you may download, use, modify and share the trainer as long as you **credit Vinicius**, keeping the copyright notice and the license text. The fonts and the Microsoft runtime have [their own licenses](THIRD-PARTY-NOTICES.md).
