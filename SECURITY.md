# Security policy

## Supported versions

Lotfi is pre-1.0. Only the latest released minor version receives security fixes.

| Version | Supported |
| --- | --- |
| latest `0.x` release | yes |
| older releases | no |

## Reporting a vulnerability

Please **do not** open a public issue for security problems.

Report privately through GitHub Security Advisories:
<https://github.com/qorion-net/lotfi/security/advisories/new>
(repository **Security** tab, then **Report a vulnerability**).

Include the affected version, a minimal reproduction (for example a malicious `.fll`/`.fis` file or rule text), and
the impact you observed. Relevant areas for Lotfi include the `.fll`/`.fis` parsers and the rule parser (crashes,
unbounded memory or CPU use on crafted input) and the C++ runtime (memory safety).

You can expect an acknowledgement within 7 days and a status update within 30 days. Fixes are released as a patch
version and credited in the advisory and `CHANGELOG.md` unless you prefer to stay anonymous.
