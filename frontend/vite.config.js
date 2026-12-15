import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

const apiTarget = process.env.CLUBFLOW_API_TARGET || 'http://localhost:5024';
const proxy = { '/api': apiTarget };

export default defineConfig({
  plugins: [react()],
  server: { proxy },
  preview: { proxy },
});
