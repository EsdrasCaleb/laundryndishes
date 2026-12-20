# Laundry & Dishes (LnD) – LLM TestGen 🧪🤖

**Tired of AI generating the art while leaving all the boring parts to you?** Control the art and let AI handle the chores. **Laundry & Dishes (LnD)** is an automated Unity Editor extension (minimum **Unity 6.3 LTS / `6000.3`**) that generates, validates, organizes, and runs EditMode and PlayMode unit tests from scripts, scenes, prefabs, and GameObjects—or lets you copy a cron/task snippet and generate tests while you sleep.

Developed as part of **Esdras Caleb's Ph.D. research thesis** and presented at the [IEEE Conference on Games](https://ieeexplore.ieee.org/document/11778675), LnD aims to complement existing game development pipelines with practical QA automation.

- **Research Survey (optional):** [https://esdrascaleb.github.io/surveyLnD/](https://esdrascaleb.github.io/surveyLnD/)
- **Repository (Git / UPM):** [https://github.com/EsdrasCaleb/laundryndishes](https://github.com/EsdrasCaleb/laundryndishes)
- **Telemetry:** Strictly opt-in, governed by RCLE terms, with local storage, SHA-256 path hashing, and remote deletion support.

---

## 📦 Installation

### Option 1: Git / Unity Package Manager (UPM)
Install directly using the repository's `package.json`:
- Repository: `https://github.com/EsdrasCaleb/laundryndishes`

### Option 2: Unity Asset Store
Import the package into your Unity 6.3+ project (`Tools/Utilities`).

---

## ⚡ Quick Setup Guide

1. **Open Setup Wizard:** Launch **`Window > LnD Test Generation > Setup Wizard`** (or from the Test Dashboard / Project Settings).
2. **Fill Missing Architecture & Database:** Run Quick Setup (non-destructive: preserves existing settings unless you explicitly click defaults or presets) to detect/create your `.asmdef` files and link/create your active `TestDatabase`.
3. **Configure LLM Provider:** Open **Model Config** (or `Project Settings > Project/LnD Test Generation`), choose the recommended OpenAI-compatible endpoint (such as **NVIDIA NIM**, obtaining a key at [build.nvidia.com/settings/api-keys](https://build.nvidia.com/settings/api-keys)) or any OpenAI-compatible provider you prefer. Credentials stay local in `EditorPrefs`.
4. **Finish Setup:** Review the summary and click **`Finish Setup`**.

---

## 🚀 Step-by-Step Usage Guide

### 1. Generate Tests (Test Generator Hub)
1. Target a C# script, prefab, or GameObject (e.g., via the Hub window / context menu).
2. Select the methods you want to cover.
   - If tests already exist for a method and **Enable Test Case** is off, creation stays blocked.
   - If **Enable Test Case** is on, you can generate **incremental test cases**: LnD passes existing scenarios (`TestScenarioItem`) to avoid duplicates, reuses the saved method intention when `LastSutModifiedUtcMs` shows the SUT hasn't changed, and stops cleanly if no new scenarios are returned.
3. Monitor the monotonic progress bar (`Method X/Y` and `Test Case X/Y`, reaching 100% only at the end).
4. When finished, confirm the **Domain Reload** prompt to compile the new tests and close the Hub (or choose not to reload right away).

### 2. Manage & Run Tests (Test Dashboard)
1. Open **`Window > LnD Test Generation > Test Dashboard`**.
2. Filter by search, status (`All`, `Outdated`, `Failed`), or mode (`All Modes`, `EditMode`, `PlayMode`).
3. Click **Run All Tests**, **Run Visible**, or **Run** on a single row to execute EditMode/PlayMode batches.
   - `GlobalTestListener` protects conclusive states (`Passed` / `Failed`) so inconclusive results never overwrite them.
4. Use **Delete**, **Delete Failed Tests**, or **Delete Outdated & Failed** to clean up stale scripts—automatic test regeneration has been removed in favor of explicit generation and deletion.
5. Domain reload triggers synchronization via `[DidReloadScripts]` and `TestDatabase.RunManualCheckAndSync()` instead of background watchers.

### 3. CLI, Cron & CI/CD Automation
1. Go to **`Project Settings > Project/LnD Test Generation > CLI / Batch Automation`**.
2. Click **Copy CLI Command for This OS** for a ready-to-run headless batch command (close the Unity Editor before running it on the same project).
3. If the project is a Git repository (`.git`), use **Create CI to Execute Tests** (detects existing `.github/workflows` or `.gitlab-ci.yml` before prompting to overwrite).
4. Set the hour/minute under **Scheduled Generation (Cron / Task)** and copy the snippet to schedule it manually in your OS scheduler.

---

## ⚙️ Why Assembly Definitions (`.asmdef`) Are Required

- **Roslyn In-Memory Compilation:** LnD uses `Microsoft.CodeAnalysis.CSharp` (Roslyn) to validate generated code before writing to disk, relying on `.asmdef` boundaries to resolve namespaces and types.
- **Test Isolation:** PlayMode and Editor tests require dedicated test assemblies referencing `UnityEngine.TestRunner` and `nunit.framework`.
- **Dependency Mapping:** Linking runtime code to an `.asmdef` scopes context cleanly and helps avoid circular references.

---

## 💻 Local Model Execution (Experimental)

> **Notice:** Local LLM execution is currently **experimental and not recommended** for general use. If you want to run a local model and hit issues with the built-in implementation, we recommend using **llama.cpp** directly.

LnD integrates internal runtime libraries and **LLamaSharp** support, which can download a matching `llama.cpp` backend for your setup when using `LlamaCppDirect` in `LnD Settings` and pointing **GGUF Model File Path** to a local GGUF model of your choice.

### Example GGUF Models
- **[Qwen 3.5 9B Super-Coder (Q4_0)](https://huggingface.co/jica98/qwen3.5-9B-super-coder/resolve/main/qwen3.5-9B-super-coder.Q4_0.gguf?download=true)** — Higher capacity for complex classes (~6GB+ VRAM).
- **[Qwen 3.5 4B Super-Coder (Q4_0)](https://huggingface.co/jica98/qwen3.5-4B-super-coder/resolve/main/qwen3.5-4B-super-coder.Q4_0.gguf?download=true)** — Lighter footprint for faster local runs (~3GB+ VRAM).

---

## 🏗️ Core Architecture & Performance

- **Zero Garbage Validation:** Roslyn checks candidate code before saving final test assets.
- **Incremental Context & Reuse:** Combines `LastSutModifiedUtcMs` staleness tracking, existing test case deduplication, and Scriban templates.
- **Centralized Sync & Telemetry:** `[DidReloadScripts]` synchronization, `TestDatabase` metadata, and opt-in RCLE telemetry.