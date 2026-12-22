# CodeMap report formats

CodeMap writes the SQLite history database to `%LOCALAPPDATA%\CodeMap\codemap.db` by default. JSON exports use UTF-8 and are indented for readability. They contain a versioned top-level object:

- `schemaVersion`: report format version (`1`).
- `exportedAt`: UTC export timestamp.
- `project`: project name, folder path, import time, last analysis time, and discovered project/solution files.
- `summary`: source, component, member, dependency, density, cycle, and isolation counts.
- `sourceFiles` and `namespaces`: analyzed source inventory.
- `components`: unique component IDs, kinds, namespaces, source locations, methods, properties, type relationships, and references.
- `dependencies`: directed source/target component IDs, relationship type, source location, and semantic-resolution flag.
- `architectureFindings`: finding kind, title, explanation, affected component IDs, and cycle paths where applicable.
- `cycles`: strongly connected component IDs and a closed directed cycle path for each group.
- `diagnostics`: source-analysis diagnostics and locations.

CSV exports use UTF-8 and one header row. The `RecordType` column distinguishes `Component`, `Dependency`, and `Finding` rows. The remaining columns describe inventory records, directed relationships, or architecture findings; fields containing commas, quotes, or line breaks follow standard CSV quoting and quote-escaping rules.
