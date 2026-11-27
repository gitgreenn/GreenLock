# Green Lock (GL)

Military-grade in-place file and folder encryption suite for Windows built with **.NET 8 LTS**, **AES-256-GCM**, and **Argon2id**. Features a hardware-accelerated WPF desktop GUI, global terminal CLI (`gl`), and native Windows File Explorer integration.

---

## Installation Options

### Option 1: One-Line Terminal Command (Recommended for CLI / Pro Users)
Open Windows PowerShell or Windows Terminal and run:

```powershell
irm https://raw.githubusercontent.com/YOUR_USERNAME/GreenLock/main/install.ps1 | iex
```
*This automatically downloads the latest release, installs the GUI app, sets up the `gl` command globally, and integrates right-click context menus.*

---

### Option 2: One-Click Installer (Recommended for GUI Users)
Download the standalone setup wizard:

👉 **[Download GreenLockSetup.exe (Latest Release)](https://github.com/YOUR_USERNAME/GreenLock/releases/latest/download/GreenLockSetup.exe)**

1. Double-click **`GreenLockSetup.exe`**.
2. Click **Install Now**.
3. Green Lock Desktop GUI opens and `gl` is instantly available across all terminals.

---

## Features

- **Authenticated Cryptography**: AES-256-GCM authenticated encryption paired with Argon2id key derivation (64 MB memory, 3 iterations, 4 parallelism threads).
- **In-Place Folder Locking**: Locks folders without renaming them or creating zip archives. Integrates Windows `desktop.ini` with custom lock icons.
- **Dual Interface**:
  - **Modern WPF GUI**: Sleek emerald & slate dark theme with drag-and-drop batch processing.
  - **Universal Terminal CLI (`gl`)**: High-performance command line tools accessible globally in Command Prompt and PowerShell.
- **Windows Explorer Shell Integration**: Right-click context menus (*"Encrypt with Green Lock"*, *"Decrypt with Green Lock"*).
- **Zero-Dependency Portable Decryptor**: Standalone decryptor binary for offline or guest decryption without installation.
- **Self-Contained Installer**: Single-file setup (`GreenLockSetup.exe`) that configures PATH, shortcuts, registry context menus, and file icons automatically.

---

## Quick Start (CLI)

```bash
# Encrypt a file (prompts for password securely)
gl encrypt sensitive.docx

# Encrypt with inline password
gl encrypt sensitive.docx MySecurePass123!

# Decrypt in-place
gl decrypt sensitive.docx.glk

# Lock a folder in-place
gl encrypt "Secret Project"

# Unlock folder
gl decrypt "Secret Project"

# Help and command reference
gl -h
```

---

## Building from Source

### Prerequisites
- Windows 10 / 11 (64-bit)
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Build & Run Tests
```cmd
build.bat
test.bat
```

### Publish Release Binaries
```cmd
publish.bat
```
The output binaries will be placed in `publish/`.

---

## Project Structure

```text
├── src/
│   ├── GreenLock.Core/               # Domain models, secrets, and contracts
│   ├── GreenLock.Crypto/             # Argon2id KDF and AES-GCM ciphers
│   ├── GreenLock.Format/             # .glk binary format reader and writer
│   ├── GreenLock.Storage/            # Atomic staging, rollback, and folder engines
│   ├── GreenLock.Application/        # Shell integration and folder lock services
│   ├── GreenLock.Cli/                # Command-line interface ('gl' and 'glk')
│   ├── GreenLock.UI/                 # Hardware-accelerated WPF Desktop GUI
│   ├── GreenLock.PortableDecryptor/  # Zero-dependency standalone decryptor
│   └── GreenLock.Installer/          # Single-file setup wizard (GreenLockSetup.exe)
├── tests/
│   └── GreenLock.Tests/              # Comprehensive xUnit test suite (55 tests)
├── docs/                             # Architecture and technical specification PDFs
├── GreenLock.sln                     # Visual Studio / .NET Solution
├── build.bat                         # Solution build script
├── test.bat                          # Automated test runner
├── publish.bat                       # Multi-target release publisher
└── install.ps1                       # One-line terminal installer script
```

---

## License

This project is licensed under the MIT License - see the LICENSE file for details.
