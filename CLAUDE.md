# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

MAA (MaaAssistantArknights) is a game assistant for Arknights (明日方舟) based on computer vision and automation. It uses image recognition (OpenCV, PaddleOCR, ONNX Runtime) to automate game tasks.

- **Main branch**: `dev-v2`
- **License**: AGPL-3.0-only
- **Languages**: C++ (core), C# (WPF GUI), with bindings for Python, Java, Golang, Dart, Rust

## Build System

### Prerequisites

- **All platforms**: CMake 3.28+, Python 3, Git
- **Windows**: Visual Studio 2022 (17), .NET SDK 10.0.201 (see `global.json`)
- **Linux**: Ninja, gcc/clang
- **macOS**: Xcode, Ninja

### Dependencies

Third-party dependencies are managed via [MaaDeps](https://github.com/MaaAssistantArknights/MaaDeps) (OpenCV, ONNX Runtime, PaddleOCR, etc.):

```bash
python3 tools/maadeps-download.py [triplet]
# Triplets: x64-windows, arm64-windows, x64-linux, arm64-linux, x64-osx, arm64-osx
```

### CMake Presets

Use CMake presets for consistent builds (defined in `CMakePresets.json`):

| Platform | Preset | Usage |
|----------|--------|-------|
| Windows x64 | `windows-x64` | Development with WPF GUI |
| Windows ARM64 | `windows-arm64` | Development with WPF GUI |
| Linux x64 | `linux-x64` | Development |
| macOS ARM64 | `macos-arm64` | Development |
| macOS x64 | `macos-x64` | Development |

```bash
# Configure and build (example: macOS ARM64)
cmake -B build --preset macos-arm64
cmake --build build --preset macos-arm64-Debug --parallel $(sysctl -n hw.logicalcpu)

# Install to `install/` directory
cmake --install build --config Debug
```

### Windows WPF GUI Build

```bash
# Build C++ core first
cmake -B build --preset windows-x64
cmake --build build --preset windows-x64-Debug

# Build WPF GUI (requires .NET SDK 10.0.201)
dotnet restore src/MaaWpfGui/MaaWpfGui.csproj
dotnet build src/MaaWpfGui/MaaWpfGui.csproj -c Debug -p:Platform=x64

# Or use VS 2022 to open the CMake project directly (BUILD_WPF_GUI is ON by default on Windows)
```

## Architecture

### Core Components (`src/MaaCore/`)

| Component | Description |
|-----------|-------------|
| `Assistant` | Main API class, manages task queue and async operations |
| `Controller` | Device interaction (ADB, Win32, macOS SCK, etc.) |
| `Task/` | Task implementations |
| `Vision/` | Image recognition (template matching, OCR, feature detection) |
| `Common/` | Shared types and utilities |

### Task System

Tasks are defined in JSON (`resource/tasks/tasks.json`) and implemented in C++:

- **ProcessTask**: Executes task chains defined in JSON (most common)
- **InterfaceTask**: High-level task interfaces (e.g., `FightTask`, `InfrastTask`, `RoguelikeTask`)

Task JSON structure follows the schema in `docs/maa_tasks_schema.json`.

### Key Task Types (in `src/MaaCore/Task/Interface/`)

- `StartUpTask` - Launch game and navigate to main screen
- `FightTask` - Auto-battle stages
- `InfrastTask` - Base management (基建)
- `RecruitTask` - Recruitment (公招)
- `RoguelikeTask` - Rogue-like mode automation
- `AwardTask` - Collect daily rewards
- `MallTask` - Credit shop
- `CopilotTask` - Auto-battle from JSON (抄作业)

### Controller/Platform Abstraction (`src/MaaCore/Controller/`)

- `AdbController` - Android Debug Bridge connection
- `Win32Controller` - Windows window capture/input (for emulators)
- `MaaFwAdbController` - MaaFramework ADB integration
- `PlayToolsController` - macOS PlayTools integration
- Platform-specific extras in `Platform/`

### Vision/Recognition (`src/MaaCore/Vision/`)

- `Matcher` - Template matching
- `OCRer`/`RegionOCRer` - Text recognition via PaddleOCR
- `FeatureMatcher` - Feature-based image matching
- `MultiMatcher` - Multi-template matching

## Resource Files (`resource/`)

| File/Directory | Purpose |
|----------------|---------|
| `tasks/tasks.json` | Task definitions (pipeline) |
| `template/` | Image templates for recognition |
| `infrast.json` | Base facility data |
| `battle_data.json` | Stage and operator data |
| `global/` | Overseas client adaptations |
| `PaddleOCR/` | OCR models |
| `onnx/` | ONNX models for ML inference |

## API Bindings

C API header: `include/AsstCaller.h`

- **C++**: `src/Cpp/main.cpp` - integration example
- **Python**: `src/Python/asst/asst.py`
- **Java**: `src/Java/`
- **Golang**: `src/Golang/`
- **Rust**: `src/Rust/`
- **Dart**: `src/Dart/`

## Code Style

- **C++**: WebKit-based style (see `.clang-format`), 120 char limit, 4-space indent
- **C#**: StyleCop analyzers enabled
- **Python**: Ruff formatter
- **JSON/YAML**: Prettier

Run formatting via pre-commit:

```bash
pip install pre-commit
pre-commit run --all-files
```

## Testing

### Smoke Testing

```bash
# macOS only - tests basic core functionality without game connection
cmake -B build --preset smoke-test
cmake --build build --preset smoke-test
cmake --install build --config Debug
sh ./tools/SmokeTesting/run_tests.sh
```

Smoke tests run automatically on PRs via `.github/workflows/smoke-testing.yml`.

## Common Development Tasks

### Adding a New Task

1. Define task pipeline in `resource/tasks/tasks.json` or add to existing
2. If needed, create C++ task class in `src/MaaCore/Task/Interface/`
3. Register task in `src/MaaCore/Task/InterfaceTask.cpp`

### Updating Templates

Place new template images in `resource/template/` and reference them in task JSON:

```json
{
    "action": "ClickSelf",
    "template": "TemplateName.png",
    "roi": [x, y, w, h]
}
```

### Debugging Vision

Enable debug screenshots in task parameters or use `DebugTask` which saves recognition results to `debug/`.

## CI/CD

- **Main CI**: `.github/workflows/ci.yml` - builds for Windows, Linux, macOS on pushes to `dev-v2` and tags
- **Smoke Test**: `.github/workflows/smoke-testing.yml` - quick validation tests
- **Release**: Automated on version tags (`v*`), creates GitHub releases with binaries

## Key Documentation

- User docs: https://docs.maa.plus/
- Protocol docs in `docs/`:
  - `maa_tasks_schema.json` - Task JSON schema
  - Integration guides for each language binding

