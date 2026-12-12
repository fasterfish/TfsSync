# Security Policy

## Supported versions

| Version | Supported |
| --- | --- |
| 0.14.x (latest minor) | Yes |
| < 0.14 | No |

## Reporting a vulnerability

Do **not** open a public issue for security problems. Report privately through
[GitHub Security Advisories](https://github.com/fasterfish/TfsSync/security/advisories/new) for
`fasterfish/TfsSync`, including reproduction steps and the affected version (`tfssync --version`).
Expect an acknowledgement within a few days; disclosure is coordinated before a fix ships.

## Trust model

`tfssync` treats manifests, presets, and local asset paths as code-level input supplied by the
operator — comparable to a build script, not untrusted end-user data.

- **Sandboxed file reads**: `attachments:` paths and local Markdown image paths are resolved inside
  the manifest directory only. Symbolic links and Windows junctions are resolved to their real
  targets, and any path escaping the manifest directory is rejected with `TFSSYNC1028`.
- **Intentionally relative paths**: `descriptionFile` and `presetsPaths` may point outside the
  manifest directory (including `../`) so that shared monorepo layouts and common preset trees keep
  working. Only run manifests and preset directories you trust.
- **HTML defense-in-depth**: `HtmlTransformer` strips dangerous elements (`<script>`, `<style>`,
  `<iframe>`, `<object>`, `<embed>`), inline event handlers, and scriptable URL schemes
  (`javascript:`, `vbscript:`, `data:text/html`) before content reaches TFS. This complements, and
  does not replace, server-side TFS / Azure DevOps sanitization of work item descriptions.

## Security notes

- PATs are read only from the `TFS_PAT` environment variable (or `--auth ntlm` for Windows
  integrated auth). The manifest schema rejects `tfs.pat`.
- Credentials are never logged, written to URLs, or included in exception messages; `--verbose`
  diagnostics go to `stderr` and contain no secrets.
- `tfssync` keeps no local state between runs.
