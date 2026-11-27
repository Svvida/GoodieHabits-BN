# .NET 10 upgrade — remaining step of the package audit

> **Status (2026-11-27): not started.** It needs the .NET 10 SDK, which is not installed yet. The rest of the
> audit is done. Delete this file once the upgrade ships.

.NET 8 and 9 left support on 2026-11-10. .NET 10 is the LTS release (supported until 2028-11-14), and the host
supports it.

## Before starting

Install the .NET 10 SDK next to the 8.0 one in `C:\Users\Swida\.dotnet` (PowerShell):

```powershell
Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile "$env:TEMP\dotnet-install.ps1"
& "$env:TEMP\dotnet-install.ps1" -Channel 10.0 -InstallDir "$env:USERPROFILE\.dotnet" -NoPath
```

## Steps

1. `net8.0` → `net10.0` in all five projects.
2. Packages:
   - `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.EntityFrameworkCore*`,
     `Microsoft.Extensions.Identity.Core` → 10.0.15 (or the newest 10.0 security patch).
   - `dotnet-ef` in `Api/.config/dotnet-tools.json` → the same version.
   - `Swashbuckle.AspNetCore` → 10.3.1. It moves to Microsoft.OpenApi 2.x, so the security-scheme code in
     `Program.cs` needs rewriting.
3. `dotnet restore --force-evaluate` and commit the regenerated lock files.
4. Set `<TargetFramework>` to `net10.0` in the WebDeploy publish profile (local file, not in git).
5. Update the runtime version in `ARCHITECTURE.md` §3 and `CLAUDE.md`.

## Verify

- `dotnet test Application.Tests` — 769 tests passed on .NET 8.
- `dotnet ef migrations has-pending-model-changes` reports no changes (EF 9 → 10 can shift the model).
- Diff `swagger.json` before and after; the `Authorization` and `x-time-zone` definitions must survive.
- A valid token still authenticates and a wrongly signed one gets 401.
- Run against a real SQL Server before deploying: the tests use the InMemory provider, which does not exercise
  query translation.
- After deploying, check that `logs/api-*.log` appears on the host.

## Left out on purpose

- `Mapster` stays at 7.4.0 (see `ARCHITECTURE.md` §3). Try a newer release against
  `GetUserInvitationsQueryHandlerTests` before moving.
- `xunit` v3 migration.
