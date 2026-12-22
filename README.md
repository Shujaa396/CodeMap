# CodeMap — Software Dependency Explorer

<p align="center">
  <strong>Understand the structure behind your C# code.</strong><br/>
  A Windows desktop application for source analysis, interactive dependency exploration and architecture insights.
</p>

<p align="center">
  <a href="https://codemap-explorer.vercel.app"><img alt="Project website" src="https://img.shields.io/badge/Project%20Website-Vercel-000000?logo=vercel&logoColor=white"></a>
  <a href="https://github.com/Shujaa396/CodeMap/releases/tag/v1.0.0"><img alt="Latest release" src="https://img.shields.io/badge/Release-v1.0.0-2563eb"></a>
  <img alt="Platform" src="https://img.shields.io/badge/Platform-Windows%20x64-0078D4?logo=windows&logoColor=white">
  <img alt=".NET" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <img alt="License" src="https://img.shields.io/badge/License-See%20repository-lightgrey">
</p>

## Technology stack

<p>
  <img alt="C#" src="https://img.shields.io/badge/C%23-9B4F96?logo=csharp&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET%2010-512BD4?logo=dotnet&logoColor=white">
  <img alt="WPF" src="https://img.shields.io/badge/WPF-XAML-0078D4?logo=windows&logoColor=white">
  <img alt="Roslyn" src="https://img.shields.io/badge/Roslyn-Compiler%20Platform-5C2D91">
  <img alt="SQLite" src="https://img.shields.io/badge/SQLite-Database-003B57?logo=sqlite&logoColor=white">
  <img alt="Visual Studio" src="https://img.shields.io/badge/Visual%20Studio-IDE-5C2D91?logo=visualstudio&logoColor=white">
  <img alt="GitHub" src="https://img.shields.io/badge/GitHub-Source-181717?logo=github&logoColor=white">
  <img alt="Vercel" src="https://img.shields.io/badge/Vercel-Project%20site-000000?logo=vercel&logoColor=white">
</p>

## Project overview

CodeMap is a Windows desktop application that analyzes C# source files and presents a searchable component inventory, an interactive dependency graph, architecture findings, and exportable reports. Analysis is performed locally; CodeMap does not build or execute imported projects.

**Project website:** [codemap-explorer.vercel.app](https://codemap-explorer.vercel.app)  
**Download:** [CodeMap v1.0.0 — Windows x64](https://github.com/Shujaa396/CodeMap/releases/tag/v1.0.0)

## Interface preview

The image below is an illustrative interface preview for the project website, not a direct screenshot from the running WPF application. Actual application screenshots can be added under `docs/screenshots/` after capturing them from the published desktop build.

![Illustrative CodeMap dependency graph interface preview](website/assets/codemap-interface-preview.svg)

## Problem statement

Understanding how types in an unfamiliar codebase relate can require substantial manual browsing. CodeMap uses static source analysis to identify declared types and selected relationships, then makes those results explorable as a graph and architecture summary.

## Objectives

- Import a local C# project folder and discover project metadata and source files.
- Extract classes, interfaces, structs, enums, namespaces, methods, properties, and source locations.
- Resolve type relationships where Roslyn can identify symbols and retain partial findings when source has syntax errors.
- Explore directed dependencies and run breadth-first search, depth-first search, and directed cycle detection.
- Save analysis history locally and export JSON and CSV reports.

## Technologies

- **C# and .NET 10** (`net10.0-windows`)
- **WPF with XAML** and MVVM-style view models/commands
- **Microsoft Roslyn** (`Microsoft.CodeAnalysis.CSharp`)
- **SQLite** (`Microsoft.Data.Sqlite`)
- Built-in WPF Canvas-based graph rendering
- **Visual Studio 2026** for development

## Architecture

- **Views:** `MainWindow.xaml` hosts the dashboard, project import, Code Explorer, dependency graph, architecture analysis, history, and settings pages. `DependencyGraphControl` renders graph edges and nodes and handles pointer interactions.
- **View models:** `MainViewModel`, `GraphViewModel`, and `ArchitectureAnalysisViewModel` coordinate UI state and commands.
- **Services:** `ProjectImporterService` discovers files; `CodeAnalyzerService` parses C# with Roslyn; `DependencyAnalyzerService` maps extracted references to graph edges; `DatabaseService` stores/restores analysis snapshots; `ReportExportService` writes JSON and CSV.
- **Models and algorithms:** component and dependency records form a directed graph. BFS and DFS traverse outgoing dependencies; Tarjan's algorithm identifies strongly connected cycle groups.

## Main features

- Folder import, project/solution discovery (`.csproj`, `.sln`, `.slnx`), recursive `.cs` scanning, generated-folder exclusions, progress, and cancellation.
- Searchable Code Explorer with component type filters and source locations.
- Interactive dependency graph with component/relationship filters, search, direct-neighbor focus, selection, details, zoom, and pan.
- BFS/DFS exploration and directed cycle paths, with graph highlighting.
- Architecture summaries for cycle groups, highest incoming/outgoing dependency counts, isolated components, and graph density.
- SQLite analysis history with reopen, re-analyze, and history removal. Removing a history entry does not delete source files.
- JSON and CSV export, including architecture findings and cycle information.
- Persistent Settings page showing the local database location and report/history actions.

## How analysis works

CodeMap enumerates C# source files under the selected folder while skipping common generated and tool directories. It parses source with Roslyn and creates an in-memory compilation using the runtime's trusted platform assemblies. Syntax trees are still inspected when they contain errors; diagnostics are included with the partial results. Semantic resolution is recorded where available, while unresolved base/reference syntax is marked as inferred. The dependency analyzer connects references to components in the analyzed source set, and graph algorithms operate on those directed edges.

This is static analysis, not a complete build or runtime call-graph analysis. Project-specific NuGet references, conditional compilation/build properties, reflection, dynamic dispatch, generated files excluded from scanning, and runtime behavior can affect what is resolvable or discoverable.

## Install and run

### Download the Windows application

1. Open the [CodeMap v1.0.0 release](https://github.com/Shujaa396/CodeMap/releases/tag/v1.0.0).
2. Download `CodeMap-v1.0.0-win-x64.zip`.
3. Extract the complete ZIP to a folder.
4. Run `CodeMap.exe` from the extracted folder.

The release is a self-contained Windows x64 publish. Distribute and run the complete extracted folder, not only the executable.

### Run from source

1. Install the .NET 10 SDK and Visual Studio with the **.NET desktop development** workload, or use the .NET CLI on Windows.
2. Open `CodeMap.slnx` or `CodeMap.csproj` in Visual Studio, or open a PowerShell terminal in the project directory.
3. Restore and run:

   ```powershell
   dotnet restore .\CodeMap.csproj
   dotnet run --project .\CodeMap.csproj
   ```

### Build a Release version

```powershell
dotnet build .\CodeMap.csproj --configuration Release
```

### Publish a self-contained Windows x64 build

```powershell
dotnet publish .\CodeMap.csproj --configuration Release --runtime win-x64 --self-contained true -p:PublishSingleFile=false -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false --output .\release\win-x64
```

## Import and analyze a project

1. Open **Projects** and choose **Choose folder** (or use the Dashboard import action).
2. Select the root directory of a C# project/solution. CodeMap lists discovered `.csproj`, `.sln`, and `.slnx` files and C# source files.
3. Select **Analyze project**. You can cancel a scan or analysis while it is running. Syntax diagnostics and import warnings are shown with partial results where possible.
4. Review the counts on the Dashboard or search/filter types in **Code Explorer**.
5. Open **Dependency Graph**, select a component, and use the graph filters or BFS, DFS, and cycle detection controls.
6. Review graph-derived signals in **Architecture Analysis**. Analysis snapshots are saved to local history when persistence is available.

## Data and reports

By default, the SQLite database is stored at `%LOCALAPPDATA%\CodeMap\codemap.db`. The database location is also displayed on the Settings page. Reports are written only after the user chooses a destination. JSON schema and CSV row details are documented in [REPORT_FORMAT.md](REPORT_FORMAT.md).

## Screenshots

Real desktop screenshots of the Dashboard, Code Explorer, Dependency Graph, Architecture Analysis, and Analysis History have not yet been added. The website contains a clearly labelled illustrative preview only. Capture the running Windows application and place genuine screenshots in `docs/screenshots/` before replacing this note with actual captures.

## Known limitations

- Analysis is limited to statically visible C# source. It does not execute or build imported projects.
- The in-memory Roslyn compilation uses platform references rather than restoring each imported project's target frameworks and package references; unresolved external symbols may therefore be reported or omitted from the graph.
- Runtime-only behavior, reflection, dynamic calls, dependency injection registrations, and conditional build configurations cannot be comprehensively inferred.
- Project scanning is recursive and excludes common generated/tool directories; inaccessible files or directories are skipped with warnings.
- The graph layout is a simple automatic layout and dense or very large graphs may require filtering, search, or focus to explore comfortably.
- The application targets Windows WPF and is not cross-platform. The Vercel website is a project information/download page; it does not run the WPF desktop application in a browser.

## Smoke verification

The project has been exercised with deterministic Stage 2–5 smoke harnesses for Roslyn parsing (including malformed/empty input and cancellation), dependency extraction and graph filtering, BFS/DFS/Tarjan cycle behavior, and SQLite persistence/history/JSON/CSV export. A Stage 6 integration smoke harness also exercised import through export, modern `.slnx` discovery, cycle findings, empty/missing source folders, corrupt-database error reporting, and reopening saved results in a separate process. These harnesses are development artifacts, not a checked-in automated test project. The WPF dialog-driven end-to-end workflow should also be manually verified as described in [USER_GUIDE.md](USER_GUIDE.md).

---

<p align="center">Built by <a href="https://github.com/Shujaa396">Syed Shujaa Hussain</a> · <a href="https://codemap-explorer.vercel.app">Project website</a></p>
