# 🖥️ Vivendi RemoteApp

A Windows-based integration that makes **Vivendi** available through Remote Desktop RemoteApp, with Microsoft Entra ID authentication, automatic local account provisioning, and application sign-in.

## ✨ Features

- 🔐 Authenticate users with Microsoft Entra ID through the Windows authentication broker (WAM).
- 🚀 Start Vivendi as a RemoteApp without manually entering Windows credentials.
- 👤 Provision short-lived local Windows sign-in credentials for authorized users.
- 📁 Redirect common Windows known folders to client-side drives over RDP.
- 🔑 Retrieve Vivendi application credentials from SQL Server and fill in the login dialog automatically.
- 🧹 Remove synchronized Windows accounts when users are no longer authorized.

## 🧩 Components

| Project | Purpose |
| --- | --- |
| **RemoteApp** | Client application: authenticates with Entra ID, sends local known-folder paths, and launches the returned RDP configuration. |
| **Gateway** | ASP.NET Core HTTPS API: validates the bearer token, communicates with Syncer, and returns temporary Windows credentials plus the RDP file. |
| **Syncer** | Privileged Windows service: checks SQL Server, manages local accounts and folder redirection, serves named pipes, and cleans up accounts. |
| **Launcher** | Runs in the remote Windows session: starts or activates Vivendi and obtains application credentials from Syncer to automate login. |

## 🔄 How it works

```mermaid
flowchart TD
    U[🧑 User] --> R[RemoteApp client]
    R -->|Entra ID sign-in| E[Microsoft Entra ID]
    R -->|HTTPS + token + known folders| G[Gateway]
    G <-->|VivendiRemoteApp named pipe| S[Syncer]
    S <-->|User lookup / Vivendi credentials| DB[(SQL Server)]
    S -->|Provision local Windows user| W[Windows / RDS host]
    G -->|RDP file + temporary Windows credentials| R
    R -->|RemoteApp / RDP| W
    W --> L[Launcher]
    L <-->|VivendiLauncher named pipe| S
    L --> V[✅ Vivendi]
```

1. The client signs in with Entra ID and calls the Gateway over HTTPS.
2. The Gateway asks Syncer to verify access and prepare a local Windows account.
3. Syncer checks SQL Server, generates a temporary password, and configures known-folder redirection.
4. The client starts the RDP RemoteApp session using the returned credentials and RDP configuration.
5. In the remote session, Launcher obtains the user's Vivendi credentials from Syncer and signs in to Vivendi.

## ⚙️ Deployment overview

- **Client:** Windows with Remote Desktop support and the RemoteApp client installed.
- **Gateway:** ASP.NET Core Windows service, configured for Microsoft Entra ID JWT authentication and HTTPS; provide a `vivendi.rdp` file alongside the service.
- **Syncer:** Windows service on the RDS host, with permissions to manage local users, groups, sessions, and profiles, plus access to the Vivendi SQL Server database.
- **Launcher:** Installed on the RDS host and configured as the RemoteApp entry point; Vivendi must be installed on that host.
- **Configuration:** Set Entra application/tenant identifiers and endpoint, Gateway authentication settings, and Syncer SQL query, connection string, service identity, and synchronization group. Configure named-pipe ACLs so only the intended Gateway account and synchronized users can connect.

> 🔒 **Security:** The Gateway returns Windows credentials to the authenticated client. Protect the HTTPS endpoint, restrict access to the RDS host and named pipes, and keep connection strings and other secrets out of source control. Ensure Entra identities map uniquely to local Windows usernames.

## 📜 License

GNU General Public License, version 3 or later (**GPL-3.0-or-later**). See the source file headers and include the corresponding `LICENSE` file in the repository.

> This is an integration project for Vivendi, not a replacement for the Vivendi application or its licensing.
