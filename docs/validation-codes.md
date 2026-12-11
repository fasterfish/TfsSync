# Validation codes

`tfssync validate` and every command that loads a manifest report stable machine-readable codes.
Codes starting with `TFSSYNC1` are **errors** that block `apply`; codes starting with `TFSSYNC2`
are **warnings** that do not block execution. The v0.8 manifest surface is described in
[ADR-0005](adr/0005-manifest-v08-unification-and-collection-policies.md).

| Code | Severity | Summary |
| --- | --- | --- |
| [TFSSYNC1000](#tfssync1000) | Error | YAML cannot be parsed or contains duplicate mapping keys. |
| [TFSSYNC1001](#tfssync1001) | Error | The document does not match the v0.8 manifest or preset schema (legacy v0.7 properties, invalid `htmlProfile` values, and non-positive or out-of-range ids are rejected). |
| [TFSSYNC1002](#tfssync1002) | Error | A referenced preset directory does not exist. |
| [TFSSYNC1003](#tfssync1003) | Error | A referenced description file does not exist. |
| [TFSSYNC1004](#tfssync1004) | Error | An item declares both `description` and `descriptionFile`. |
| [TFSSYNC1005](#tfssync1005) | Error | A description file exists but cannot be read. |
| [TFSSYNC1006](#tfssync1006) | Error | An item or `defaults` references a preset that is not defined. |
| [TFSSYNC1007](#tfssync1007) | Error | Preset `presets` inheritance contains a cycle. |
| [TFSSYNC1008](#tfssync1008) | Error | Two preset documents declare the same preset name. |
| [TFSSYNC1009](#tfssync1009) | Error | Two work items declare the same local `id` or the same positive integer TFS `id`. |
| [TFSSYNC1010](#tfssync1010) | Error | A required value is missing or invalid. |
| [TFSSYNC1013](#tfssync1013) | Error | `links.parent` references a local id that is not declared in `items`. |
| [TFSSYNC1014](#tfssync1014) | Error | Parent references contain a self-reference or cycle. |
| [TFSSYNC1015](#tfssync1015) | Error | A field alias targets `System.Title` or `System.Description`. |
| [TFSSYNC1016](#tfssync1016) | Error | A `fields` block declares both an alias and its target reference name. |
| [TFSSYNC1017](#tfssync1017) | Error | `fields` declares `System.Title` or `System.Description`, conflicting with `title` / `description`. |
| [TFSSYNC1019](#tfssync1019) | Error | A `links` target declares a numeric work item id that is not positive. |
| [TFSSYNC1020](#tfssync1020) | Error | A `links` target references a local id that is not declared. |
| [TFSSYNC1021](#tfssync1021) | Error | A work item links to itself by local id or external id. |
| [TFSSYNC1022](#tfssync1022) | Error | A link type is not a built-in alias, a declared alias, or a dotted reference name. |
| [TFSSYNC1023](#tfssync1023) | Error | A `links` block declares both an alias and its target reference name. |
| [TFSSYNC1024](#tfssync1024) | Error | An item `id` is a quoted numeric string, so it is ambiguous. |
| [TFSSYNC1025](#tfssync1025) | Error | `links.parent` declares a sequence instead of a scalar. |
| [TFSSYNC1026](#tfssync1026) | Error | `inherit` / `reconcile` targets a scalar field or `links.parent`. |
| [TFSSYNC1027](#tfssync1027) | Error | A declared attachment or local Markdown image file is missing or cannot be read. |
| [TFSSYNC1028](#tfssync1028) | Error | An `attachments:` path or local Markdown image path is absolute, uses a `file:` URI, or escapes the manifest directory. |
| [TFSSYNC1029](#tfssync1029) | Error | A `{{name}}` placeholder references a variable that is not declared in `vars` or `--var`. |
| [TFSSYNC1030](#tfssync1030) | Error | A variable name, `vars` entry, placeholder, or `--var` argument is malformed. |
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

`InvalidSchema` — a value has the wrong shape or a removed v0.7 property is present. Examples: a
missing manifest `version`, an empty preset `name`, a non-boolean root `writeBack`, a malformed
`inlinePresets` entry, a manifest split into multiple `---` documents (only preset files may be
multi-document), an unsupported `htmlProfile` value, `id: 0` or a negative `id`, an `id` that
overflows a 32-bit signed integer, `tfs.pat`, or the legacy properties `key`, top-level
`parent` / `parentId`, `tags`, `assignedTo`, `areaPath`, `iterationPath`, `state`, `relations`,
`descriptionMarkdown`, and per-item `inline`.

**Resolve:** use the v0.8 surface: one `id`, `links.parent`, `fields.System.Tags` (or `Tags`),
`description`, root `inlinePresets`, and tokens in `TFS_PAT`.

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

`DescriptionConflict` — an item declares both `description` and `descriptionFile`.

**Resolve:** keep exactly one description source; both write to `System.Description`.

### TFSSYNC1005

`DescriptionFileUnreadable` — the description file exists but cannot be read (permissions, locking,
or invalid encoding).

**Resolve:** grant read access or replace the file.

### TFSSYNC1006

`MissingPreset` — `presets:` on an item, preset, or under `defaults` names a preset that is not
present in any configured preset directory or in `inlinePresets`. Preset files may contain multiple
`---` documents, and every document with a `name:` is a candidate preset. When no `presetsPaths` is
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

`DuplicateWorkItemKey` — two manifest items share the same local `id` (case-insensitive), or two
items declare the same positive integer TFS `id`.

**Resolve:** give every local id a unique non-numeric value and reference each existing TFS item at
most once; `links.parent` and link targets depend on unique ids.

### TFSSYNC1010

`MissingRequiredValue` — a required value is absent or invalid. Typical cases: a created item without
`title`; a created item whose type cannot be resolved from `item.type`, its presets, or `defaults.type`;
a created item that cannot resolve a project.

**Resolve:** declare the missing value on the item, in one of its presets, or under `defaults`
(`defaults.type` is the last type fallback), or supply `--project` / `TFS_PROJECT` / `tfs.project`.
Items with a positive integer `id` do not require `type` or `title` because they update an existing
work item.

### TFSSYNC1013

`UnknownParent` — `links.parent` references a local id that is not declared in `items`. A numeric
target that overflows a 32-bit signed integer is not a valid external id and is therefore treated as
an unknown local id.

**Resolve:** add the parent item, correct the local id, or use an unquoted positive integer for an
existing external work item.

### TFSSYNC1014

`ParentCycle` — parent references form a loop, including an item that is its own parent.

**Resolve:** remove the circular `links.parent` reference. The message lists the detected chain.

### TFSSYNC1015

`ReservedFieldAlias` — a `fieldAliases` entry in `defaults`, a preset, or an individual item targets
`System.Title` or `System.Description`.

**Resolve:** use the top-level `title` and `description` / `descriptionFile` properties instead.
`fieldAliases` merge as `item > preset > defaults`. `System.Tags` is a normal collection field and may
be aliased.

### TFSSYNC1016

`FieldAliasCollision` — one `fields` block (in `defaults`, a preset, or an item) declares both an
alias and its target reference name (for example `priority` and
`Microsoft.VSTS.Common.Priority`).

**Resolve:** keep one spelling per block; precedence is otherwise ambiguous.

### TFSSYNC1017

`ReservedField` — a `fields` block declares `System.Title` or `System.Description` while the same
body also exposes `title` or `description`; both map to the same server field.

**Resolve:** keep the value in `title` or `description` / `descriptionFile`. `System.Tags` (or the
`Tags` alias) is declared in `fields` and is not reserved.

### TFSSYNC1019

`InvalidLinkTargetId` — a `links` target is an unquoted integer that is zero or negative.

**Resolve:** use a positive work item id, or write a non-numeric local id. Unquoted `4321` is an
external TFS id; a non-numeric string such as `task-api` is a local id.

### TFSSYNC1020

`UnknownLinkTarget` — a `links` target is a local id that is not declared in `items`. A numeric
target that overflows a 32-bit signed integer is not a valid external id and is therefore treated as
an unknown local id.

**Resolve:** add the target item, correct the local id, or use an unquoted positive integer for an
existing external work item.

### TFSSYNC1021

`SelfLink` — an item declares `links` that target itself, either by its own local id or by its own
`id`.

**Resolve:** link to a different work item; self-relations are not created.

### TFSSYNC1022

`UnknownLinkType` — a `links` key is not one of the built-in aliases (`predecessor`, `successor`,
`related`, `child`, `duplicate`, `duplicateOf`, `testedBy`, `tests`), not a `linkAliases` entry in
`defaults`, a preset, or an individual item, and does not contain a `.` that would make it a full
relation reference name.

**Resolve:** use a built-in alias, declare the alias under `linkAliases` (`item > preset > defaults`),
or spell the full dotted reference name such as `Custom.Link.Reviewed`.

### TFSSYNC1023

`LinkAliasCollision` — one `links` block declares both an alias and the reference name that alias
maps to (for example `related` and `System.LinkTypes.Related`).

**Resolve:** keep one spelling per `links` block; both entries resolve to the same relation type.

### TFSSYNC1024

`AmbiguousNumericId` — an item `id` is a quoted numeric string such as `"12345"`, including signed
values such as `"-123"` and `"+123"`.

**Resolve:** use an unquoted positive integer for an existing TFS item, or a non-numeric string for
a local id.

### TFSSYNC1025

`ParentLinkSequence` — `links.parent` declares a list of targets.

**Resolve:** declare one parent as a scalar local id, an unquoted positive integer, or `null` to
detach the hierarchy link.

### TFSSYNC1026

`PolicyOnScalar` — `inherit` or `reconcile` targets a scalar field or `links.parent`.

**Resolve:** declare policies only for collection fields such as `System.Tags` and multi-target link
types (`related`, `predecessor`, custom types, and so on). Use `links.default` as the per-type
fallback.

### TFSSYNC1027

`AttachmentFileNotFound` — an `attachments:` path, or a local image referenced from an inline
`description` or a `descriptionFile`, does not exist or cannot be read (permissions, locking, or it
is a directory). Both `attachments:` and Markdown images are validated offline by `validate`,
`render-html`, and `apply --dry-run`.

**Resolve:** create the file beside the manifest, correct the relative path, or grant read access.
Inline `description` images resolve from the manifest directory; `descriptionFile` images resolve
from the description file's directory. Both must still live inside the manifest-directory sandbox.

### TFSSYNC1028

`AttachmentPathOutOfBounds` — an `attachments:` path or local Markdown image path is blank,
absolute (`/…`, `C:\…`), uses a `file:` URI, or resolves outside the manifest directory through
`..` traversal or a sibling-prefix escape.

**Resolve:** use a relative path inside the manifest directory. Every local asset — whether declared
in `attachments:` or referenced from `description` / `descriptionFile` Markdown — is sandboxed under
the manifest, so a run never uploads arbitrary files from the machine.

### TFSSYNC1029

`UndefinedVariable` — a `{{name}}` placeholder in interpolated text names a variable that is not
declared under `vars` and is not supplied by a repeatable `--var key=value` override.

**Resolve:** add the variable to the manifest `vars` block or pass `--var name=value`. Variables are
matched by exact, case-sensitive name (`Ordinal`), and values are inserted literally: placeholders
inside a variable value are not expanded again.

### TFSSYNC1030

`InvalidVariable` — a variable name, `vars` entry, placeholder, or `--var` argument is malformed.
Names must match `[A-Za-z_][A-Za-z0-9_-]*`; a `vars` value must be a string, number, or boolean
(sequence and mapping values are rejected); `{{` must be closed with `}}`; and `\{{` is the escape
for a literal `{{`. A `--var KEY=VALUE` assignment splits on the first `=` (so a value may contain
`=` or be empty), an empty key or a missing `=` is rejected, and repeating a key keeps the last
value.

**Resolve:** rename the variable to a valid identifier, convert the value to a scalar, close the
placeholder, or escape the literal braces.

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

## Retired codes

The following codes belonged to the v0.7 manifest surface and are no longer emitted. Legacy
properties are now rejected with `TFSSYNC1001`, and hierarchy is expressed with `links.parent`.

| Code | Former meaning |
| --- | --- |
| `TFSSYNC1011` | An item declared both `parent` and `parentId`. |
| `TFSSYNC1012` | `parentId` was not a positive integer. |
| `TFSSYNC1018` | A `links` block or `linkAliases` entry used the reserved `parent` link type. |
