# CodeLens Studio

A Windows desktop app that turns a project folder into an animated, interactive map.
Built with C# and WinForms, with custom GDI+ rendering and no third-party packages.

![Project map](docs/screenshot.png)

## Features
- Open a folder or a ZIP archive, or drag and drop it onto the window
- Animated mind map with the project in the centre, foldable folders and import links shown on click
- Export the map to PNG
- File tree with a text and image viewer
- Basic checks: unbalanced brackets, unterminated strings, unresolved JS/TS imports, circular dependencies

## Getting started
Requires Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download).

    git clone https://github.com/wekmanss/CodeLens.git
    cd CodeLens
    dotnet run

## Project structure
| File | Purpose |
|---|---|
| `Engine.cs` | ZIP import, file scanning, checks and dependencies |
| `MapControl.cs` | Map layout, animation and PNG export |
| `MainForm.cs` | Window, pages and theme |
| `NavButton.cs` | Sidebar buttons |

## Limitations
- Code is checked by a lightweight scanner, not a full parser or compiler
- Dependencies are detected by pattern matching (C# by namespace) for Python, JavaScript, TypeScript, C# and C++
- `.git`, `node_modules`, `bin`, `obj`, `__pycache__` and `.venv` are skipped

##Support

BTC - bc1qejzp0ljq44tmqgcqp97v3y3dpfr7sc69xdnezu

## License
[MIT](LICENSE) © 2026 wekmanss
