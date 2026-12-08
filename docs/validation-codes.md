# Validation codes

`tfssync validate` and every command that loads a manifest report stable machine-readable codes.
Codes starting with `TFSSYNC1` are **errors** that block `apply`; codes starting with `TFSSYNC2`
are **warnings** that do not block execution.

| Code | Severity | Summary |
| --- | --- | --- |
| [TFSSYNC1000](#tfssync1000) | Error | YAML cannot be parsed or contains duplicate mapping keys. |
| [TFSSYNC1001](#tfssync1001) | Error | The document does not match the supported manifest or preset schema (manifests must be single-document). |
| [TFSSYNC1002](#tfssync1002) | Error | A referenced preset directory does not exist. |
| [TFSSYNC1003](#tfssync1003) | Error | A referenced description file does not exist. |
| [TFSSYNC1004](#tfssync1004) | Error | An item declares both `descriptionMarkdown` and `descriptionFile`. |
| [TFSSYNC1005](#tfssync1005) | Error | A description file exists but cannot be read. |
| [TFSSYNC1006](#tfssync1006) | Error | An item or `defaults` references a preset that is not defined. |
| [TFSSYNC1007](#tfssync1007) | Error | Preset `presets` inheritance contains a cycle. |
| [TFSSYNC1008](#tfssync1008) | Error | Two preset documents declare the same preset name. |
| [TFSSYNC1009](#tfssync1009) | Error | Two work items declare the same `key`. |
| [TFSSYNC1010](#tfssync1010) | Error | A required value is missing or invalid. |
| [TFSSYNC1011](#tfssync1011) | Error | An item declares both `parent` and `parentId`. |
| [TFSSYNC1012](#tfssync1012) | Error | `parentId` is not a positive integer. |
| [TFSSYNC1013](#tfssync1013) | Error | `parent` references a key that is not declared in `items`. |
| [TFSSYNC1014](#tfssync1014) | Error | Parent references contain a self-reference or cycle. |
| [TFSSYNC1015](#tfssync1015) | Error | A field alias targets a reserved top-level field. |
| [TFSSYNC1016](#tfssync1016) | Error | A `fields` block declares both an alias and its target reference name. |
| [TFSSYNC1017](#tfssync1017) | Error | A `fields` block declares a reserved top-level field. |
| [TFSSYNC1018](#tfssync1018) | Error | A `links` block or `linkAliases` entry uses the reserved `parent` link type. |
| [TFSSYNC1019](#tfssync1019) | Error | A `links` target declares a numeric work item id that is not positive. |
| [TFSSYNC1020](#tfssync1020) | Error | A `links` target references a manifest item key that is not declared. |
| [TFSSYNC1021](#tfssync1021) | Error | A work item links to itself by key or external id. |
| [TFSSYNC1022](#tfssync1022) | Error | A link type is not a built-in alias, a declared alias, or a dotted reference name. |
| [TFSSYNC1023](#tfssync1023) | Error | A `links` block declares both an alias and its target reference name. |
| [TFSSYNC2000](#tfssync2000) | Warning | The manifest declares an unsupported schema version. |
| [TFSSYNC2001](#tfssync2001) | Warning | The manifest does not declare a default project. |
| [TFSSYNC2002](#tfssync2002) | Warning | The manifest does not declare any work items. |

## Errors

### TFSSYNC1000

`InvalidYaml` — YamlDotNet could not parse the document, or the same mapping key appears twice in
one block.

**Resolve:** fix indentation and quoting, remove duplicate keys, and verify that the file is valid
YAML (for example with an editor YAML extension). Locations usually include the line number.

### TFSSYNC1001

`InvalidSchema` — a value has the wrong shape. Examples: a missing manifest `version`, an empty
preset `name`, non-scalar `fields` values, a non-boolean root `writeBack`, a `presets` value that
is neither a string nor a list, a malformed `inlinePresets` entry, a manifest split into multiple
`---` documents (only preset files may be multi-document), or a personal access token stored in
`tfs.pat`.

**Resolve:** match the documented manifest and preset schema (`tfs`, root `writeBack`, root
`inlinePresets`, and a preset-shaped `defaults`), and keep tokens in `TFS_PAT` instead of YAML.

### TFSSYNC1002

`MissingPresetDirectory` — a path listed in `presetsPaths` (or `presetPaths`) does not exist.

**Resolve:** create the directory, fix the relative path (it resolves from the manifest file's
directory), or remove the entry. Preset directories are never discovered implicitly; only configured
paths are used.

### TFSSYNC1003

`MissingDescriptionFile` — `descriptionFile` points at a file that does not exist.

**Resolve:** create the file or correct the path. Relative paths resolve from the manifest file's
directory.

### TFSSYNC1004

`DescriptionConflict` — an item declares both `descriptionMarkdown` and `descriptionFile`.

**Resolve:** keep exactly one description source; both write to `System.Description`.

### TFSSYNC1005

`DescriptionFileUnreadable` — the description file exists but cannot be read (permissions, locking,
or invalid encoding).

**Resolve:** grant read access or replace the file.

### TFSSYNC1006

`MissingPreset` — `presets:` on an item or under `defaults` names a preset that is not present in
any configured preset directory or in `inlinePresets`. Preset files may contain multiple `---`
documents, and every document with a `name:` is a candidate preset. When no `presetsPaths` is
configured and no inline preset defines the name, the error states that no presets directory is
configured.

**Resolve:** declare `presetsPaths`, add a document with the matching `name:` (in its own file or in
a multi-document preset file), define it under `inlinePresets`, or fix the spelling. Names are
case-insensitive.

### TFSSYNC1007

`PresetCycle` — preset inheritance loops (`a` lists `presets: [b]`, `b` lists `presets: [a]`).

**Resolve:** break the cycle; preset inheritance must form a directed acyclic graph.

### TFSSYNC1008

`DuplicatePreset` — two preset definitions declare the same `name:`, whether they come from separate
files, `---` documents in one file, or an `inlinePresets` entry.

**Resolve:** rename one preset or remove the duplicate document/entry. Only top-level `*.yaml` /
`*.yml` files in `presetsPaths` are scanned.

### TFSSYNC1009

`DuplicateWorkItemKey` — two manifest items share the same `key` (case-insensitive).

**Resolve:** give every item a unique key; `parent:` references depend on unique keys.

### TFSSYNC1010

`MissingRequiredValue` — a required value is absent or invalid. Typical cases: an item without a
`key`; a created item without `title`; a created item whose type cannot be resolved from
`item.type`, its presets, or `defaults.type`; an item with `id: 0` or a negative id; a created item
that cannot resolve a project.

**Resolve:** declare the missing value on the item, in one of its presets, or under `defaults`
(`defaults.type` is the last type fallback), or supply `--project` / `TFS_PROJECT` / `tfs.project`.
Items with a positive `id` do not require `type` or `title` because they update an existing work
item.

### TFSSYNC1011

`ParentConflict` — an item declares both `parent` and `parentId`.

**Resolve:** choose one. Use `parent` for an item in the same manifest and `parentId` for an
existing work item.

### TFSSYNC1012

`InvalidParentId` — `parentId` is zero or negative.

**Resolve:** use a positive work item identifier.

### TFSSYNC1013

`UnknownParent` — `parent` references a key that is not declared in `items`.

**Resolve:** add the parent item, correct the key, or use `parentId` for an external work item.

### TFSSYNC1014

`ParentCycle` — parent references form a loop, including an item that is its own parent.

**Resolve:** remove the circular `parent` reference. The message lists the detected chain.

### TFSSYNC1015

`ReservedFieldAlias` — a `fieldAliases` entry in `defaults` or a preset targets `System.Title`,
`System.Description`, or `System.Tags`.

**Resolve:** use the top-level item properties `title`, `descriptionMarkdown` /
`descriptionFile`, and `tags` instead.

### TFSSYNC1016

`FieldAliasCollision` — one `fields` block (in `defaults`, a preset, or an item) declares both an
alias and its target reference name (for example `priority` and
`Microsoft.VSTS.Common.Priority`).

**Resolve:** keep one spelling per block; precedence is otherwise ambiguous.

### TFSSYNC1017

`ReservedField` — a `fields` block (in `defaults`, a preset, or a manifest item) declares
`System.Title`, `System.Description`, or `System.Tags` directly.

**Resolve:** move the value to `title`, `descriptionMarkdown` / `descriptionFile`, or `tags`.
Reserved fields are owned by those properties and are ignored by patch generation.

### TFSSYNC1018

`ReservedLinkType` — a `links` block key, or a `linkAliases` entry in `defaults` or a preset (name
or target), uses `parent` or `System.LinkTypes.Hierarchy-Reverse`.

**Resolve:** declare hierarchy with `parent` or `parentId`. Use `links` only for other relations
(`related`, `predecessor`, `testedBy`, custom types, and so on).

### TFSSYNC1019

`InvalidLinkTargetId` — a `links` target is an unquoted integer that is zero or negative.

**Resolve:** use a positive work item id, or quote the value to reference a manifest key. Unquoted
`4321` is an external TFS id; `"4321"` is a key.

### TFSSYNC1020

`UnknownLinkTarget` — a `links` target is a string/key that is not declared in `items`.

**Resolve:** add the target item, correct the key, or use an unquoted positive integer for an
existing external work item.

### TFSSYNC1021

`SelfLink` — an item declares `links` that target itself, either by its own key or by its own `id`.

**Resolve:** link to a different work item; self-relations are not created.

### TFSSYNC1022

`UnknownLinkType` — a `links` key is not one of the built-in aliases (`predecessor`, `successor`,
`related`, `child`, `duplicate`, `duplicateOf`, `testedBy`, `tests`), not a `linkAliases` entry in
`defaults` or a preset, and does not contain a `.` that would make it a full relation reference
name.

**Resolve:** use a built-in alias, declare the alias under `linkAliases`, or spell the full dotted
reference name such as `Custom.Link.Reviewed`.

### TFSSYNC1023

`LinkAliasCollision` — one `links` block declares both an alias and the reference name that alias
maps to (for example `related` and `System.LinkTypes.Related`).

**Resolve:** keep one spelling per `links` block; both entries resolve to the same relation type.

## Warnings

### TFSSYNC2000

`UnsupportedVersion` — `version` is anything other than `"1"`.

**Resolve:** set `version: "1"`. The manifest is still processed, but future schema changes may
reject the document.

### TFSSYNC2001

`MissingProject` — `tfs.project` is absent or blank.

**Resolve:** add `tfs.project` or pass `--project` / `TFS_PROJECT` when applying.

### TFSSYNC2002

`EmptyManifest` — `items` is empty or absent.

**Resolve:** add at least one work item, or remove the manifest if it is intentionally empty.
