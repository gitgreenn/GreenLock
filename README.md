<div align="center">

# 🔒 Green Lock (GL)
### Military-Grade In-Place File & Folder Encryption Suite for Windows

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20(x64)-0078D6?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/YOUR_USERNAME/GreenLock)
[![Framework](https://img.shields.io/badge/.NET-8.0%20LTS-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Cipher](https://img.shields.io/badge/Cipher-AES--256--GCM-00B0FF?style=for-the-badge&logo=security&logoColor=white)](https://en.wikipedia.org/wiki/Galois/Counter_Mode)
[![KDF](https://img.shields.io/badge/KDF-Argon2id-10B981?style=for-the-badge)](https://en.wikipedia.org/wiki/Argon2)
[![Tests](https://img.shields.io/badge/Tests-55%20Passed%20(100%25)-brightgreen?style=for-the-badge)](https://github.com/YOUR_USERNAME/GreenLock)
[![License](https://img.shields.io/badge/License-MIT-green.svg?style=for-the-badge)](LICENSE)

<p align="center">
  <b>Green Lock</b> is a high-performance Windows security application providing authenticated in-place encryption for files and directories. Featuring a hardware-accelerated <b>WPF Desktop GUI</b>, an enterprise <b>Terminal CLI (<code>gl</code>)</b>, and seamless <b>Windows File Explorer shell integration</b>.
</p>

[⬇️ **Download Installer (v2.4.0)**](https://github.com/YOUR_USERNAME/GreenLock/releases/latest/download/GreenLockSetup.exe) • [📖 Documentation](#-table-of-contents) • [⚡ Quick Start](#-installation) • [💻 CLI Reference](#-cli-command-reference)

</div>

---

## 📑 Table of Contents
- [✨ Key Features](#-key-features)
- [🚀 Installation](#-installation)
  - [Option 1: One-Click Installer (Recommended)](#option-1-one-click-installer-recommended)
  - [Option 2: One-Line Terminal Command](#option-2-one-line-terminal-command)
- [💻 CLI Command Reference](#-cli-command-reference)
- [🛡️ Cryptographic Architecture](#-cryptographic-architecture)
- [📁 In-Place Folder Locking](#-in-place-folder-locking)
- [🏗️ Project Architecture](#-project-architecture)
- [🛠️ Building from Source](#-building-from-source)
- [📜 Specifications & Documentation](#-specifications--documentation)
- [📄 License](#-license)

---

## ✨ Key Features

- **🛡️ Authenticated Encryption**: Implements **AES-256-GCM** with authenticated 128-bit authentication tags to prevent any tampering or bit-flipping attacks.
- **🔑 Memory-Hard Key Derivation**: Uses **Argon2id** (64 MB RAM, 3 iterations, 4 parallelism threads) to render GPU and ASIC brute-force attacks infeasible.
- **📂 True In-Place Folder Protection**: Encrypts directory contents in-place without packaging into archives or renaming folders. Applies native Windows `desktop.ini` lock icons.
- **⚡ Dual Experience**:
  - **Desktop GUI**: Sleek emerald & slate dark theme with drag-and-drop batch processing.
  - **Universal Terminal CLI (`gl`)**: High-performance command line available globally in CMD and PowerShell.
- **🖱️ Windows File Explorer Integration**: Native right-click context menus (*"Encrypt with Green Lock"*, *"Decrypt with Green Lock"*), plus custom dark-padlock icons on `.glk` files.
- **🧩 Standalone Portable Decryptor**: Lightweight, zero-dependency standalone decryptor (`GreenLock.PortableDecryptor.exe`) for emergency decryption on air-gapped or guest systems.
- **🔒 Memory Zeroization**: Sensitive cryptographic keys and plaintexts in memory are pinned and wiped with `CryptographicOperations.ZeroMemory` upon disposal.

---

## 🚀 Installation

### Option 1: One-Click Installer (Recommended)

Download the standalone setup wizard:

👉 **[Download GreenLockSetup.exe (v2.4.0)](https://github.com/YOUR_USERNAME/GreenLock/releases/latest/download/GreenLockSetup.exe)**

1. Double-click **`GreenLockSetup.exe`**.
2. Click **Install Now**.
3. **What happens automatically**:
   - Unpacks into `%LOCALAPPDATA%\Programs\GreenLock\` *(No admin rights / UAC prompts required)*.
   - Registers `gl` globally in your `PATH` and PowerShell profile.
   - Adds right-click context menus to Windows Explorer.
   - Sets custom `.glk` document padlock icons and Desktop shortcuts.

---

### Option 2: One-Line Terminal Command

For developers and power users. Open **PowerShell** and run:

```powershell
irm https://raw.githubusercontent.com/YOUR_USERNAME/GreenLock/main/install.ps1 | iex
```

*Downloads the latest release, installs silently in the background, and activates `gl` immediately.*

---

## 💻 CLI Command Reference

Once installed, the `gl` command is accessible from **any Command Prompt or PowerShell window**:

```text
  ____                      _                 _    
 / ___|_ __ ___  ___ _ __  | |    ___   ___  | | __
| |  _| '__/ _ \/ _ \ '_ \ | |   / _ \ / __| | |/ /
| |_| | | |  __/  __/ | | || |__| (_) | (__  |   < 
 \____|_|  \___|\___|_| |_||_____\___/ \___| |_|\_\
 High-Performance Military-Grade Encryption Suite (.NET 8 LTS)
```

### Primary Commands

| Command | Usage | Description |
| :--- | :--- | :--- |
| `gl encrypt <target>` | `gl encrypt report.pdf` | Encrypts file/folder in-place and securely shreds original. Prompts for password securely. |
| `gl encrypt <target> <pass>` | `gl encrypt report.pdf Pass123!` | Encrypts inline with password (ideal for scripts and automations). |
| `gl decrypt <target>` | `gl decrypt report.pdf.glk` | Decrypts target in-place and removes encrypted `.glk` file. Auto-resolves `.glk` extension. |
| `gl decrypt <target> <pass>` | `gl decrypt report.pdf Pass123!` | Decrypts inline with password. |
| `gl -h` | `gl -h` | Displays complete help menu and version information. |

### Pro Security & Audit Commands

| Command | Usage | Description |
| :--- | :--- | :--- |
| `gl wipe <file\|folder> [-f]` | `gl wipe confidential.csv -f` | Cryptographically overwrites target with random bytes, zero-fills, and truncates before deletion. |
| `gl verify <file.glk>` | `gl verify backup.glk [pass]` | Authenticates ciphertext tags and integrity without decrypting plaintext to disk. |
| `gl info <file.glk>` | `gl info backup.glk` | Inspects binary header: cipher suite, Argon2id parameters, salt, and chunk metadata. |
| `gl bench` | `gl bench` | Benchmarks your CPU's Argon2id latency and AES-256-GCM throughput (MB/s). |
| `gl session <vault>` | `gl session Vault/ [pass]` | Mounts an isolated temporary decrypted session for safe document editing. |
| `gl history <vault>` | `gl history Vault/ [pass]` | Lists encrypted multi-generation snapshots and revision history. |
| `gl rollback <vault> <id>` | `gl rollback Vault/ 2` | Restores an encrypted vault back to a previous generation snapshot. |

### Command Flags

- `-k`, `--keep`: Preserves the original file/folder instead of automatic removal.
- `-p`, `--privacy`: Obfuscates all filenames and subfolder structures using randomized UUIDs.
- `-f`, `--force`: Bypasses confirmation prompts for automated scripts.

---

## 🛡️ Cryptographic Architecture

```text
[ User Password ] ───► [ Argon2id KDF ] ───► [ Master Key (256-bit) ]
                             │
                             ├─► Memory: 64 MB
                             ├─► Iterations: 3 passes
                             └─► Parallelism: 4 threads
                                              │
 [ Data Encryption Key (DEK) ] ◄──────────────┘  (AES Key Wrap - RFC 3394)
           │
           ▼
 [ Plaintext File / Stream ]
           │
           ├─► Chunked into 1 MB blocks
           ├─► 96-bit Unique Nonce per chunk (Counter-derived)
           ├─► AES-256-GCM Encrypted
           └─► 128-bit Authentication Tag appended per chunk
```

- **Cipher Suite**: AES-256-GCM (Galois/Counter Mode).
- **Key Derivation**: Argon2id conforming to RFC 9106.
- **Envelope Encryption**: Files use independent random 256-bit Data Encryption Keys (DEKs) wrapped with the Argon2id Master Key.
- **Tamper Resistance**: Any bit modification in ciphertext, salt, nonce, or metadata causes an immediate authentication exception prior to writing plaintext.

---

## 📁 In-Place Folder Locking

Green Lock locks directories **in-place**:
1. Does **not** compress folders into cumbersome monolithic ZIP files.
2. Does **not** append ugly `.glkfolder` extensions or rename the directory.
3. Automatically applies the Windows system lock badge via `desktop.ini` and icon resources.
4. Leaves zero temporary plaintext artifacts during normal operation.

---

## 🏗️ Project Architecture

```text
GL/
├── docs/                             # 16 Engineering Specification Documents (PDF)
├── src/
│   ├── GreenLock.Core/               # Domain models, secret wrappers, result types
│   ├── GreenLock.Crypto/             # Argon2id KDF, AES-GCM engine, key wrapping
│   ├── GreenLock.Format/             # .glk binary file format serializer & parser
│   ├── GreenLock.Storage/            # Atomic staging, rollback, version history
│   ├── GreenLock.Application/        # Shell integration & in-place folder locking
│   ├── GreenLock.Cli/                # Console interface ('gl' and 'glk')
│   ├── GreenLock.UI/                 # Hardware-accelerated WPF Desktop GUI
│   ├── GreenLock.PortableDecryptor/  # Zero-dependency portable decryptor
│   └── GreenLock.Installer/          # Single-file setup wizard (GreenLockSetup.exe)
├── tests/
│   └── GreenLock.Tests/              # 55 unit and integration tests (xUnit)
├── GreenLock.sln                     # Visual Studio Solution
├── build.bat                         # Automated build script
├── test.bat                          # Automated test runner
├── publish.bat                       # Automated release publisher
└── install.ps1                       # Automated one-line terminal installer
```

---

## 🛠️ Building from Source

### Prerequisites
- Windows 10 or 11 (64-bit)
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Python 3.8+ (optional, for asset bundling scripts)

### Build Solution
```cmd
git clone https://github.com/YOUR_USERNAME/GreenLock.git
cd GreenLock
build.bat
```

### Run Test Suite
```cmd
test.bat
```
*(Runs all 55 cryptographic, storage, format, and session test suites).*

### Publish Binaries
```cmd
publish.bat
```
Output executables and installers will be generated under `publish/`.

---

## 📜 Specifications & Documentation

The [`docs/`](docs/) directory includes complete architecture and technical specifications:
- **CDSS**: Cryptographic Design and Security Specification
- **EFFS**: Encrypted File Format Specification
- **DBSS**: Database and Storage Specification
- **STM**: Security and Threat Model
- **SAIS**: Software Architecture & Interface Specification
- **SRS & PRD**: Requirements & Product Documentation

---

## 📄 License

This project is licensed under the **MIT License** — see the [LICENSE](LICENSE) file for details.
