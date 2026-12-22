# CodeMap User Guide

## 1. Start CodeMap

Launch `CodeMap.exe` from the published Windows x64 folder, or run the project from Visual Studio. The first launch initializes a local SQLite history database. The default location is `%LOCALAPPDATA%\CodeMap\codemap.db`; **Settings** displays the configured path.

## 2. Import and analyze a project

1. Choose **Projects** in the left navigation. You can also use **Import a C# project** on the Dashboard.
2. Select **Choose folder** and pick the root folder containing your C# source. CodeMap discovers `.csproj`, `.sln`, and `.slnx` files and scans for `.cs` files recursively.
3. Review the folder path, discovered project files, source-file count, and any scan warnings.
4. Choose **Analyze project**. Progress is shown while the source files are parsed. Select **Cancel** to request cancellation.
5. When complete, return to **Dashboard** to see counts and the analysis status. A project with syntax errors can still yield partial results; review its diagnostics and warnings.

CodeMap inspects source files only. It does not build or run the selected project and does not modify its source folder.

## 3. Browse components

1. Open **Code Explorer**.
2. Enter part of a component name, namespace, or source path in the search box.
3. Select **All**, **Class**, **Interface**, **Struct**, or **Enum** to filter the inventory.
4. Each result shows its fully qualified name, namespace, file, and declaration line.

## 4. Explore the dependency graph

1. Open **Dependency Graph** after analyzing or reopening a project.
2. Use the search field to find a component. Type and relationship checkboxes filter the visible graph without changing the saved analysis.
3. Click a node to show its namespace, source location, incoming/outgoing counts, dependencies, and dependents in the details panel.
4. Click a related component in the details panel to select it in the graph.
5. Choose **Focus selected** to show the selected component and its directly connected neighbors. Choose it again, or use **Reset filters**, to restore the graph.
6. Scroll the mouse wheel over the graph to zoom. Drag an empty part of the canvas to pan. **Reset view** resets zoom and pan.

Solid/colored edges represent discovered relationship categories; dashed edges indicate syntax-inferred relationships. Hover an edge for its relationship, resolution status, and source location.

## 5. Run graph algorithms

Select a graph node first, then choose **Breadth-first** or **Depth-first** in the Algorithm Exploration panel. The results list components in traversal order; BFS results also show dependency levels. Select a result to highlight it in the graph.

Choose **Detect circular dependencies** to search the full directed graph for cycle groups. A result represents a strongly connected group containing a directed cycle; select it to highlight its members. An isolated component is not a cycle.

## 6. Review Architecture Analysis

Open **Architecture Analysis** to review cycle groups, components with the highest incoming and outgoing dependencies, isolated components, and graph density. These are source-derived indicators for review, not automatic defect judgments. Click a finding to navigate to its affected component(s) in the graph.

## 7. Save and reopen analysis history

After successful analysis, CodeMap attempts to save a snapshot to its local SQLite database. Open **Analysis History** to:

- **Open** a saved snapshot, including when its original folder is unavailable.
- **Re-analyze** the original folder if it still exists. If it has moved or been deleted, CodeMap displays a message.
- **Remove** a saved project after confirmation. This removes CodeMap's history only; it does not delete the source folder.
- Choose **Refresh history** to reload the saved-project list.

Repeated analysis of the same folder updates its project history and records a newer analysis snapshot. If the database cannot be initialized or written, review the error/status message; the current analysis may remain available for the session without being saved.

## 8. Export JSON or CSV

With an analysis loaded, choose **Export JSON** or **Export CSV** on the Dashboard or Settings page. Pick a destination in the Save dialog and confirm replacement if prompted. CodeMap reports success or displays an error if the destination cannot be written.

JSON includes project and summary data, source files, components, relationships, diagnostics, architecture findings, and cycle paths. CSV uses a `RecordType` column for component, dependency, and finding rows. See [REPORT_FORMAT.md](REPORT_FORMAT.md) for field details.

## 9. Troubleshooting and limitations

- **No source files found:** choose the folder that contains the C# source tree, not a parent that is inaccessible or an unrelated directory.
- **Missing dependency edges:** CodeMap only connects types it discovers in the scanned source and can resolve using available references. External project/package symbols and runtime-only relationships may not appear.
- **Syntax errors:** partial extraction is expected where Roslyn can recover; inspect warnings and diagnostics before relying on counts.
- **History unavailable:** check the displayed database path, disk space, folder permissions, and whether the database file is damaged. The application shows history errors rather than silently claiming data was saved.
- **Large graph:** use search, type/relationship filters, and **Focus selected** to reduce visual clutter.
- **Invalid export location:** choose an existing writable directory and a file name with a valid extension.

## 10. Manual submission acceptance check

The WPF dialogs and mouse-driven graph need a real desktop session. For a predictable cycle test, create a temporary folder with a `CycleDemo.csproj` containing `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>` and these two source files:

`Alpha.cs`:

```csharp
namespace CycleDemo;
public interface IWorker { void Execute(); }
public sealed class Alpha : IWorker
{
    private readonly Beta _beta = new();
    public void Execute() => _beta.Run();
}
```

`Beta.cs`:

```csharp
namespace CycleDemo;
public sealed class Beta
{
    public Alpha Create() => new();
    public void Run() { }
}
```

Then use this checklist:

1. Start CodeMap and confirm the Dashboard appears without an error dialog.
2. Import the temporary folder, confirm both `.cs` files are found, and analyze it. The Dashboard should show two classes and one interface; Code Explorer should list `Alpha`, `Beta`, and `IWorker`.
3. Open **Dependency Graph**. Search for `Alpha`, select it, and confirm the details panel lists `Beta` as a dependency. Check that the graph responds to wheel zoom, empty-canvas dragging, **Reset view**, and filters.
4. With `Alpha` selected, run BFS and DFS. Run cycle detection and select the returned cycle; its highlights should include `Alpha` and `Beta`. Open **Architecture Analysis** and select its cycle finding to return to the graph.
5. Export JSON and CSV to a writable folder and confirm both files exist. The JSON should contain the components and one cycle group; the CSV should contain component, dependency, and finding rows.
6. Close and reopen CodeMap. Open **Analysis History**, reopen the saved project, and confirm its graph and components return. Re-analyze it and confirm the history remains one project with an updated analysis date.
7. Remove the history entry and confirm the prompt. Verify the temporary source folder and its files still exist.
8. Optionally import an empty folder and a folder with a deliberately malformed `.cs` file to review the no-source warning and partial-analysis diagnostics. To check cancellation, analyze a larger source tree and press **Cancel** while progress is active.

The automated smoke harnesses verified the underlying importer/analyzer, graph, algorithms, persistence, and report services, including a complete import-to-export cycle and reopening persisted results from a separate process. They do not automate the WPF folder/save dialogs, visual layout, mouse input, or the full GUI sequence above; perform those steps manually before submission.
