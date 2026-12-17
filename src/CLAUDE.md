# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What This Project Is

**Dragonfly Umbraco 10+ Site Auditor** — a NuGet package that adds a backoffice dashboard to Umbraco sites, exposing tools for auditing content nodes, media, document types, data types, templates, properties, and logs. The package major version matches the target Umbraco major version (this branch: v18 = Umbraco 18, .NET 10).

## Solution Structure

```
src/
  Dragonfly/                     # The NuGet package project
    SiteAuditor/
      Services/                  # Core service layer
      WebApi/                    # API controllers + config + route attribute
      Models/                    # Auditable* model classes
    App_Plugins/Dragonfly.SiteAuditor/   # Server-side assets (Razor views only since 17.1.0)
      RazorViews/                # Razor .cshtml views — compiled into DLL (NOT in wwwroot)
    Client/                      # TypeScript/Vite frontend (new backoffice UI)
      src/
        api/                     # Auto-generated OpenAPI client (*.gen.ts — do not hand-edit)
        dashboards/              # Lit-based dashboard element + manifest
        entrypoints/             # Backoffice entry point + manifest
    wwwroot/App_Plugins/         # Built frontend output (JS bundles, icons, umbraco-package.json)
    Directory.Packages.props     # Central NuGet version management for the package
  SiteAuditor.TestSite/          # Umbraco test site for local development (IIS, "Local" env)
  SiteAuditor.Tests/             # xUnit tests (unit tests + checks on the packed .nupkg)
```

## Commands

### .NET (run from `src/`)

```powershell
# Build the package (Debug adds a -prerelease{timestamp} suffix; builds also pack, via GeneratePackageOnBuild)
dotnet build Dragonfly/Dragonfly.csproj -c Debug

# Run the tests (from the repo root; global.json opts in to Microsoft.Testing.Platform)
dotnet test --project src/SiteAuditor.Tests/SiteAuditor.Tests.csproj

# Run the test site (starts Umbraco at https://localhost:44394 by default)
dotnet run --project SiteAuditor.TestSite/SiteAuditor.TestSite.csproj

# Pack the NuGet package for testing (Debug adds a -prerelease{timestamp} version suffix)
dotnet pack Dragonfly/Dragonfly.csproj -c Debug
```

Local builds never publish. `Custom.targets` only copies the `.nupkg` to `../../LocalNuGetPackages/` (skipped in CI). Publishing to NuGet.org happens only in `.github/workflows/release.yml` when Heather pushes a version tag; see `RELEASING.md`.

### TypeScript Client (run from `src/Dragonfly/Client/`)

```powershell
npm install           # First-time setup
npm run build         # Compile TypeScript + bundle with Vite
npm run watch         # Watch mode for development

# Regenerate the OpenAPI TypeScript client (requires the test site to be running)
npm run generate-client
```

Static files that must ship with the bundle (e.g. the `Dragonfly-SiteAuditor-128.png`/`.ico` icons) belong in `Client/public/`. Vite empties `wwwroot/App_Plugins/Dragonfly.SiteAuditor/` on every build, so anything placed there by hand is deleted.

The built output in `wwwroot/` is committed. CI rebuilds it and fails if it differs (source maps excepted), so always commit the result of `npm run build` with any change under `Client/src` or `Client/public`.

The `generate-client` script fetches the OpenAPI JSON from the running test site at `https://localhost:44394/umbraco/openapi/dragonflysiteauditorui.json` and runs `@hey-api/openapi-ts`. All files in `src/Dragonfly/Client/src/api/` ending in `.gen.ts` are auto-generated — do not edit them directly.

The TestSite `.csproj` has a `CopyAppPlugins` target that copies both:
- `Dragonfly/App_Plugins/` → `SiteAuditor.TestSite/App_Plugins/` (Razor views, lang, manifests — content root)
- `Dragonfly/wwwroot/App_Plugins/` → `SiteAuditor.TestSite/wwwroot/App_Plugins/` (JS bundles, icons, umbraco-package.json)

Before each copy it deletes the TestSite's own `Dragonfly.SiteAuditor` folder, so files removed or renamed in the package (such as hashed Vite bundles) don't pile up. Don't hand-edit files in the TestSite copies; they're overwritten on every build.

## Architecture

### Service Layer

Three scoped C# services registered in `SetupComposer.cs`:

- **`SiteAuditorService`** — the core data layer. Wraps Umbraco's `ServiceContext` and `UmbracoHelper` to fetch content nodes, media, doc types, data types, templates, and logs. All data retrieval goes through here.
- **`AuditorInfoService`** — helper service for formatting and supplemental info (e.g., node path as text).
- **`SiteAuditorApiContentService`** — the "render layer." Its methods accept an `HttpContext`, call `SiteAuditorService` for data, then render Razor views to HTML strings via `IViewRenderService.RenderToStringAsync()`. Controllers call into this service and return the HTML string as `Content(html, "text/html")`.

### API Controllers

Two distinct API surfaces in `WebApi/`:

1. **`SiteAuditorController`** (`WebApi/SiteAuditorApiController.cs`) — the main HTML report API. The custom `SiteAuditorApiRouteAttribute` produces a base URL of `/umbraco/backoffice/Dragonfly/SiteAuditor/`. Each action is accessed via `GET /umbraco/backoffice/Dragonfly/SiteAuditor/{ActionName}`, e.g.:
   - `GetAllContentAsHtmlTable`, `GetContentForDoctypeHtml`, `GetContentForElementHtml`, `GetContentWithValues`
   - `GetAllMediaAsHtmlTable`, `GetMediaForTypeHtml`, `GetMediaWithValues`
   - `GetAllDocTypesAsHtmlTable`, `GetAllPropertiesAsHtmlTable`, `GetPropertiesForDoctypeHtml`
   - `GetContentForElementType`, `GetAllDataTypesAsHtmlTable`
   - `GetAllTemplatesAsHtmlTable`, `TemplateUsageReport`
   - `GetLogs`, `GetLogsAsHtmlTable`

   Authorization is checked manually via `IsBackOfficeAuthorizedAsync()` (inherited from `DragonflyApiControllerBase`), returning an HTML error snippet with HTTP 401 when not logged in. The reports open in a new browser tab as plain GET requests, which carry no backoffice bearer token, so the signed-in user is read from the SiteAuditor report cookie (`WebApi/ReportAuthentication.cs`). That cookie is signed in whenever Umbraco's OpenIddict server issues or refreshes a backoffice token, cleared when the token is revoked, and only sent to `/umbraco/backoffice/Dragonfly`. `BackofficeUserAccessor.GetBackofficeUserAsync()` is the single place that decides who is signed in.

2. **`SiteAuditorBackofficeUIApiController`** — the Umbraco-native backoffice UI API. Uses `[BackOfficeRoute("dragonflysiteauditorui/api/v{version:apiVersion}")]` and `[Authorize(Policy = AuthorizationPolicies.SectionAccessSettings)]`. Exposed under the `dragonflysiteauditorui` OpenAPI document. Currently has example endpoints (`ping`, `whatsTheTimeMrWolf`, `whatsMyName`, `whoAmI`). This is the API the TypeScript client communicates with.

`SetupComposer` registers the `dragonflysiteauditorui` OpenAPI document with `AddBackOfficeOpenApiDocument` (Umbraco 18 no longer uses Swashbuckle). A separate `SiteAuditorApiComposer` in `WebApi/SiteAuditorApiConfig.cs` registers the `DragonflySiteAuditor` document for the HTML report controller. Both use the action name as the operation ID.

### Razor Views

Views live in `App_Plugins/Dragonfly.SiteAuditor/RazorViews/` (not in `wwwroot/`, not in the standard `Views/` folder). Critical rules:

- **`<AddRazorSupportForMvc>true</AddRazorSupportForMvc>` in `Dragonfly.csproj`** enables the Razor SDK to compile these views into the DLL. Without this, files in `App_Plugins/` are not compiled (and the Razor SDK emits warning `RAZORSDK1004`).
- The views are pre-compiled into the assembly, so they work in any environment (including non-Development like the "Local" test site environment) without needing runtime compilation.
- `SetupComposer` registers extra `ViewLocationFormats` (`~/App_Plugins/Dragonfly.SiteAuditor/RazorViews/{0}.cshtml`) but these only affect `FindView`, not `GetView`.
- **Always pass the full relative path** to `ViewRenderService.RenderToStringAsync()` — e.g., `"~/App_Plugins/Dragonfly.SiteAuditor/RazorViews/AllContentAsHtmlTable.cshtml"`. The `_RazorFilesPath` field in `SiteAuditorApiContentService` provides the base path.
- Do NOT move views back to `wwwroot/` — the Razor SDK explicitly excludes `wwwroot/**` from compilation.

### NuGet Package File Deployment

Consumer sites use `PackageReference` (SDK-style projects). With `PackageReference`, `content/` files from NuGet packages are **NOT** automatically copied to the consumer project — they stay in the NuGet cache. The deployment mechanism is a `buildTransitive` MSBuild targets file.

`build/Dragonfly.Umbraco10.SiteAuditor.targets` (packed into `buildTransitive/` in the `.nupkg`) runs `BeforeTargets="Build"` in every consumer project and copies:
- `{cache}/content/App_Plugins/Dragonfly.SiteAuditor/**` → `{consumer}/App_Plugins/Dragonfly.SiteAuditor/`
- `{cache}/content/wwwroot/App_Plugins/Dragonfly.SiteAuditor/**` → `{consumer}/wwwroot/App_Plugins/Dragonfly.SiteAuditor/`

The wwwroot items are packed using `None` items with explicit `PackagePath`:
```xml
<None Include="wwwroot\App_Plugins\Dragonfly.SiteAuditor\**\*.*">
    <Pack>True</Pack>
    <PackagePath>content\wwwroot\App_Plugins\Dragonfly.SiteAuditor\%(RecursiveDir)%(Filename)%(Extension)</PackagePath>
</None>
```
Using `Content` items would put the files in `staticwebassets/` in the package (which is only served in Development mode), not in `content/wwwroot/`. `None` items with explicit `PackagePath` bypass the static web asset mechanism.

### NuGet Package Versioning

All Umbraco and Dragonfly dependency versions for the package are centrally managed in `src/Dragonfly/Directory.Packages.props`. Update versions there, not in `Dragonfly.csproj`. The test site (`SiteAuditor.TestSite.csproj`) manages its own versions directly since it is not part of the central package management scope.

### Frontend (TypeScript / Lit)

The backoffice UI extension uses:
- **Lit** (`@umbraco-cms/backoffice/external/lit`) for web components
- **Vite** for bundling
- **`@hey-api/openapi-ts`** for generating the typed API client from the OpenAPI spec

The entry point (`src/entrypoints/entrypoint.ts`) wires the generated API client to Umbraco's `UMB_AUTH_CONTEXT` so all API calls are authenticated automatically.

Extension manifests are assembled in `src/bundle.manifests.ts` from `src/dashboards/manifest.ts` and `src/entrypoints/manifest.ts`. The bundle is loaded by `umbraco-package.json` in `wwwroot/App_Plugins/Dragonfly.SiteAuditor/`.

The dashboard (`src/dashboards/dashboard.element.ts`) should appear in the Settings section (`Umb.Section.Settings`) since it is an admin/audit tool.

## Configuration

The package reads an optional `DragonflySiteAuditor` section from `appsettings.json`:

```json
"DragonflySiteAuditor": {
  "LimitProcessingLogsLargerThanBytes": 314572800,
  "ExcludeLevelsToManageLargeLogs": ["Verbose", "Debug", "Information"],
  "NeverProcessLogsLargerThanBytes": 1048576000,
  "DataPath": "~/App_Data/DragonflySiteAuditor/"
}
```

The log size settings prevent out-of-memory errors when Serilog log files grow large.

## Definition of Done

A change is done when:
- `dotnet test --project src/SiteAuditor.Tests/SiteAuditor.Tests.csproj` passes (this also builds and packs the package).
- If anything under `Client/` changed, `npm run build` was run and the `wwwroot/` output is committed.
- A bug fix comes with a test that failed before the fix, where the code can be tested without a running Umbraco.
- Release notes (`PackageReleaseNotes` in `Dragonfly.csproj`) describe user-visible changes.

## Releases: Do Not

Releases are Heather's decision. Agents may prepare branches, release notes and pull requests, but must never create or push git tags, create GitHub Releases, or push packages to NuGet. See `RELEASING.md`.
