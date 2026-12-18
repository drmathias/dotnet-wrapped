# Overview

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/drmathias/dotnet-wrapped/blob/main/LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![.NET 11](https://img.shields.io/badge/.NET-11-512BD4)](https://dotnet.microsoft.com/)
[![NuGet](https://img.shields.io/nuget/v/dotnet-wrapped?label=&logo=nuget)](https://www.nuget.org/packages/dotnet-wrapped)

`dotnet wrapped` turns your local Git history into a personal year-in-code report and a shareable card.

Everything is private and fully local. It walks the repositories you point it at, collects your commits and file changes in a local SQLite database, and prints your wrapped summary.

Everything stays on your machine — no GitHub token, no cloud account, no telemetry. Built with [AnyCLI](https://drmathias.github.io/anycli/), EF Core, and SQLite.

## Install

```bash
dotnet tool install --global dotnet-wrapped
```

## Run

```bash
dotnet wrapped
```

Global tools are installed into `~/.dotnet/tools` on macOS and Linux (or `%USERPROFILE%\.dotnet\tools` on Windows), and that folder needs to be on your `PATH`. The .NET SDK installer normally adds it. If `dotnet wrapped` is not found:

```bash
# macOS / Linux: add this to ~/.zshrc or ~/.bashrc, then restart your shell
export PATH="$PATH:$HOME/.dotnet/tools"

# Windows PowerShell: add this to your user PATH environment variable
$env:Path += ";$env:USERPROFILE\.dotnet\tools"
```

## Output

![dotnet wrapped terminal output](https://raw.githubusercontent.com/drmathias/dotnet-wrapped/main/docs/images/output.png)

## Shareable card

![dotnet wrapped shareable card](https://raw.githubusercontent.com/drmathias/dotnet-wrapped/main/docs/images/card.png)
