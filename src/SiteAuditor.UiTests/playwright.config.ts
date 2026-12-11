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
    screenshot: 'only-on-failure',
    trace: 'retain-on-failure',
  },
});
