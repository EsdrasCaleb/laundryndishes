# Laundry & Dishes (LnD) – LLM TestGen 🧪🤖

Tired of AI generating the art while leaving all the boring parts to you? Your problems are over: **you control the art, and let AI handle the chores.** Generate EditMode and PlayMode unit tests from scripts, scenes, prefabs, and GameObjects — or schedule a cron/task snippet and let AI write your tests while you sleep.

**Laundry & Dishes (LnD)** is an automated testing editor plugin for **Unity 6.3 LTS (`6000.3`)** designed to eliminate the repetitive chore of writing and maintaining unit tests. Developed as part of **Esdras Caleb's Ph.D. research thesis** (presented at the [IEEE Conference on Games](https://ieeexplore.ieee.org/document/11778675)), it combines LLMs, Scriban prompt templates, and Roslyn in-memory compilation checks with a centralized Test Dashboard.

---

## 📦 Installation

### Via Git / Unity Package Manager (UPM)
Install directly from the repository using `package.json`:

- Repository: `https://github.com/EsdrasCaleb/laundryndishes`
- In Unity: **Window > Package Management > Package Manager > + > Install package from git URL...**

### Via Unity Asset Store
Import the package into a project running **Unity `6000.3` (Unity 6.3 LTS)** with the Unity Test Framework available.

---

## ⚡ Quick Setup Guide

1. **Open the Setup Wizard:** Launch it from the Unity menu (`LnD Test Generation > Setup Wizard` or your configured menu item) and review/link your assemblies and active `TestDatabase` (existing settings are preserved unless explicitly overwritten).
2. **Configure Your LLM Provider:**
   - **Recommended (Cloud / OpenAI-compatible):** Use **NVIDIA NIM** (`https://integrate.api.nvidia.com/v1/chat/completions`), generate an API key at [NVIDIA NIM API Keys](https://build.nvidia.com/settings/api-keys), and paste it in the Wizard or **Project Settings > Project/LnD Test Generation** (credentials stay local in `EditorPrefs`).
   - **Any model you prefer:** Any OpenAI-compatible endpoint/model you like can also be configured in **Project Settings**.
3. **Verify Generation Strategy:** Adjust presets, intention/test-case toggles, enhancement/correction limits, and click **Finish Setup**.

---

## 📖 Step-by-Step Usage Guide

### 1. Generate Tests in the Editor (`Test Generator Hub`)
1. Select one or more C# scripts, a `GameObject` in the hierarchy, or a prefab asset, then open **Test Generator Hub**.
2. Review the detected context (Scene, Prefab, Object, or standalone script) and check the methods you want to cover.
   - If `EnableTestCase` is **off**, methods that already have generated tests stay locked so you don't duplicate them.
   - If `EnableTestCase` is **on**, you can generate **incremental test cases** for methods that already have tests: existing scenarios are sent as context to avoid duplicates, and the saved method intention is reused unless the SUT changed (`LastSutModifiedUtcMs`).
3. Click **Generate Tests for Selected Methods**.
4. Track progress in the integrated bar (`Method X/Y`, `Test Case A/B`, monotonic progress up to `100%` at completion).
5. When generation finishes, choose whether to **run Domain Reload and close** the hub or keep it open and reload later.

### 2. Manage & Run Tests (`LnD Test Dashboard`)
1. Open **Window > LnD Test Generation > Test Dashboard**.
2. Filter tests by search text, quick status (`All`, `Outdated`, `Failed`), or mode (`All Modes`, `EditMode`, `PlayMode`).
3. Use **Run All Tests**, **Run Visible**, or per-row **Run** to execute EditMode/PlayMode batches.
   - Conclusive results (`Passed` / `Failed`) are protected from being overwritten by inconclusive states (`Inconclusive`, `Skipped`, `Unknown`).
4. Use **Delete**, **Delete Failed Tests**, or **Delete Outdated & Failed** to clean up stale assets safely.

### 3. CLI, Cron & CI Automation
1. Open **Project Settings > Project/LnD Test Generation** and scroll to **CLI / Batch Automation**.
2. Click **Copy CLI Command for This OS** to copy the headless batch command for `LaundryNDishes.Core.LndCommandLineInterface.GenerateProjectTests` (close the Unity Editor before running it on the same project).
3. Configure the desired hour/minute under **Scheduled Generation (Cron / Task)** and copy the snippet to schedule it in your OS scheduler.
4. If the project is inside a `.git` repository, use **Create CI to Execute Tests** to scaffold a workflow (checking existing `.github` / `.gitlab` configs before overwriting).

---

## ⚙️ Why Assembly Definitions (`.asmdef`) Are Required

- **Roslyn In-Memory Compilation:** Validates generated C# code against bounded assembly metadata before disk writes/recompiles.
- **Test Isolation:** Keeps EditMode and PlayMode tests properly separated with `UnityEngine.TestRunner` and `nunit.framework` references.
- **Dependency Mapping:** Helps scope context cleanly and prevent circular references.

---

## 💻 Local LLM Execution (Experimental)

> **Notice:** Built-in local LLM execution is currently **experimental and not recommended** for general use. If you want to run a local model and hit issues with the plugin's implementation, we recommend using **`llama.cpp` directly**.

- **Runtime integration:** LnD includes internal runtime libraries and **`LLamaSharp`** support, which can download a matching `llama.cpp` backend for your setup when using local mode.
- **Configuration:** Switch **Connection Type** to `LlamaCppDirect` in **Project Settings > Project/LnD Test Generation** and select your local `.gguf` model file (either a recommended coding model or any GGUF model you prefer).

---

## 🏗️ Core Architecture & Privacy

- **Domain-Reload Sync:** Uses `[DidReloadScripts]` synchronization and `TestDatabase` metadata instead of fragile continuous background watchers.
- **Incremental Deduplication:** Tracks SUT timestamps (`LastSutModifiedUtcMs`) and existing test scenarios to avoid redundant generation.
- **Opt-In Research Telemetry:** Disabled by default; governed by RCLE terms with local storage, SHA-256 path hashing, and remote deletion support.
- **Optional Survey:** If you test LnD in your workflow, you can share optional feedback at [surveyLnD](https://esdrascaleb.github.io/surveyLnD/).