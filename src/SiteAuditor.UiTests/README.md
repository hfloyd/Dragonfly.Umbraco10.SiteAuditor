# SiteAuditor UI smoke test

A Playwright test that opens the SiteAuditor dashboard in the TestSite, opens every report it links to, then opens the report links found on those pages. It fails if any page returns an HTTP error, logs a browser console or script error, or comes back empty.

It runs locally only, against a running TestSite. It is not part of CI.

## One-time setup (run from `src/SiteAuditor.UiTests/`)

```powershell
npm install
npx playwright install chromium
```

## Each time

1. Start the TestSite (Visual Studio, or `dotnet run --project SiteAuditor.TestSite/SiteAuditor.TestSite.csproj` from `src/`). It must answer at https://localhost:44394. To test another address, set `$env:SITEAUDITOR_URL` first.
2. Sign in, if you haven't yet or the saved sign-in has expired:

   ```powershell
   npm run login
   ```

   A browser window opens at the dashboard. Sign in to the backoffice as usual; the window closes by itself once the dashboard loads and the signed-in state is saved to `.auth/state.json` (git-ignored). No credentials are stored.
3. Run the test:

   ```powershell
   npm test
   ```

## Results

- The console lists every page with a problem and what went wrong.
- `npm run report` opens the HTML report (`playwright-report/`). Each report page is a step, and each failing page has a full-page screenshot attached.
- On failure, `test-results/` also holds a trace (`trace.zip`); open it with `npx playwright show-trace <path>`.

## Settings

| Environment variable | Default | Meaning |
|---|---|---|
| `SITEAUDITOR_URL` | `https://localhost:44394` | The TestSite address |
| `SITEAUDITOR_MAX_DEPTH` | `2` | `1` opens only the dashboard's links; `2` also opens the report links on those pages |
| `SITEAUDITOR_MAX_PAGES` | `300` | The most pages one run opens |
