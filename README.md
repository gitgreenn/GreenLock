<div align="center">

# 🔒 Green Lock (GL)
### High-Performance In-Place File & Folder Encryption Suite for Windows

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20(x64)-0078D6?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/gitgreenn/GreenLock)
[![Framework](https://img.shields.io/badge/.NET-8.0%20LTS-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Cipher](https://img.shields.io/badge/Cipher-AES--256--GCM-00B0FF?style=for-the-badge&logo=security&logoColor=white)](https://en.wikipedia.org/wiki/Galois/Counter_Mode)
[![KDF](https://img.shields.io/badge/KDF-Argon2id-10B981?style=for-the-badge)](https://en.wikipedia.org/wiki/Argon2)
[![Tests](https://img.shields.io/badge/Tests-55%20Passed%20(100%25)-brightgreen?style=for-the-badge)](https://github.com/gitgreenn/GreenLock)
[![Code Signing](https://img.shields.io/badge/Signed-Authenticode%20(gitgreen)-2ea44f?style=for-the-badge&logo=shield)](https://github.com/gitgreenn/GreenLock)
[![License](https://img.shields.io/badge/License-MIT-green.svg?style=for-the-badge)](LICENSE)

<br/>

<p align="center">
  <b>Green Lock</b> is an enterprise-grade, memory-safe cryptographic suite engineered for Windows. Providing zero-leakage, authenticated in-place encryption for files and directories via a hardware-accelerated <b>WPF Desktop GUI</b>, a multi-threaded <b>Terminal CLI (<code>gl</code>)</b>, and seamless <b>Windows File Explorer shell integration</b>.
</p>

[⬇️ **Download Installer (v2.4.0)**](https://github.com/gitgreenn/GreenLock/releases/latest/download/GreenLockSetup.exe) • [📦 **Download ZIP Package**](https://github.com/gitgreenn/GreenLock/releases/latest/download/GreenLockSetup.zip) • [📖 **Architecture**](#-cryptographic-architecture) • [💻 **CLI Reference**](#-cli-command-reference-gl--glk) • [🛡️ **SmartScreen & Trust**](#-windows-defender--smartscreen-notice)

</div>

---

## 📑 Table of Contents

- [✨ Key Features](#-key-features)
- [🚀 Installation & Setup](#-installation--setup)
  - [Method 1: One-Click GUI Installer (Recommended)](#method-1-one-click-gui-installer-recommended)
  - [Method 2: One-Line PowerShell Terminal Install](#method-2-one-line-powershell-terminal-install)
  - [Method 3: Portable Decryptor (Air-Gapped / USB)](#method-3-portable-decryptor-air-gapped--usb)
- [🛡️ Windows Defender & SmartScreen Notice](#-windows-defender--smartscreen-notice)
- [💻 CLI Command Reference (`gl` / `glk`)](#-cli-command-reference-gl--glk)
  - [Primary Commands](#primary-commands)
  - [Pro Security & Audit Commands](#pro-security--audit-commands)
  - [Operational Flags](#operational-flags)
  - [Practical CLI Workflows](#practical-cli-workflows)
- [🛡️ Cryptographic Architecture](#-cryptographic-architecture)
  - [Binary Format Specification (EFFS v1.1)](#binary-format-specification-effs-v11)
  - [Key Hierarchy & Derivation](#key-hierarchy--derivation)
- [📁 In-Place Folder Locking (EMS v1.0)](#-in-place-folder-locking-ems-v10)
- [🏗️ Solution Architecture](#-solution-architecture)
- [🛠️ Building From Source](#-building-from-source)
- [📜 Engineering Specifications](#-engineering-specifications)
- [📄 License & Authors](#-license--authors)

---

## ✨ Key Features

- **🛡️ Authenticated Military-Grade Encryption**: Full implementation of **AES-256-GCM** (Galois/Counter Mode) with 128-bit authentication tags per 1 MB stream chunk. Prevents tampering, bit-flipping, truncation, and chosen-ciphertext attacks (IND-CCA2 secure).
- **🔑 GPU-Resistant Key Derivation**: Hardened with **Argon2id** (64 MB RAM, 3 iterations, 4 threads, RFC 9106) to nullify brute-force attacks via parallel GPU clusters or ASICs.
- **📂 True In-Place Directory Protection**: Locks folder trees directly in-place without slow monolithic archiving. Applies dynamic Windows `desktop.ini` lock badging.
- **🖥️ Responsive Hardware-Accelerated GUI**: Beautiful, high-DPI WPF desktop interface featuring smooth transitions, drag-and-drop batch processing, responsive multi-file encryption, and interactive settings.
- **⚡ Universal Console CLI (`gl` & `glk`)**: High-performance, zero-overhead terminal application pre-configured in your system `PATH` and PowerShell profile.
- **🖱️ Windows File Explorer Integration**: Native cascading right-click menus (*"Encrypt with Green Lock"*, *"Decrypt with Green Lock"*) and custom dark-padlock file icons for `.glk` and `.glkfolder` payloads.
- **🧩 Standalone Portable Decryptor**: Self-contained zero-dependency decryptor (`GreenLock.PortableDecryptor.exe`) that runs on any modern Windows system without prerequisites.
- **🧹 Memory Sanitization (Zeroization)**: All plaintext passwords, raw keys, and unmanaged memory spans are pinned and wiped with `CryptographicOperations.ZeroMemory` immediately upon completion.
- **🗂️ Encrypted Versioning & Rollback**: Automatic encrypted generational snapshots for directories with multi-point differential rollback capabilities.

---

## 🚀 Installation & Setup

### Method 1: One-Click GUI Installer (Recommended)

Download the self-contained installer wizard:

👉 **[Download GreenLockSetup.exe (v2.4.0)](https://github.com/gitgreenn/GreenLock/releases/latest/download/GreenLockSetup.exe)** *(~132 MB — No .NET installation required)*

1. Run **`GreenLockSetup.exe`**.
2. Click **Install Now**.
3. **Automated Setup Steps**:
   - Extracts the optimized shared-runtime suite into `%LOCALAPPDATA%\Programs\GreenLock\`.
   - Adds `gl`, `glk`, and `greenlock` globally to your user `PATH`.
   - Configures PowerShell CLI aliases.
   - Registers Windows Explorer cascading right-click context menus.
   - Creates Desktop & Start Menu shortcuts and launches Green Lock.

---

### Method 2: One-Line PowerShell Terminal Install

For developers, automated deployment scripts, or remote setups, open **PowerShell** and run:

```powershell
irm https://raw.githubusercontent.com/gitgreenn/GreenLock/main/install.ps1 | iex
```

*Fetches the latest signed release, verifies archive checksums, deploys the binaries silently, and updates the active environment.*

---

### Method 3: Portable Decryptor (Air-Gapped / USB)

For emergency field decryption on systems without Green Lock installed, extract **`GreenLock.PortableDecryptor.exe`**:

```cmd
GreenLock.PortableDecryptor.exe confidential_contract.pdf.glk
```

Supports single-file `.glk` documents and `.glkfolder` directory structures with zero external runtime dependencies.

---

## 🛡️ Windows Defender & SmartScreen Notice

### Why Windows Displays a Warning on Fresh Downloads

When downloading newly released binaries from GitHub, Microsoft Defender SmartScreen or Edge may display:
> *"GreenLockSetup.exe isn't commonly downloaded. Make sure you trust GreenLockSetup.exe before you open it."*

#### 1. Cloud Reputation System
Microsoft SmartScreen uses automated telemetry reputation. When a brand-new release hash is uploaded to GitHub with zero download history, Microsoft flags it automatically until the download threshold is reached.
- Click **"..."** &rarr; **"Keep"** &rarr; **"Show more"** &rarr; **"Keep anyway"**.
- On the purple/blue screen, click **"More info"** &rarr; **"Run anyway"**.

#### 2. Digital Certificate Verification (`CN=gitgreen`)
All Green Lock binaries are digitally signed with an Authenticode certificate (`CN=gitgreen`, SHA-256). To configure Windows to recognize `gitgreen` as a trusted publisher with zero warnings on your system:

1. Locate the **`Trust_Publisher_gitgreen.cmd`** script and **`gitgreen.cer`** included in the download package.
2. Right-click **`Trust_Publisher_gitgreen.cmd`** and select **Run as administrator** (or run directly for current user).
3. The certificate is installed into your machine's **Trusted Root** and **Trusted Publishers** store.
4. Windows UAC will subsequently display:
   > **Verified Publisher: gitgreen**

---

## 💻 CLI Command Reference (`gl` / `glk`)

Green Lock provides a high-performance, command-line interface accessible from any CMD or PowerShell session:

```text
  ____                      _                 _    
 / ___|_ __ ___  ___ _ __  | |    ___   ___  | | __
| |  _| '__/ _ \/ _ \ '_ \ | |   / _ \ / __| | |/ /
| |_| | | |  __/  __/ | | || |__| (_) | (__  |   < 
 \____|_|  \___|\___|_| |_||_____\___/ \___| |_|\_\
 High-Performance Military-Grade Encryption Suite (.NET 8 LTS)
```

### Primary Commands

| Command | Syntax | Description |
| :--- | :--- | :--- |
| **`encrypt`** | `gl encrypt <file\|folder> [pass] [-k] [-p]` | Encrypts target in-place, creates `.glk` or locked folder, securely shreds original. |
| **`decrypt`** | `gl decrypt <file\|folder> [pass] [-k]` | Authenticates and decrypts target in-place. Auto-resolves extensions. |
| **`help`** | `gl -h` or `gl --help` | Outputs full command matrix, active engine version, and flag reference. |

---

### Pro Security & Audit Commands

| Command | Syntax | Description |
| :--- | :--- | :--- |
| **`wipe`** | `gl wipe <file\|folder> [-f]` | DoD 5220.22-M cryptographically shreds target with random passes, zero-wipe, and truncation. |
| **`verify`** | `gl verify <file.glk> [pass]` | Authenticates ciphertext tags and header MACs without decrypting payload to disk. |
| **`info`** | `gl info <file.glk>` | Dumps binary header: cipher suite, Argon2id salt/cost params, and chunk metadata. |
| **`bench`** | `gl bench` | Benchmarks local CPU Argon2id derivation latency and hardware AES-NI throughput (MB/s). |
| **`session`** | `gl session <vaultFolder> [pass]` | Mounts an isolated volatile workspace for editing, auto-re-encrypting upon exit. |
| **`history`** | `gl history <vaultFolder> [pass]` | Inspects encrypted generational snapshots and chronological change logs. |
| **`rollback`**| `gl rollback <vaultFolder> <genId>` | Atomically reverts directory contents to a verified earlier snapshot ID. |

---

### Operational Flags

- `-k`, `--keep`: Preserves original unencrypted files/folders instead of securely shredding them.
- `-p`, `--privacy`: Obfuscates internal directory structures and filenames into randomized UUIDs.
- `-f`, `--force`: Bypasses user confirmation prompts for headless CI/CD scripts and batch automation.

---

### Practical CLI Workflows

```powershell
# 1. Encrypt a file (prompts securely with hidden input)
gl encrypt financial_report.xlsx

# 2. Encrypt an entire directory tree in-place with privacy UUID obfuscation
gl encrypt Documents/ --privacy

# 3. Decrypt an archive directly
gl decrypt financial_report.xlsx.glk MyPassword123!

# 4. Cryptographically shred sensitive files beyond forensic recovery
gl wipe confidential_leak.db --force

# 5. Verify archive integrity on disk without writing plaintext
gl verify backup_vault.glk

# 6. Test CPU cryptographic hardware throughput
gl bench
```

---

## 🛡️ Cryptographic Architecture

```text
[ User Password ] ───► [ Argon2id KDF (RFC 9106) ] ───► [ Master Key (256-bit) ]
                              │
                              ├─► Memory Cost: 64 MB
                              ├─► Time Cost:   3 Iterations
                              └─► Parallelism: 4 Threads
                                               │
  [ Random Data Encryption Key (DEK) ] ◄───────┘  (AES Key Wrap - RFC 3394)
            │
            ▼
  [ Plaintext Data Stream ]
            │
            ├─► Segmented into 1 MB Chunks
            ├─► Monotonically incrementing 96-bit Nonce per chunk
            ├─► Authenticated AES-256-GCM Cipher
            └─► 128-bit Authentication Tag appended per chunk
```

### Binary Format Specification (EFFS v1.1)

Green Lock encrypts all files into the **Encrypted File Format Specification (EFFS v1.1)** standard:

```text
+---------------------------------------------------------------------------------+
| Magic: "GLK\x01" (4 Bytes) | Version (2B) | CipherSuite: 0x0001 (AES-256-GCM)   |
+---------------------------------------------------------------------------------+
| Argon2id Salt (16B) | KDF Parameters (Mem: 64MB, Iter: 3, Threads: 4) (12B)     |
+---------------------------------------------------------------------------------+
| Master Nonce / IV (12B) | Wrapped Key Slot (RFC 3394 AES Key Wrap) (40B)        |
+---------------------------------------------------------------------------------+
| Chunk Size (4B) | Total Chunks (8B) | Original File Length (8B)                 |
+---------------------------------------------------------------------------------+
| Encrypted Header MAC (16B)                                                      |
+=================================================================================+
| Chunk #0: [ Length (4B) | Nonce (12B) | Ciphertext (1MB) | Auth Tag (16B) ]     |
| Chunk #1: [ Length (4B) | Nonce (12B) | Ciphertext (1MB) | Auth Tag (16B) ]     |
| ...                                                                             |
| Chunk #N: [ Length (4B) | Nonce (12B) | Ciphertext (var) | Auth Tag (16B) ]     |
+---------------------------------------------------------------------------------+
```

### Key Hierarchy & Derivation

1. **Entropy Generation**: A cryptographically secure random 256-bit Data Encryption Key (DEK) is generated via `RandomNumberGenerator.GetBytes(32)`.
2. **Key Wrapping (RFC 3394)**: The DEK is encrypted under the Argon2id-derived Master Key using NIST SP 800-38F Key Wrap.
3. **Chunked Isolation**: Each 1 MB chunk receives a dedicated, non-repeating 96-bit nonce composed of a 64-bit initialization prefix combined with a 32-bit chunk index.
4. **Independent Verifiability**: Any corrupted byte causes an immediate `CryptographicException` on that exact block, preventing bit-flipping and padding oracle attacks.

---

## 📁 In-Place Folder Locking (EMS v1.0)

Unlike legacy archivers that compress folders into giant monolithic ZIP files, Green Lock operates **in-place**:

1. **No Monolithic Bloat**: Avoids doubling disk usage by encrypting each contained item in its existing folder topology.
2. **Encrypted Manifest (EMS)**: File paths, directory hierarchies, permissions, timestamps, and hashes are serialized into an encrypted manifest.
3. **Optional Privacy Mode (`--privacy`)**: Renames internal files and folders to randomized UUIDs so directory structure and filenames reveal zero intelligence.
4. **Windows System Locking Badge**: Injects Windows `desktop.ini` attributes to visually reflect protected lock status inside File Explorer.
5. **Atomic Transactions**: Utilizes `.glstaging` journals to guarantee directory recovery in case of system power loss or process interruption.

---

## 🏗️ Solution Architecture

The solution follows clean architectural separation across 9 modular projects:

```text
GreenLock/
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
├── GreenLock.sln                     # Visual Studio 2022 Solution
├── build.bat                         # Automated debug/release solution build
├── test.bat                          # Automated test suite executor
├── publish.bat                       # Automated master publishing script
├── build_optimized_suite.py          # Deduplication & Authenticode packaging pipeline
└── install.ps1                       # One-line terminal installation script
```

---

## 🛠️ Building From Source

### Prerequisites

- **Windows 10 / 11 (x64)**
- **[.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)**
- **Python 3.8+** (for packaging pipeline)
- **PowerShell 5.1+**

### 1. Clone Repository

```bash
git clone https://github.com/gitgreenn/GreenLock.git
cd GreenLock
```

### 2. Build Solution

```cmd
build.bat
```

### 3. Run Test Suite

```cmd
test.bat
```
*(Executes all 55 cryptographic, storage, format, and multi-version tests with 100% pass rate).*

### 4. Build Optimized Self-Contained Installer

To compile the deduplicated shared runtime suite and generate the signed `GreenLockSetup.exe`:

```cmd
python build_optimized_suite.py
```

Deliverables are packaged and signed into `C:\Users\<User>\Desktop\GreenLock-Optimized\`.

---

## 📜 Engineering Specifications

Comprehensive engineering and formal architectural specifications are located in the [`docs/`](docs/) directory:

| Document | Name | Subject |
| :--- | :--- | :--- |
| **APIIS** | API & Interface Specification | Public service contracts and SDK definitions |
| **CDS / CDSS** | Cryptographic Design & Security Specification | Cipher suites, key hierarchies, and nonce security |
| **EFFS** | Encrypted File Format Specification | Binary header format, chunk structures, MACs |
| **EMS** | Encrypted Manifest Specification | Directory manifest schema and transactional safety |
| **DBSS** | Database & Storage Specification | Generational versioning, rollback journals, atomic staging |
| **STM** | Security & Threat Model | Threat vectors, side-channel mitigations, memory defense |
| **SA / SAIS** | System Architecture Specification | Cross-layer component design and lifecycle rules |
| **STP** | Software Test Plan | Verification matrices, unit, fuzzing, and integration tests |
| **UIUX** | UI-UX Specification | WPF layout system, accessibility, responsive breakpoints |

---

## 📄 License & Authors

- **Author**: Sabuj Biswas
- **Organization**: Green Lock Security
- **License**: Licensed under the **[MIT License](LICENSE)** — free for personal and commercial use.

---

<div align="center">
  <sub>Engineered with precision for Windows • Developed with .NET 8 LTS</sub><br/>
  <b>Green Lock Security Suite © 2026. All rights reserved.</b>
</div>
