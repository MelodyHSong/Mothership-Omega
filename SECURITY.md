# Security Policy

## Supported Versions

Security fixes apply to the latest release of **Møthership Ω**:

| Version | Supported |
| :--- | :--- |
| `1.6.x` / `1.5.x` (Latest) | ✅ Supported |
| `< 1.5.0` | ❌ Upgrade to the latest release |

---

## Reporting a Vulnerability

Please report security issues privately (path traversal, archive extraction, shell bridging, updater integrity, or privilege escalation) rather than opening a public issue:

- **GitHub Security Advisories:** **Security → Report a vulnerability** on this repository *(preferred)*
- **Email:** `contact@melodyhsong.com`

Include a concise description, reproduction steps, and your Windows + Møthership Ω versions.

---

## Security Notes

- **Local-First:** User data stays in `%LOCALAPPDATA%\MothershipOmega\`. No analytics or telemetry are collected.
- **Network Scope:** Outbound requests are strictly user-triggered or opt-out (GitHub Releases update check, optional Lexicon translation, Sweeper ping, and user-opened Holodeck links).
- **Least Privilege:** Per-user install (`PrivilegesRequired=lowest`) with no Administrator elevation required.
