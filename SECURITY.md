# Security Policy

## Supported versions

| Version | Supported |
| --- | --- |
| 0.6.x | Yes |
| < 0.6 | No |

## Reporting a vulnerability

Do **not** open a public issue for security problems. Report privately through
[GitHub Security Advisories](https://github.com/fasterfish/TfsSync/security/advisories/new) for
`fasterfish/TfsSync`, including reproduction steps and the affected version (`tfssync --version`).
Expect an acknowledgement within a few days; disclosure is coordinated before a fix ships.

## Security notes

- PATs are read only from the `TFS_PAT` environment variable (or `--auth ntlm` for Windows
  integrated auth). The manifest schema rejects `tfs.pat`.
- Credentials are never logged, written to URLs, or included in exception messages; `--verbose`
  diagnostics go to `stderr` and contain no secrets.
- `tfssync` keeps no local state between runs.
