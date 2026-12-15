import { randomUUID } from 'node:crypto';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { defineConfig } from '@playwright/test';

const api = 'http://127.0.0.1:15204';
const app = 'http://127.0.0.1:15173';
process.env.CLUBFLOW_E2E_DB ??= join(tmpdir(), `clubflow-browser-${randomUUID()}.db`);

export default defineConfig({
  testDir: './tests',
  workers: 1,
  use: {
    baseURL: app,
    channel: process.env.CLUBFLOW_BROWSER_CHANNEL,
    trace: 'retain-on-failure',
  },
  webServer: [
    {
      command: 'dotnet run --project ../src/ClubFlow.Api --no-launch-profile',
      url: `${api}/api/v1/greeting`,
      timeout: 60_000,
      env: {
        ASPNETCORE_ENVIRONMENT: 'Testing',
        ASPNETCORE_URLS: api,
        ConnectionStrings__ClubFlow: `Data Source=${process.env.CLUBFLOW_E2E_DB}`,
        Demo__Password: 'Browser-fixture-only-9!',
        Ai__ApiKey: '',
      },
    },
    {
      command: 'npm run dev -- --host 127.0.0.1 --port 15173 --strictPort',
      url: app,
      env: { CLUBFLOW_API_TARGET: api },
    },
  ],
});
