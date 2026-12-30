# Security Policy

## Supported Versions

Security fixes and updates are provided for the latest release of **Møthership Ω**:

| Version | Supported |
| :--- | :--- |
| `1.5.x` (Latest) | ✅ Supported |
| `< 1.5.0` | ❌ Please upgrade to the latest release |

---

## Reporting a Vulnerability

If you discover a security vulnerability in **Møthership Ω** (for example: path traversal, archive extraction issues, command injection in shell/terminal bridges, updater integrity issues, or privilege escalation), please report it privately rather than opening a public GitHub issue:

- **GitHub Security Advisories:** Use the **Security → Report a vulnerability** tab on this repository *(preferred)*
- **Email:** `contact@melodyhsong.com`

Please include:
1. A clear description of the vulnerability and its potential impact.
2. Steps to reproduce or a minimal proof-of-concept.
3. Your Windows version and Møthership Ω version.

You can expect an acknowledgment within a few days, and coordinated disclosure once a fix is ready.

---

## Security Architecture Notes
- **Local-First & Zero Telemetry:** Møthership Ω stores all user data locally in `%LOCALAPPDATA%\MothershipOmega\` and never sends analytics or telemetry.
- **Network Access:** Network calls are strictly user-initiated or opt-out (GitHub Releases update checks, optional Lexicon filename translation, and Sweeper ICMP ping diagnostics).
- **Least Privilege:** Installs per-user (`PrivilegesRequired=lowest`) without requiring Administrator elevation.
