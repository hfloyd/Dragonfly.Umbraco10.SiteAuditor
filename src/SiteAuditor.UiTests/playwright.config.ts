import { defineConfig, devices } from '@playwright/test';
import { authFile, baseUrl } from './settings.mjs';

export default defineConfig({
  testDir: './tests',
  // Some reports take a long time on larger sites.
  timeout: 30 * 60 * 1000,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    ...devices['Desktop Chrome'],
    baseURL: baseUrl,
    storageState: authFile,
    // The longest a single report page may take to load before it is recorded as a failure.
    navigationTimeout: 5 * 60 * 1000,
    screenshot: 'only-on-failure',
    trace: 'retain-on-failure',
  },
});
