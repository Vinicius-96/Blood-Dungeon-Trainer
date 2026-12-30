# Compilar / Building

**Português** · [English](#english)

Quem só quer usar o trainer não precisa disto: baixe o arquivo pronto na página **Releases**.

## O que instalar

- Windows 11 x64 e PowerShell 7
- SDK do .NET 10, que também compila para o .NET Framework 4.8
- Visual Studio Build Tools 2022 com C++, Windows 11 SDK e CMake

## Compilar

Feche o trainer e o jogo e rode:

```powershell
pwsh scripts/build.ps1
```

O script compila o programa, roda os testes e cria `release/BloodDungeon_Trainer_v1.0.0.exe`. A primeira vez baixa o GoogleTest e os pacotes de teste. O SHA-256 do arquivo compilado por você pode ser diferente do publicado.

## Pastas

| Pasta | O que tem |
|---|---|
| `src/Games` | O que é deste jogo: mods, versões aceitas e textos |
| `src/Core` | Regras dos mods, conexão com o jogo, atalhos e devolução dos valores |
| `src/Native` | Parte em C++ que encontra, lê e altera os valores na memória |
| `src/UI` | Janela, sons e fontes |
| `tests` | Testes automáticos |

Os testes de `tests/Integration` só rodam com o jogo aberto. Um deles escreve no jogo e fica desligado, a menos que você defina `TRAINER_LIVE_WRITE`.

---

## English

If you only want to use the trainer, you do not need this: download the ready-made file from the **Releases** page.

**What to install:** Windows 11 x64, PowerShell 7, the .NET 10 SDK and Visual Studio Build Tools 2022 with C++, the Windows 11 SDK and CMake.

**Building:** close the trainer and the game and run `pwsh scripts/build.ps1`. It compiles the program, runs the tests and creates `release/BloodDungeon_Trainer_v1.0.0.exe`. The first time, it downloads GoogleTest and the test packages. The SHA-256 of the file you compile may be different from the published one.

**Folders:** `src/Games` has what belongs to this game, `src/Core` the mod rules and the connection, `src/Native` the C++ part that reads and changes memory, `src/UI` the window, and `tests` the automated tests.

The tests in `tests/Integration` only run with the game open. One of them writes to the game and stays off unless you set `TRAINER_LIVE_WRITE`.
